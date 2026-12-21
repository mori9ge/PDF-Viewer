using PdfViewer.App.Ocr;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Section signs on a scanned page (<c>section-scan.pdf</c> of <c>samples/New-SamplePdfs.ps1</c>, decisions 158, 159): the
/// lines in Arial have "SS"/"S" in the text layer and in the OCR, those in Times New Roman no sign in either.
/// </summary>
public class SectionSignScanTests
{
    private static string FilePath => SampleScript.Get(SampleScript.SectionScan);

    /// <summary>Lines whose signs only the image shows; without OCR they keep a gap.</summary>
    private static readonly string[] OnlyInTheImage =
    {
        "Vergleiche dazu auch §§ 280, 281 BGB und § 8 StVO.",
        "Der Anspruch aus § 985 BGB richtet sich gegen den Besitzer.",
        "Die Regeln der §§ 929 ff. BGB gelten auch in diesem Fall.",
    };

    private static readonly string[] MisreadInTheLayer =
    {
        "Nach § 1 Satz 2 gilt diese Regel nicht mehr.",
        "Die §§ 3 ff. sind hier ebenfalls anzuwenden.",
        "Der Anspruch aus § 433 Abs. 1 BGB besteht weiterhin.",
    };

    private static readonly string[] Unchanged =
    {
        "Arbeitsblatt zur Vorlesung im SS 2026",
        "Weitere Hinweise dazu stehen auf S. 12 im Skript.",
        "Einzelheiten folgen im SS 2026 und auf S. 14 im Skript.",
    };

    [Fact]
    public void The_text_layer_of_the_file_is_corrected_without_ocr()
    {
        using var doc = PdfiumDocument.Open(FilePath);
        var text = doc.GetPageText(0, CancellationToken.None);

        Assert.True(text.IsScanWithTextLayer);
        AssertLines(text, MisreadInTheLayer.Concat(Unchanged));
    }

    [RequiresFact(TestRequirement.GermanOcr)]
    public void Ocr_text_has_the_section_signs_and_leaves_look_alikes_alone()
    {
        AssertLines(WithOcr(), MisreadInTheLayer.Concat(OnlyInTheImage).Concat(Unchanged));
    }

    [RequiresFact(TestRequirement.GermanOcr)]
    public void Search_finds_the_section_and_marks_its_place()
    {
        var text = WithOcr();
        var search = SearchablePageText.Build(0, text);

        // Expected places from the layout of the sample: 11 pt type, baselines 144 (Arial) and 216 (Times New Roman).
        AssertMarked(search, text, "§ 433", 144);
        AssertMarked(search, text, "§ 985", 216);
        Assert.Equal(10, search.Find(SearchNormalizer.NormalizeQuery("§", false), false).Count);
        Assert.Empty(search.Find("§§ 2026", true));
        Assert.Equal(2, search.Find("SS 2026", true).Count);
    }

    [RequiresFact(TestRequirement.GermanOcr)]
    public void The_file_is_not_touched()
    {
        var before = System.IO.File.ReadAllBytes(FilePath);
        _ = WithOcr();
        Assert.Equal(before, System.IO.File.ReadAllBytes(FilePath));
    }

    private static void AssertMarked(SearchablePageText search, PageText text, string query, double baseline)
    {
        var hit = Assert.Single(search.Find(SearchNormalizer.NormalizeQuery(query, false), false));
        var rect = Assert.Single(text.GetRangeRects(hit.Start, hit.End));
        Assert.InRange(rect.Top, baseline - 12, baseline - 6);
        Assert.InRange(rect.Bottom, baseline - 1, baseline + 5);
        Assert.InRange(rect.Width, 20, 34); // sign, space and three digits

        // The sign itself starts right behind the word "aus".
        var aus = text.Text.LastIndexOf("aus", text.CharAt(hit.Start), StringComparison.Ordinal);
        var gap = rect.Left - text.Boxes[aus + 2].Right;
        Assert.InRange(gap, 1, 6);
    }

    private static void AssertLines(PageText text, IEnumerable<string> expected)
    {
        var lines = text.Lines.Select(l => text.GetText(l.Start, l.End)).ToList();
        foreach (var line in expected)
        {
            Assert.True(lines.Exists(l => l.EndsWith(line, StringComparison.Ordinal)), $"'{line}' not in:\n{string.Join('\n', lines)}");
        }
    }

    private static PageText WithOcr()
    {
        using var sources = new PdfiumSources();
        var source = sources.Add(PdfiumDocument.Open(FilePath), SampleScript.SectionScan, FilePath);
        var text = new OcrTextProvider(sources).GetPageText(new PageRef(source.Id, 0), CancellationToken.None);
        Assert.True(text.OcrWordCount > 0, "Windows OCR delivered nothing");
        return text;
    }
}
