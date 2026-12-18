using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PdfViewer.Core.Security;

/// <summary>What is wrong with a password (decision 131); <see cref="None"/>: it can be used.</summary>
public enum PasswordProblem
{
    /// <summary>The password can be used.</summary>
    None,

    /// <summary>Empty (or null): it would not protect the file.</summary>
    Empty,

    /// <summary>Nothing is left after the preparation (only characters that are mapped to nothing).</summary>
    OnlyInvisible,

    /// <summary>Longer than <see cref="PasswordRules.MaxBytes"/> UTF-8 bytes after the preparation.</summary>
    TooLong,
}

/// <summary>
/// The rules for passwords of the AES-256 security handler (revision 6, ISO 32000-2, 7.6.4.3.3; decisions 94, 131): the
/// password is prepared like SASLprep (<see cref="Prepare"/>), encoded as UTF-8 and may have at most
/// <see cref="MaxBytes"/> bytes. Lengths are always counted in UTF-8 bytes of the prepared password, never in characters
/// (an umlaut or ß counts 2, € 3, an emoji 4). A password that is too long is refused when it is set; nothing is cut
/// silently. Opening follows the specification, which cuts at 127 bytes (<see cref="OpenEncodings"/>, <see cref="OpenHint"/>).
/// </summary>
public static class PasswordRules
{
    /// <summary>The longest password the security handler uses (UTF-8 bytes after preparation, ISO 32000-2, 7.6.4.3.3).</summary>
    public const int MaxBytes = 127;

    /// <summary>
    /// The password as the security handler sees it, before UTF-8 encoding (SASLprep-like, RFC 4013): non-ASCII spaces
    /// become a space, characters of RFC 3454 table B.1 ("mapped to nothing": soft hyphen, zero-width characters,
    /// variation selectors …) are dropped, then Unicode NFKC. Nothing is cut here. The result is a string and cannot be
    /// overwritten afterwards (decision 133).
    /// </summary>
    public static string Prepare(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var sb = new StringBuilder(password.Length);
        foreach (var c in password)
        {
            if (IsMappedToNothing(c))
            {
                continue; // RFC 3454 B.1: mapped to nothing
            }

            sb.Append(c != ' ' && char.IsWhiteSpace(c) && c > '\u007F' ? ' ' : c);
        }

        return sb.ToString().Normalize(NormalizationForm.FormKC);
    }

    /// <summary>The number of UTF-8 bytes of the prepared password (what <see cref="MaxBytes"/> limits).</summary>
    public static int ByteCount(string password) => Encoding.UTF8.GetByteCount(Prepare(password));

    /// <summary>Whether <paramref name="password"/> can be used to protect a file (not empty, fits into 127 bytes).</summary>
    public static PasswordProblem Check(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return PasswordProblem.Empty;
        }

        var bytes = ByteCount(password);
        if (bytes == 0)
        {
            return PasswordProblem.OnlyInvisible;
        }

        return bytes > MaxBytes ? PasswordProblem.TooLong : PasswordProblem.None;
    }

    /// <summary>True if the password can be used to encrypt (<see cref="Check"/> gives <see cref="PasswordProblem.None"/>).</summary>
    public static bool IsUsable(string? password) => Check(password) == PasswordProblem.None;

    /// <summary>The message for a password with <paramref name="bytes"/> UTF-8 bytes that is too long (German, with the limit).</summary>
    public static string TooLongMessage(int bytes) => string.Create(CultureInfo.InvariantCulture,
        $"Das Passwort ist zu lang: {bytes} Bytes, erlaubt sind höchstens {MaxBytes} Bytes. Buchstaben ohne Umlaute zählen 1 Byte, Umlaute und ß 2, € 3, Emoji 4 Bytes.");

    /// <summary>The message for the user, or null if the password can be used (setting a password).</summary>
    public static string? Validate(string? password, string? confirmation) => Check(password) switch
    {
        PasswordProblem.Empty => "Bitte ein Passwort eingeben. Ein leeres Passwort schützt die Datei nicht.",
        PasswordProblem.OnlyInvisible => "Das Passwort besteht nur aus unsichtbaren Zeichen.",
        PasswordProblem.TooLong => TooLongMessage(ByteCount(password!)),
        _ => string.Equals(password, confirmation, StringComparison.Ordinal) ? null : "Die beiden Passwörter stimmen nicht überein.",
    };

    /// <summary>
    /// The note in the password prompt when opening a file, or null if the password fits. Opening is not refused (decision
    /// 131): ISO 32000-2 (algorithm 2.A) cuts the password at 127 bytes also when a file is opened, other readers do so,
    /// and a file another program protected with a longer password opens only that way. The note says it while typing.
    /// </summary>
    public static string? OpenHint(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return null;
        }

        var bytes = ByteCount(password);
        return bytes <= MaxBytes
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"Das Passwort ist {bytes} Bytes lang. Nach dem PDF-Standard zählen beim Öffnen nur die ersten {MaxBytes} Bytes, so lesen es auch andere Programme. Zum Schützen einer Datei sind höchstens {MaxBytes} Bytes erlaubt.");
    }

    /// <summary>
    /// The byte strings to try, in this order, when a file is opened with <paramref name="password"/> (decision 131).
    /// PDFium neither prepares nor cuts a revision-6 password (measured, decision 129), so the forms the specification and
    /// other programs use are tried here:
    /// <list type="number">
    /// <item>UTF-8 exactly as typed: what PDFium was always given; also right for revisions 2–4 (PDFium converts to
    /// Latin-1 and cuts at 32 bytes itself; their passwords must not be normalized).</item>
    /// <item>The prepared password (<see cref="Prepare"/>), as ISO 32000-2 prescribes and as this app encrypts.</item>
    /// <item>Only if it is longer than 127 bytes: the prepared password cut after byte 127 (algorithm 2.A, as other readers
    /// cut, also inside a character), and cut at the last character boundary up to 127 bytes (what versions of this app
    /// before decision 131 wrote).</item>
    /// <item>The password as typed, cut after byte 127, for writers that cut but do not prepare.</item>
    /// </list>
    /// Duplicates are left out. The caller overwrites the arrays after use (<see cref="CryptographicOperations.ZeroMemory"/>).
    /// </summary>
    public static IReadOnlyList<byte[]> OpenEncodings(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var raw = Encoding.UTF8.GetBytes(password);
        var prepared = Encoding.UTF8.GetBytes(Prepare(password));
        var result = new List<byte[]> { raw };
        try
        {
            AddCopy(result, prepared);
            if (prepared.Length > MaxBytes)
            {
                AddCopy(result, prepared.AsSpan(0, MaxBytes));
                AddCopy(result, prepared.AsSpan(0, CharacterBoundary(prepared, MaxBytes)));
            }

            if (raw.Length > MaxBytes)
            {
                AddCopy(result, raw.AsSpan(0, MaxBytes));
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(prepared);
        }

        return result;
    }

    /// <summary>The longest length up to <paramref name="max"/> that does not end inside a UTF-8 character.</summary>
    internal static int CharacterBoundary(ReadOnlySpan<byte> utf8, int max)
    {
        if (utf8.Length <= max)
        {
            return utf8.Length;
        }

        var length = max;
        while (length > 0 && (utf8[length] & 0xC0) == 0x80)
        {
            length--; // utf8[length] continues the character that starts before it
        }

        return length;
    }

    private static void AddCopy(List<byte[]> result, ReadOnlySpan<byte> candidate)
    {
        if (candidate.Length == 0)
        {
            return;
        }

        foreach (var existing in result)
        {
            if (candidate.SequenceEqual(existing))
            {
                return;
            }
        }

        result.Add(candidate.ToArray());
    }

    private static bool IsMappedToNothing(char c) => c is '\u00AD' or '\u034F' or '\u1806' or '\u180B' or '\u180C' or '\u180D'
        or '\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF' or (>= '\uFE00' and <= '\uFE0F');
}
