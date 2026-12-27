using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Annotations;

/// <summary>Who wrote a comment and when (PDF /T and /M), as the card shows it and as the file holds it (decision 185).</summary>
public static class CommentByline
{
    /// <summary>Longest name that is shown and written.</summary>
    public const int MaxNameLength = 100;

    private const string FileFormat = "'D:'yyyyMMddHHmmss'Z'";

    /// <summary>One line without control characters, not too long.</summary>
    public static string NormalizeName(string? name)
    {
        var line = string.Join(' ', string.Concat((name ?? string.Empty).Take(10 * MaxNameLength).Select(c => char.IsControl(c) ? ' ' : c)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= MaxNameLength ? line : line[..(char.IsHighSurrogate(line[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)].TrimEnd();
    }

    /// <summary>Up to two letters for the round picture: first and last name, without titles ("Dr."); empty without a name.</summary>
    public static string Initials(string name)
    {
        var words = NormalizeName(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var names = words.Where(w => !w.EndsWith('.') && w.EnumerateRunes().Any(Rune.IsLetterOrDigit)).ToArray();
        names = names.Length > 0 ? names : words.Where(w => w.EnumerateRunes().Any(Rune.IsLetterOrDigit)).ToArray();
        return names.Length switch
        {
            0 => string.Empty,
            1 => First(names[0]),
            _ => First(names[0]) + First(names[^1]),
        };

        static string First(string word) => Rune.ToUpperInvariant(word.EnumerateRunes().First(Rune.IsLetterOrDigit)).ToString();
    }

    /// <summary>"Gerade eben", "Vor 15 Minuten", "Gestern, 14:05", "02.01.2026, 03:04"; both in the time zone to show.</summary>
    public static string Describe(DateTimeOffset time, DateTimeOffset now)
    {
        var age = now - time;
        var german = CultureInfo.GetCultureInfo("de-DE");
        return age switch
        {
            _ when age < TimeSpan.FromMinutes(-1) => time.ToString("dd.MM.yyyy, HH:mm", german), // the clock of another computer
            _ when age < TimeSpan.FromMinutes(1) => "Gerade eben",
            _ when age < TimeSpan.FromHours(1) => Count((int)age.TotalMinutes, "Minute", "Minuten"),
            _ when time.Date == now.Date => Count((int)age.TotalHours, "Stunde", "Stunden"),
            _ when time.Date == now.Date.AddDays(-1) => time.ToString("'Gestern,' HH:mm", german),
            _ => time.ToString("dd.MM.yyyy, HH:mm", german),
        };

        static string Count(int n, string one, string many) => string.Create(CultureInfo.InvariantCulture, $"Vor {n} {(n == 1 ? one : many)}");
    }

    /// <summary>Whole seconds in UTC: what the file can hold, so the time is the same after opening it again.</summary>
    public static DateTimeOffset InFile(DateTimeOffset time) => new(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);

    /// <summary>A date for the file (PDF 32000-1 7.9.4), always in UTC.</summary>
    public static string ToFile(DateTimeOffset time) => time.UtcDateTime.ToString(FileFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// A date of the file in UTC: "D:YYYYMMDDHHmmSSOHH'mm'", everything after the year may be missing. Null if it is none. A date that
    /// does not name its time zone counts as UTC.
    /// </summary>
    public static DateTimeOffset? FromFile(string date)
    {
        ArgumentNullException.ThrowIfNull(date);
        var s = date.Trim();
        s = s.StartsWith("D:", StringComparison.Ordinal) ? s[2..] : s;
        var digits = s.TakeWhile(char.IsAsciiDigit).Count();
        if (digits is < 4 or > 14 || digits % 2 != 0)
        {
            return null;
        }

        const string rest = "00000101000000"; // January 1st, midnight
        if (!DateTime.TryParseExact(s[..digits] + rest[digits..], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        var zone = s[digits..];
        var offset = TimeSpan.Zero;
        if (zone.Length >= 3 && zone[0] is '+' or '-')
        {
            var numbers = string.Concat(zone.Skip(1).Where(char.IsAsciiDigit)).PadRight(4, '0');
            var (hours, minutes) = (int.Parse(numbers[..2], CultureInfo.InvariantCulture), int.Parse(numbers[2..4], CultureInfo.InvariantCulture));
            offset = new TimeSpan(hours, minutes, 0) * (zone[0] == '-' ? -1 : 1);
        }

        var ticks = time.Ticks - offset.Ticks;
        return ticks < 0 || ticks > DateTime.MaxValue.Ticks ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
    }
}
