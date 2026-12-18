using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// Builds pages with metrics (angle, font size) like the PDFium text layer delivers them: loose boxes of
/// 0.6 × font size width and 1.2 × font size height, characters in the order they are added (content order).
/// Horizontal text reads left to right (y = top of the box), diagonal text rises to the upper right (display angle
/// 315°, the typical watermark), vertical text reads bottom to top (270°) or top to bottom (90°).
/// </summary>
internal sealed class SyntheticPageBuilder
{
    private readonly List<char> _chars = new();
    private readonly List<CharBox> _boxes = new();
    private readonly List<CharMetrics> _metrics = new();

    public static double CharWidth(double fontSize) => 0.6 * fontSize;

    public static double CharHeight(double fontSize) => 1.2 * fontSize;

    public SyntheticPageBuilder Line(string text, double x, double y, double fontSize = 10)
    {
        foreach (var c in text)
        {
            Add(c, new RectD(x, y, CharWidth(fontSize), CharHeight(fontSize)), 0, fontSize);
            x += CharWidth(fontSize);
        }

        return this;
    }

    /// <summary>Text rotated 45° counter-clockwise (rising to the right), starting with its baseline at (x, y).</summary>
    public SyntheticPageBuilder Diagonal(string text, double x, double y, double fontSize)
    {
        var step = CharWidth(fontSize);
        var size = (CharWidth(fontSize) + CharHeight(fontSize)) * Math.Sqrt(0.5);
        for (var i = 0; i < text.Length; i++)
        {
            var cx = x + (i * step * Math.Sqrt(0.5));
            var cy = y - (i * step * Math.Sqrt(0.5));
            Add(text[i], new RectD(cx - (size / 2), cy - (size / 2), size, size), 315, fontSize);
        }

        return this;
    }

    /// <summary>Vertical text at x (left edge of the boxes). reading 270: from y upwards; reading 90: from y downwards.</summary>
    public SyntheticPageBuilder Vertical(string text, double x, double y, int reading, double fontSize = 10)
    {
        var w = CharHeight(fontSize);
        var h = CharWidth(fontSize);
        foreach (var c in text)
        {
            var top = reading == 270 ? y - h : y;
            Add(c, new RectD(x, top, w, h), reading, fontSize);
            y += reading == 270 ? -h : h;
        }

        return this;
    }

    /// <summary>A generated line break (two characters without box), as PDFium inserts between lines.</summary>
    public SyntheticPageBuilder Break()
    {
        foreach (var c in "\r\n")
        {
            _chars.Add(c);
            _boxes.Add(CharBox.None);
            _metrics.Add(CharMetrics.Generated);
        }

        return this;
    }

    public PageText Build(TextLayoutOptions? options = null) =>
        new(0, new string(_chars.ToArray()), _boxes.ToArray(), _metrics.ToArray(), options);

    /// <summary>The same characters as raw text (before layout), as the search index gets them.</summary>
    public RawPageText Raw() => new(0, new string(_chars.ToArray()), _boxes.ToArray(), _metrics.ToArray(), false);

    /// <summary>Adds a character without box (a space PDFium generated between words).</summary>
    public SyntheticPageBuilder Generated(char c)
    {
        _chars.Add(c);
        _boxes.Add(CharBox.None);
        _metrics.Add(CharMetrics.Generated);
        return this;
    }

    private void Add(char c, RectD box, float angle, double fontSize)
    {
        _chars.Add(c);
        _boxes.Add(CharBox.FromRect(box));
        _metrics.Add(new CharMetrics(angle, (float)fontSize, false));
    }
}
