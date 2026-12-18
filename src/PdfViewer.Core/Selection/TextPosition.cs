namespace PdfViewer.Core.Selection;

/// <summary>
/// A caret position in the document: page and caret index in that page's reading order
/// (0 = before the first character; <see cref="EndOfPage"/> = after the last one).
/// </summary>
public readonly record struct TextPosition(int Page, int CharIndex) : IComparable<TextPosition>
{
    /// <summary>Caret value meaning "end of page", usable before the page text is loaded.</summary>
    public const int EndOfPage = int.MaxValue;

    public int CompareTo(TextPosition other)
    {
        var c = Page.CompareTo(other.Page);
        return c != 0 ? c : CharIndex.CompareTo(other.CharIndex);
    }

    public static bool operator <(TextPosition a, TextPosition b) => a.CompareTo(b) < 0;
    public static bool operator >(TextPosition a, TextPosition b) => a.CompareTo(b) > 0;
    public static bool operator <=(TextPosition a, TextPosition b) => a.CompareTo(b) <= 0;
    public static bool operator >=(TextPosition a, TextPosition b) => a.CompareTo(b) >= 0;
}
