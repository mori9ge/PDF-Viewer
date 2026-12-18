using System.Text;
using System.Text.RegularExpressions;

namespace PdfViewer.Core.Diagnostics;

/// <summary>
/// Rules that keep user content out of the log (decision 119), pure string logic without I/O: which categories the
/// release build writes, paths shortened to file names, directories removed from any text (exception messages, stack
/// traces), protected documents replaced by a label, and over-long entries cut.
/// </summary>
public static partial class LogSanitizer
{
    /// <summary>Marker of an entry cut by <see cref="Truncate"/>.</summary>
    public const string TruncatedMarker = " … [truncated]";

    /// <summary>
    /// Whether the release build may write entries of <paramref name="category"/> (after cleaning). Search terms, page
    /// text and input traces never: they are user content or only useful while developing.
    /// </summary>
    public static bool IsReleaseSafe(LogCategory category) => category switch
    {
        LogCategory.General or LogCategory.Document or LogCategory.Exception => true,
        _ => false,
    };

    /// <summary>
    /// The file name of <paramref name="path"/> (the part after the last <c>\</c> or <c>/</c>); empty for null or empty
    /// input and for a path that ends with a separator. Never throws, also not for characters invalid in paths.
    /// </summary>
    public static string FileName(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        var cut = path.LastIndexOfAny(Separators);
        var name = cut >= 0 ? path[(cut + 1)..] : path;

        // "C:" alone or "C:name" (drive-relative): drop the drive.
        return name.Length >= 2 && name[1] == ':' && char.IsAsciiLetter(name[0]) ? name[2..] : name;
    }

    /// <summary>
    /// Removes the directory part of every absolute path in <paramref name="text"/> and keeps the rest of the text: drive
    /// paths (<c>C:\…</c>, <c>C:/…</c>, also inside <c>file:///</c>), UNC paths (<c>\\server\share\…</c>) and device paths
    /// (<c>\\?\…</c>). The file name stays where it was, so <c>Could not find file 'C:\Users\x\a b.pdf'.</c> becomes
    /// <c>Could not find file 'a b.pdf'.</c> and a stack frame <c>in C:\src\App\Main.cs:line 42</c> becomes
    /// <c>in Main.cs:line 42</c>. A path runs up to a character that Windows does not allow in names (such as <c>:</c>,
    /// <c>"</c>, <c>|</c>, a line break) or the start of the next path; everything up to its last separator is removed,
    /// so names with spaces lose no part of their directories either. Null gives an empty string.
    /// </summary>
    public static string RemoveDirectories(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        if (text.IndexOf(':', StringComparison.Ordinal) < 0 && !text.Contains(@"\\", StringComparison.Ordinal))
        {
            return text; // no drive and no UNC path: nothing to do (the common case, no regex)
        }

        var withoutDevicePrefix = DevicePrefix().Replace(text, m => m.Groups["unc"].Success ? @"\\" : string.Empty);
        return AbsolutePath().Replace(withoutDevicePrefix, string.Empty);
    }

    /// <summary>
    /// Replaces every mention of the given protected documents in <paramref name="text"/> by their label: the full path
    /// (also with <c>/</c> instead of <c>\</c>), the file name, and the file name without extension when it has at least
    /// four characters (window titles, tab names). Case is ignored. Longer paths are replaced first.
    /// </summary>
    public static string Redact(string? text, IEnumerable<KeyValuePair<string, string>> protectedPaths)
    {
        ArgumentNullException.ThrowIfNull(protectedPaths);
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var needles = new List<(string Needle, string Label)>();
        foreach (var (path, label) in protectedPaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            needles.Add((path, label));
            needles.Add((path.Replace('\\', '/'), label));
            var name = FileName(path);
            if (name.Length > 0)
            {
                needles.Add((name, label));
                var stem = Path.GetFileNameWithoutExtension(name);
                if (stem.Length >= 4 && stem.Length < name.Length)
                {
                    needles.Add((stem, label));
                }
            }
        }

        var result = text;
        foreach (var (needle, label) in needles.OrderByDescending(n => n.Needle.Length))
        {
            result = result.Replace(needle, label, StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    /// <summary>
    /// Cuts <paramref name="text"/> to at most <paramref name="maxChars"/> characters including <see cref="TruncatedMarker"/>
    /// (never inside a surrogate pair). Null gives an empty string.
    /// </summary>
    public static string Truncate(string? text, int maxChars)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxChars, TruncatedMarker.Length + 1);
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        if (text.Length <= maxChars)
        {
            return text;
        }

        var keep = maxChars - TruncatedMarker.Length;
        if (char.IsHighSurrogate(text[keep - 1]))
        {
            keep--;
        }

        return new StringBuilder(maxChars).Append(text, 0, keep).Append(TruncatedMarker).ToString();
    }

    /// <summary>
    /// <paramref name="exception"/> on one line without stack trace (decision 134): <c>Type: message</c>; the exceptions
    /// of an <see cref="AggregateException"/> in brackets (at most three, then "+n more"), an inner exception after
    /// <c> ---&gt; </c>, at most three levels deep. Line breaks become spaces. Directories and protected documents are
    /// removed by the policy as in every entry. Null gives an empty string; never throws.
    /// </summary>
    public static string Summarize(Exception? exception)
    {
        if (exception is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        AppendSummary(sb, exception, 0);
        return sb.ToString();
    }

    private const int SummaryDepth = 3;

    private static void AppendSummary(StringBuilder sb, Exception exception, int depth)
    {
        sb.Append(exception.GetType().FullName);
        if (depth >= SummaryDepth)
        {
            sb.Append(" …");
            return;
        }

        if (exception is AggregateException aggregate)
        {
            var inner = aggregate.Flatten().InnerExceptions;
            sb.Append(" [");
            for (var i = 0; i < Math.Min(inner.Count, SummaryDepth); i++)
            {
                if (i > 0)
                {
                    sb.Append("; ");
                }

                AppendSummary(sb, inner[i], depth + 1);
            }

            if (inner.Count > SummaryDepth)
            {
                sb.Append("; +").Append(inner.Count - SummaryDepth).Append(" more");
            }

            sb.Append(']');
            return;
        }

        sb.Append(": ").Append(OneLine(MessageOf(exception)));
        if (exception.InnerException is { } next)
        {
            sb.Append(" ---> ");
            AppendSummary(sb, next, depth + 1);
        }
    }

    private static string MessageOf(Exception exception)
    {
        try
        {
            return exception.Message;
        }
#pragma warning disable CA1031 // a message getter of a foreign exception must not break logging
        catch (Exception)
#pragma warning restore CA1031
        {
            return "(no message)";
        }
    }

    private static string OneLine(string text) => text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static readonly char[] Separators = { '\\', '/' };

    /// <summary><c>\\?\</c> and <c>\\.\</c>, optionally followed by <c>UNC\</c> (then the path is a UNC path).</summary>
    [GeneratedRegex(@"\\\\[?.]\\(?<unc>UNC\\)?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DevicePrefix();

    /// <summary>
    /// Start of an absolute path (drive letter not preceded by a letter or digit, so "file:" and "https:" do not count;
    /// or two backslashes followed by a server name), then as many name characters as possible up to the LAST separator
    /// that does not start a further UNC path. Name characters exclude what Windows forbids in names and the start of
    /// another UNC path.
    /// </summary>
    [GeneratedRegex(@"(?:(?<![A-Za-z0-9])[A-Za-z]:[\\/]|(?<!\\)\\\\(?=[^\\/\s<>:""|?*]))(?:(?:(?!\\\\)[^<>:""|?*\x00-\x1F])*[\\/](?!\\))?",
        RegexOptions.CultureInvariant)]
    private static partial Regex AbsolutePath();
}
