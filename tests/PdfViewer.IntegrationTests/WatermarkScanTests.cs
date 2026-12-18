using PdfViewer.App.Ocr;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The scan sample <c>watermark-scan.pdf</c> of <c>samples/New-SamplePdfs.ps1</c> (decision 126, replaces a real scan
/// with the same defects): a scanned page (/Rotate 270) with an invisible OCR text layer. The diagonal watermark and the
/// rotated margin note are part of the scanned image; the layer gives every word its own font size, misses the words
/// under the watermark, misreads others and turns the margin note into stray characters.
/// </summary>
[Collection(AppLogTestGroup.Name)]
public class WatermarkScanTests
{
    private static string FilePath => SampleScript.Get(SampleScript.WatermarkScan);

    private static PageText Load()
    {
        using var doc = PdfiumDocument.Open(FilePath);
        return doc.GetPageText(0, CancellationToken.None);
    }

    private static string LineAt(PageText text, string needle)
    {
        var i = text.Text.IndexOf(needle, StringComparison.Ordinal);
        Assert.True(i >= 0, $"'{needle}' not in the text");
        var model = new SelectionModel();
        model.SelectLine(0, text, text.ReadingPositionOf(i));
        return SelectionText.Build(model, _ => text);
    }

    [Fact]
    public void Line_bands_do_not_overlap_and_have_line_height()
    {
        var text = Load();
        var median = text.Lines.Select(l => l.Height).Order().ElementAt(text.Lines.Count / 2);
        for (var i = 1; i < text.Lines.Count; i++)
        {
            var a = text.Lines[i - 1];
            var b = text.Lines[i];
            if (a.StreamIndex == b.StreamIndex && a.Row != b.Row) // margin labels are a stream of their own
            {
                Assert.True(b.V0 >= a.V1 - 0.01, $"line {i} band overlaps line {i - 1}");
            }
        }

        // Body lines (not the headings) stay close to the median line height.
        var body = LineAt(text, "Meister");
        Assert.InRange(text.Lines.Count(l => l.Height > 1.6 * median), 0, 3);
        Assert.False(string.IsNullOrEmpty(body));
    }

    [Fact]
    public void Line_selection_returns_exactly_that_line()
    {
        var text = Load();
        Assert.Equal("den Meister beraten und noch vor der Probefahrt um etwas Geduld gebeten.", LineAt(text, "Meister"));
        Assert.Equal("Vor der Arbeit pruefen:", LineAt(text, "Vor der Arbeit"));
        var bevor = LineAt(text, "Bevor neue");
        Assert.StartsWith("Bevor neue Belaege montiert werden", bevor, StringComparison.Ordinal);
        Assert.EndsWith("in den Montagestaender und", bevor, StringComparison.Ordinal);
    }

    [Fact]
    public void Ocr_noise_of_the_margin_note_forms_its_own_lines()
    {
        var text = Load();
        var noise = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var b = text.Boxes[i];
            if (!b.HasBox || b.Left > 20)
            {
                continue;
            }

            noise++;
            var line = text.Lines[text.LineIndexOfPosition(text.ReadingPositionOf(i))];
            Assert.True(line.Bounds.Right < 40, $"margin character '{text.Text[i]}' was merged into a body line");
        }

        Assert.True(noise > 0, "the sample has no stray characters at the margin");
    }

    /// <summary>
    /// The page's text after the OCR gap filling of the app (needs an OCR language). The app catches every OCR failure and
    /// keeps the text layer of the file, so a run without any recognized word fails here with the app's log (decision 141).
    /// </summary>
    private static PageText LoadWithOcr()
    {
        var path = FilePath;
        using var log = new LogCapture(LogPolicy.Debug);
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(path), SampleScript.WatermarkScan, path);
        var text = new OcrTextProvider(sources).GetPageText(new PageRef(source.Id, 0), CancellationToken.None);
        Assert.True(text.OcrWordCount > 0, "Windows OCR delivered nothing. Log of the app: " + log.Text());
        return text;
    }

    [Fact]
    public void Page_is_detected_as_scan_with_ocr_layer()
    {
        var text = Load();
        Assert.True(text.IsScanWithTextLayer);
        Assert.Equal(0, text.OcrWordCount);
    }

    [RequiresFact(TestRequirement.OcrLanguage)]
    public void Ocr_fills_the_words_missing_under_the_watermark()
    {
        var text = LoadWithOcr();

        Assert.True(text.OcrWordCount > 300, $"only {text.OcrWordCount} OCR words");
        var layer = Load().Text;
        var all = text.GetText(0, text.ExcludedStart);
        foreach (var missing in new[] { "Werkzeug nur im Transportwagen", "bis der Wagen", "Kompressoren", "Verstauen in der Ecke" })
        {
            Assert.DoesNotContain(missing, layer, StringComparison.Ordinal);
            Assert.Contains(missing, all, StringComparison.Ordinal);
        }

        // Formerly "Liegt" ... gap ... "verrutschK es bei jeder Fahrt," as two parts of a split row.
        var liegt = LineAt(text, "Liegt");
        Assert.StartsWith("Liegt dagegen das Werkzeug", liegt, StringComparison.Ordinal);
        Assert.Contains("Transportwagen", liegt, StringComparison.Ordinal);
        Assert.EndsWith("Fahrt,", liegt, StringComparison.Ordinal);
        Assert.DoesNotContain('\t', liegt);

        // No word twice: the layer's reading ("verrutschK") is replaced, not added next to the OCR's.
        Assert.Single(liegt.Split(' '), t => t.StartsWith("Liegt", StringComparison.Ordinal));
        Assert.Single(liegt.Split(' '), t => t.StartsWith("verrutsch", StringComparison.OrdinalIgnoreCase));
    }

    [RequiresFact(TestRequirement.GermanOcr)]
    public void Misreadings_of_the_pdf_layer_are_replaced_by_the_ocr_text()
    {
        var text = LoadWithOcr();

        var all = text.GetText(0, text.ExcludedStart);

        // Misread in the file's layer as "verrutschK", "ausgeraeurnt", "Montagesfaender", "$ 12".
        foreach (var expected in new[] { "verrutscht, es bei jeder Fahrt", "ausgeraeumt ist oder die", "Ein schwerer Montagestaender bleibt", "Einteilung nach § 12." })
        {
            Assert.Contains(expected, all, StringComparison.Ordinal);
        }

        foreach (var misread in new[] { "verrutschK", "ausgeraeurnt", "Montagesfaender", "$" })
        {
            Assert.DoesNotContain(misread, all, StringComparison.Ordinal);
        }

        // The layer's "Rn" that Windows OCR skips at 300 dpi is kept in its gap.
        Assert.Contains("Handbuch 2, Rn 47", all, StringComparison.Ordinal);

        // The stray characters the scanner's OCR made of the rotated margin note ("E", "{}", "C") are gone.
        Assert.DoesNotContain(text.Lines, l => l.Bounds.Right < 40);
    }

    [RequiresFact(TestRequirement.GermanOcr)]
    public void Copied_paragraphs_break_only_at_paragraph_ends_and_section_signs_are_restored()
    {
        var text = LoadWithOcr();

        var paragraphs = text.GetText(0, text.ExcludedStart).Split(Environment.NewLine);

        // The paragraph over the watermark, four lines on the page, is one copied line.
        var p = Assert.Single(paragraphs, l => l.StartsWith("Liegt dagegen", StringComparison.Ordinal));
        Assert.Contains("verrutscht, es bei jeder Fahrt, und die Schrauben", p, StringComparison.Ordinal);
        Assert.Contains("bis der Wagen ausgeraeumt ist oder die Kiste", p, StringComparison.Ordinal);
        Assert.EndsWith("Einteilung nach § 12.", p, StringComparison.Ordinal); // "$" in the layer, no sign in the OCR

        // Line-end hyphen of a compound stays without a space; the heading after the paragraph is its own line.
        Assert.Contains(paragraphs, l => l.Contains("nicht nur bei PKW-Anhaengern", StringComparison.Ordinal));
        Assert.Contains(paragraphs, l => l.StartsWith("3. Schwere", StringComparison.Ordinal));
        Assert.Contains(paragraphs, l => l.StartsWith("Verstauen in der Ecke", StringComparison.Ordinal));
    }

    [RequiresFact(TestRequirement.GermanOcr)]
    public void Margin_labels_are_not_copied_into_the_paragraph_next_to_them()
    {
        var text = LoadWithOcr();

        // "Beispiel:" stands in a box left of the second line of this paragraph.
        var body = text.GetText(text.Streams[0].Start, text.Streams[0].End).Split(Environment.NewLine);
        Assert.Contains(body, l => l.Contains("Er wird durch den Meister beraten", StringComparison.Ordinal));
        Assert.DoesNotContain(body, l => l.Contains("Beispiel:", StringComparison.Ordinal) || l.Contains("Ergebnis:", StringComparison.Ordinal));

        var labels = Assert.Single(text.Streams, s => s.Index > 0 && !s.IsOtherAngle && text.GetText(s.Start, s.End).Contains("Beispiel:", StringComparison.Ordinal));
        Assert.Contains("Ergebnis:", text.GetText(labels.Start, labels.End), StringComparison.Ordinal);
    }

    [RequiresFact(TestRequirement.OcrLanguage)]
    public void Body_lines_highlight_without_holes_after_ocr()
    {
        var text = LoadWithOcr();

        var first = text.LineIndexOfPosition(text.ReadingPositionOf(text.Text.IndexOf("Liegt", StringComparison.Ordinal)));
        var last = text.LineIndexOfPosition(text.ReadingPositionOf(text.Text.IndexOf("Verstauen", StringComparison.Ordinal)));
        Assert.True(last > first);
        for (var i = first; i <= last; i++)
        {
            var line = text.Lines[i];
            if (line.Bounds.Right < 40)
            {
                continue; // OCR noise of the margin note
            }

            Assert.Single(text.GetRangeRects(line.Start, line.End));
        }
    }

    [Fact]
    public void Dragging_over_two_lines_gives_two_stacked_highlights()
    {
        var text = Load();
        var start = text.ReadingPositionOf(text.Text.IndexOf("Bevor neue", StringComparison.Ordinal));
        var startLine = text.LineIndexOfPosition(start);
        var end = text.Lines[startLine + 1].End;

        var rects = text.GetRangeRects(start, end);

        Assert.Equal(2, rects.Count);
        Assert.True(rects[1].Top >= rects[0].Bottom - 0.01, "the two line highlights must not overlap");
    }
}
