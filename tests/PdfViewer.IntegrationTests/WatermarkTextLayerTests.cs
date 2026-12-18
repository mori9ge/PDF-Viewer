using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Creates real PDFs with PDFium (running text, a large light-gray diagonal watermark drawn behind or between the
/// lines, a rotated margin note, a pseudo-bold line) and checks selection through the real PDFium text layer.
/// </summary>
public class WatermarkTextLayerTests
{
    /// <summary>How the pseudo-bold copy of line 21 is drawn.</summary>
    public enum PseudoBold
    {
        None,

        /// <summary>Directly after the original text object.</summary>
        Immediate,

        /// <summary>Character by character, two lines later in the content stream.</summary>
        PerCharacter,
    }

    private const double PageWidth = 595;
    private const double PageHeight = 842;
    private const double Left = 56;
    private const double FirstBaseline = 760;
    private const double Leading = 15;

    private static readonly string[] Lines = Enumerable.Range(1, 30)
        .Select(i => $"Zeile {i:00}: Der schnelle braune Fuchs springt ueber den faulen Hund.")
        .ToArray();

    /// <summary>
    /// <paramref name="watermarkPosition"/>: -1 draws the watermark before all text (behind it), otherwise after that
    /// line in content order (between the lines of the PDFium character stream).
    /// </summary>
    internal static byte[] CreateWatermarkPdf(int watermarkPosition, PseudoBold pseudoBold = PseudoBold.PerCharacter, int rotation = 0)
    {
        using var builder = new PdfiumPdfBuilder();
        var page = builder.AddPage(PageWidth, PageHeight);
        if (rotation != 0)
        {
            builder.SetRotation(page, rotation);
        }

        void Watermark() => builder.AddText(page, "VERTRAULICH", 110, 90, 160, angle: 45, gray: 190, alpha: 140);

        if (watermarkPosition < 0)
        {
            Watermark();
        }

        for (var i = 0; i < Lines.Length; i++)
        {
            var y = FirstBaseline - (i * Leading);

            // Line 21 is set in Courier (monospaced), so the positions of a per-character copy are known.
            builder.AddText(page, Lines[i], 11, Left, y, font: i == 20 ? "Courier" : "Helvetica");
            if (pseudoBold == PseudoBold.Immediate && i == 20)
            {
                // Same text object again: PDFium's text layer drops it itself.
                builder.AddText(page, Lines[20], 11, Left + 0.3, y, font: "Courier");
            }
            else if (pseudoBold == PseudoBold.PerCharacter && i == 22)
            {
                // Copy drawn character by character, two lines later: reaches the text layer twice.
                var y20 = FirstBaseline - (20 * Leading);
                for (var k = 0; k < Lines[20].Length; k++)
                {
                    builder.AddText(page, Lines[20][k].ToString(), 11, Left + 0.3 + (k * 0.6 * 11), y20, font: "Courier");
                }
            }

            if (i == watermarkPosition)
            {
                Watermark();
            }
        }

        // Margin note along the right edge, reading bottom to top.
        builder.AddText(page, "Kopie fuer Max Mustermann - nur intern", 8, PageWidth - 20, 120, angle: 90, gray: 110);
        return builder.ToArray();
    }

    private static PageText LoadPage(byte[] pdf)
    {
        using var doc = PdfiumDocument.Open(pdf);
        return doc.GetPageText(0, CancellationToken.None);
    }

    /// <summary>Display point in the middle of the line's band, a fraction along the line.</summary>
    private static PointD PointOnLine(PageText text, int line, double fraction)
    {
        var b = text.Lines[line].Bounds;
        return new PointD(b.Left + (b.Width * fraction), b.Top + (b.Height / 2));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(9)]
    public void Line_selection_returns_exactly_the_line_without_watermark_letters(int watermarkPosition)
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition));

        Assert.Equal(Lines.Length, text.Streams[0].LineCount);
        Assert.Contains(text.Classes, c => c == CharClassification.Decorative);
        for (var i = 0; i < Lines.Length; i++)
        {
            var hit = text.HitTest(PointOnLine(text, i, 0.4), maxDistance: 1)!.Value;
            var model = new SelectionModel();
            model.SelectLine(0, text, text.ReadingPositionOf(hit.CharIndex));

            Assert.Equal(Lines[i], SelectionText.Build(model, _ => text));
        }
    }

    [Fact]
    public void Drag_across_the_watermark_position_in_the_content_stream_copies_lines_in_order()
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9));
        var model = new SelectionModel();
        var a = text.HitTest(PointOnLine(text, 8, 0))!.Value;
        model.Start(new TextPosition(0, a.Caret), a.Stream);
        var f = text.HitTest(PointOnLine(text, 11, 1), stream: model.Stream)!.Value;
        model.ExtendTo(new TextPosition(0, f.Caret));

        var copied = SelectionText.Build(model, _ => text);

        Assert.Equal(string.Join(" ", Lines[8..12]), copied.Replace(Environment.NewLine, " ", StringComparison.Ordinal)); // order, not paragraphs
    }

    [Fact]
    public void Highlight_rectangles_lie_on_the_text_line()
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9));
        var model = new SelectionModel();
        model.SelectLine(0, text, text.Lines[5].Start);

        var rect = Assert.Single(model.GetPageRects(0, text));

        // 11 pt Helvetica: loose box ascent+descent ~ 12.3 pt around the baseline at 842 - 685 = 157.
        var baselineY = PageHeight - (FirstBaseline - (5 * Leading));
        Assert.InRange(rect.Height, 10, 14);
        Assert.InRange(baselineY, rect.Top, rect.Bottom);
        Assert.InRange(rect.Left, Left - 1, Left + 1);
    }

    [Theory]
    [InlineData(PseudoBold.Immediate, false)] // PDFium itself drops a repetition that directly follows its original
    [InlineData(PseudoBold.PerCharacter, true)] // a per-character copy reaches the text layer: classified as Duplicate
    public void Pseudo_bold_line_is_copied_once(PseudoBold variant, bool expectDuplicates)
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9, pseudoBold: variant));
        var model = new SelectionModel();
        model.SelectLine(0, text, text.Lines[20].Start);

        Assert.Equal(Lines[20], SelectionText.Build(model, _ => text));
        Assert.Equal(Lines.Length, text.Streams[0].LineCount);
        Assert.Equal(expectDuplicates, text.Classes.Contains(CharClassification.Duplicate));
    }

    [Fact]
    public void Margin_note_is_a_separate_rotated_stream()
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9));

        var margin = Assert.Single(text.Streams.Skip(1));
        Assert.Equal(TextOrientation.Rotated270, margin.Orientation);
        Assert.Equal("Kopie fuer Max Mustermann - nur intern", text.GetText(margin.Start, margin.End));
    }

    [Fact]
    public void Select_all_and_search_ignore_the_watermark()
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9));
        var model = new SelectionModel();
        model.SelectAll(1);

        Assert.Equal(string.Join(" ", Lines), SelectionText.Build(model, _ => text).Replace(Environment.NewLine, " ", StringComparison.Ordinal)); // order, not paragraphs
        Assert.Empty(TextSearch.FindInPage(0, text, "VERTRAULICH"));
    }

    [Fact]
    public void Rotated_page_keeps_watermark_handling()
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9, rotation: 90));

        Assert.Equal(TextOrientation.Rotated90, text.Orientation);
        Assert.Equal(Lines.Length, text.Streams[0].LineCount);
        var model = new SelectionModel();
        model.SelectLine(0, text, text.Lines[3].Start);
        Assert.Equal(Lines[3], SelectionText.Build(model, _ => text));
    }

    [Fact]
    public void Angles_and_font_sizes_come_from_pdfium()
    {
        var text = LoadPage(CreateWatermarkPdf(watermarkPosition: 9));

        var w = text.Text.IndexOf('V', StringComparison.Ordinal);
        Assert.Equal(315, text.Metrics[w].Angle, 1);
        Assert.Equal(110, text.Metrics[w].FontSize, 1);
        var z = text.Text.IndexOf('Z', StringComparison.Ordinal);
        Assert.Equal(0, text.Metrics[z].Angle, 1);
        Assert.Equal(11, text.Metrics[z].FontSize, 1);
        var k = text.Text.IndexOf('K', StringComparison.Ordinal);
        Assert.Equal(270, text.Metrics[k].Angle, 1);
    }
}
