namespace PdfViewer.Core.Annotations;

/// <summary>
/// The text of a comment (decision 181): line breaks are "\n" in the viewer and "\r" in the file, like in text boxes. Everything
/// else arrives exactly as it was typed.
/// </summary>
public static class CommentText
{
    /// <summary>
    /// Longest comment that is shown and edited. A longer one of a file is cut for the display and read-only, so nothing of it is
    /// lost; a text of millions of characters would stop the user interface.
    /// </summary>
    public const int MaxLength = 32_000;

    /// <summary>Line breaks as "\n", without control characters (a zero would end the text in the file).</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var unified = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return unified.AsSpan().ContainsAnyInRange('\0', '\x1F') || unified.AsSpan().ContainsAnyInRange('\x7F', '\x9F')
            ? string.Concat(unified.Where(c => c is '\n' or '\t' || !char.IsControl(c)))
            : unified;
    }

    /// <summary>The text of a file for the display, and whether something had to be cut off.</summary>
    public static (string Text, bool Cut) FromFile(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= MaxLength)
        {
            return (Normalize(text), false);
        }

        var end = char.IsHighSurrogate(text[MaxLength - 2]) ? MaxLength - 2 : MaxLength - 1;
        return (Normalize(text[..end]) + "…", true);
    }

    /// <summary>As written into the file.</summary>
    public static string ToFile(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace('\n', '\r');
    }
}
