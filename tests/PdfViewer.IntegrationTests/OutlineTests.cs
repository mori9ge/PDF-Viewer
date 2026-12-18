using System.IO;
using PdfViewer.Core.Links;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>L5: reading the outline through real PDFium (<see cref="TocPdf"/>, a file without outline, a cyclic outline).</summary>
public class OutlineTests
{
    [Fact]
    public void Titles_levels_and_targets_are_read()
    {
        using var document = PdfiumDocument.Open(TocPdf.Create());

        var outline = document.ReadOutline(3, CancellationToken.None);
        var all = Flatten(outline.Roots).ToList();

        Assert.Equal(3, outline.SourceId);
        Assert.False(outline.Truncated);
        Assert.Equal(8, outline.Count);
        Assert.Equal(TocPdf.Titles, all.Select(e => e.Title)); // PDFDocEncoding, octal escapes and UTF-16BE
        Assert.Equal(new[] { 0, 1, 2, 1, 0, 1, 1, 0 }, all.Select(e => e.Level));
        Assert.Equal(new int?[] { 0, 1, 1, 2, 3, null, null, 5 }, all.Select(e => e.HasTarget(document.PageCount) ? e.Destination!.Value.PageIndex : (int?)null));

        // Positions: 1.1.1 at y 300 (PDF user space), the GoTo action at 72/500, /Fit and /XYZ null without position.
        Assert.Equal(new LinkDestination(1, 72, 300), all[2].Destination);
        Assert.Equal(new LinkDestination(3, 72, 500), all[4].Destination);
        Assert.Null(all[3].Destination!.Value.UserY);
        Assert.Null(all[7].Destination!.Value.UserY);
    }

    [Fact]
    public void A_document_without_outline_has_none()
    {
        using var document = PdfiumDocument.Open(LinkPdf.Create());

        var outline = document.ReadOutline(1, CancellationToken.None);

        Assert.False(outline.HasEntries);
        Assert.Equal(0, outline.Count);
    }

    [Fact]
    public void A_cyclic_outline_is_read_without_hanging()
    {
        var w = new TestPdfWriter();
        var font = w.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var pages = w.Reserve();
        var content = w.Stream("BT /F1 12 Tf 72 700 Td (Zyklus) Tj ET");
        var page = w.Add($"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {font} 0 R >> >> /Contents {content} 0 R >>");
        w.Set(pages, $"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>");
        var root = w.Reserve();
        var a = w.Reserve();
        var b = w.Reserve();
        var c = w.Reserve();
        w.Set(root, $"<< /Type /Outlines /First {a} 0 R /Last {b} 0 R >>");
        w.Set(a, $"<< /Title (A) /Parent {root} 0 R /Next {b} 0 R /First {c} 0 R /Last {c} 0 R /Dest [{page} 0 R /Fit] >>");
        w.Set(b, $"<< /Title (B) /Parent {root} 0 R /Next {a} 0 R /Dest [{page} 0 R /Fit] >>"); // back to A
        w.Set(c, $"<< /Title (A.1) /Parent {a} 0 R /First {a} 0 R /Last {a} 0 R /Dest [{page} 0 R /Fit] >>"); // child is its grandparent
        var catalog = w.Add($"<< /Type /Catalog /Pages {pages} 0 R /Outlines {root} 0 R >>");
        using var document = PdfiumDocument.Open(w.Build(catalog));

        var outline = document.ReadOutline(1, CancellationToken.None);

        Assert.True(outline.Truncated);
        Assert.Equal(new[] { "A", "B" }, outline.Roots.Select(r => r.Title));
        Assert.Equal(3, outline.Count);
    }

    [SampleFact("toc.pdf")]
    public void The_sample_file_is_the_same_as_the_test_file()
    {
        Assert.Equal(TocPdf.Create(), File.ReadAllBytes(FormDisplayTests.FindSample("toc.pdf")));
    }

    internal static IEnumerable<OutlineEntry> Flatten(IEnumerable<OutlineEntry> entries) =>
        entries.SelectMany(e => new[] { e }.Concat(Flatten(e.Children)));
}
