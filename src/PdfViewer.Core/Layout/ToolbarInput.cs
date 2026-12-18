using System.Globalization;

namespace PdfViewer.Core.Layout;

/// <summary>
/// The zoom and page fields of the toolbar (L6, decision 92): what they show and how typed text is read. Invalid text
/// changes nothing (the field shows the current value again); values out of range are limited like every other zoom
/// (<see cref="ZoomLevels.Clamp"/>) or page jump.
/// </summary>
public static class ToolbarInput
{
    /// <summary>The zoom as the field shows it: whole percent, a space and "%", e.g. "125 %".</summary>
    public static string FormatZoom(double zoom, CultureInfo culture) =>
        Math.Round(zoom * 100).ToString("0", culture) + " %";

    /// <summary>
    /// Reads a zoom percentage: "125", "125 %", "125%", " 87,5 % " and "87.5" alike (decimal comma or point, whatever the
    /// culture; group separators are not accepted). Returns the zoom factor (1.25 for "125"), limited to the zoom range;
    /// false for empty text, text that is not a number, zero or negative values.
    /// </summary>
    public static bool TryParseZoom(string? text, out double zoom)
    {
        zoom = 0;
        var s = Clean(text).Replace("%", string.Empty, StringComparison.Ordinal);
        if (s.Length == 0 || (s.Contains(',', StringComparison.Ordinal) && s.Contains('.', StringComparison.Ordinal)))
        {
            return false;
        }

        if (!double.TryParse(s.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var percent)
            || percent <= 0 || double.IsNaN(percent) || double.IsInfinity(percent))
        {
            return false;
        }

        zoom = ZoomLevels.Clamp(percent / 100);
        return true;
    }

    /// <summary>
    /// Reads a page number (1-based, as shown) and returns the page index (0-based), limited to the document; false for
    /// text that is not a whole number or a document without pages.
    /// </summary>
    public static bool TryParsePage(string? text, int pageCount, out int pageIndex)
    {
        pageIndex = 0;
        if (pageCount <= 0 || !int.TryParse(Clean(text), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var page))
        {
            return false;
        }

        pageIndex = Math.Clamp(page - 1, 0, pageCount - 1);
        return true;
    }

    /// <summary>
    /// The part of the zoom field that the first click selects (decision 97): only the number, not " %", so typing
    /// replaces the value and the sign stays ("125 %" → start 0, length 3). Text without a number: all of it.
    /// </summary>
    public static (int Start, int Length) ZoomNumberRange(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (0, 0);
        }

        static bool IsNumberChar(char c) => char.IsAsciiDigit(c) || c is ',' or '.' or '-' or '+';
        var start = 0;
        while (start < text.Length && !IsNumberChar(text[start]))
        {
            start++;
        }

        var end = start;
        while (end < text.Length && IsNumberChar(text[end]))
        {
            end++;
        }

        return end > start ? (start, end - start) : (0, text.Length);
    }

    /// <summary>Without any white space (also protected and narrow spaces).</summary>
    private static string Clean(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
}
