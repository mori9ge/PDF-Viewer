using System.IO;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Pdfium;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// H1: the print path against real PDFium. The print PDF (assembled like a save, decision 52) is rendered through the
/// GDI printer path into an enhanced metafile (decision 51): text and paths stay vectors, black text stays dark under a
/// highlighter in the vector and in the raster path, and the print preview built from the live pipeline matches the
/// print path pixel by pixel within a small tolerance (decision 53).
/// </summary>
public sealed class PrintPathTests(ITestOutputHelper output) : IDisposable
{
    private const double Dpi = 150;
    private static readonly AnnotationColor Yellow = AnnotationPalette.DefaultHighlight;
    private static readonly AnnotationColor Red = new(0xE5, 0x39, 0x35);
    private readonly AppTempFolder _temp = new(Path.Combine(Path.GetTempPath(), "PdfViewerPrintTest-" + Guid.NewGuid().ToString("N")));

    public void Dispose()
    {
        if (Directory.Exists(_temp.Root))
        {
            Directory.Delete(_temp.Root, recursive: true);
        }
    }

    /// <summary>A session with a text page (highlight, ink, text box) and the first page of a form (a filled field).</summary>
    internal static async Task<(DocumentSession Session, RectD Highlight)> CreateAnnotatedSessionAsync()
    {
        var sources = new PdfiumSources();
        var text = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Druck", pages: 2)), "druck.pdf", null);
        var session = new DocumentSession(sources, text);
        var form = sources.Add(PdfiumDocument.Open(FormPdf.CreateForm()), "form.pdf", null);
        session.Model.Insert(new[] { new PageRef(form.Id, 0) }, 1);
        await session.WhenFormModelsLoadedAsync();
        Assert.NotNull(session.FormOf(form.Id));
        Assert.True(session.Model.SetFormValue(form.Id, "name", FormValue.OfText("Grüße ß € Müller")));

        var page = session.Model[0];
        var pageText = sources.GetPageText(page, CancellationToken.None);
        var line = pageText.Lines[2].Bounds;
        var highlight = new HighlightAnnotation(AnnotationIds.Next(), Yellow, InkGeometry.MergeLines(new[] { line }).Select(Quad.FromRect).ToList());
        var ink = new InkAnnotation(AnnotationIds.Next(), Red, 3, new[] { (IReadOnlyList<PointD>)new[] { new PointD(100, 500), new PointD(150, 520), new PointD(200, 500), new PointD(260, 550) } });
        var box = new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(0, 0, 0xC0), new RectD(300, 600, 220, 60), "Notiz zum Ausdruck: Grüße", 14);
        Assert.True(session.Model.AddAnnotations(new[] { (page, (Annotation)highlight), (page, (Annotation)ink), (page, (Annotation)box) }));
        return (session, line);
    }

    private PrintTempFile Assemble(DocumentSession session, IReadOnlyList<PageRef> pages, bool annotations) =>
        PrintAssembly.Create(new PdfiumAssembler(session.Sources), pages, PrintAssembly.OptionsFor(session, annotations), _temp, null, CancellationToken.None);

    private static (int Width, int Height) PixelSize(SizeD size) =>
        ((int)Math.Round(size.Width * Dpi / 72), (int)Math.Round(size.Height * Dpi / 72));

    [Fact]
    public void Vector_output_keeps_text_as_paths_and_is_far_smaller_than_a_raster_page()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Vektor", pages: 1)), "v.pdf", null);
        using var temp = PrintAssembly.Create(new PdfiumAssembler(sources), sources.PagesOf(s.Id), new AssembleOptions(), _temp, null, CancellationToken.None);
        using var doc = PdfiumPrintDocument.Open(temp.Path);

        // 300 dpi like a typical laser printer.
        var width = (int)Math.Round(595 * 300 / 72.0);
        var height = (int)Math.Round(842 * 300 / 72.0);
        var emf = PrintTestHelpers.RenderViaEmf(doc, 0, width, height, PrintRenderOptions.Annotations);
        var rasterBytes = (long)width * height * 4;
        output.WriteLine($"EMF {emf.EmfBytes / 1024} KB, raster page {rasterBytes / 1024 / 1024} MB, paths {emf.RecordCounts.GetValueOrDefault(PrintTestHelpers.EmrBeginPath)}, bitmaps {emf.RecordCounts.GetValueOrDefault(PrintTestHelpers.EmrStretchDiBits)}");

        Assert.True(emf.RecordCounts.GetValueOrDefault(PrintTestHelpers.EmrBeginPath) > 100, "glyphs are vector paths");
        Assert.Equal(0, emf.RecordCounts.GetValueOrDefault(PrintTestHelpers.EmrStretchDiBits)); // nothing rasterized
        Assert.True(emf.EmfBytes * 20L < rasterBytes, "vector spool data is far smaller than one raster page");
        Assert.True(FormDisplayTestsDark(emf.Pixels) > 2000, "text is drawn");
    }

    private static int FormDisplayTestsDark(byte[] bgra)
    {
        var dark = 0;
        for (var i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i] < 100 && bgra[i + 1] < 100 && bgra[i + 2] < 100)
            {
                dark++;
            }
        }

        return dark;
    }

    [Fact]
    public async Task Black_text_stays_dark_under_the_highlighter_in_the_vector_and_the_raster_path()
    {
        var (session, line) = await CreateAnnotatedSessionAsync();
        using (session)
        {
            using var temp = Assemble(session, new[] { session.Model[0] }, annotations: true);
            using var doc = PdfiumPrintDocument.Open(temp.Path);
            var (width, height) = PixelSize(doc.GetPageSize(0));
            var emf = PrintTestHelpers.RenderViaEmf(doc, 0, width, height, PrintRenderOptions.Annotations);
            byte[] raster;
            using (var page = doc.LoadPage(0))
            using (var band = page.RenderBand(width, height, 0, 0, height, PrintRenderOptions.Annotations, CancellationToken.None))
            {
                raster = band.Pixels[..(width * height * 4)];
            }

            foreach (var (name, pixels) in new[] { ("vector", emf.Pixels), ("raster", raster) })
            {
                var (marker, dark, total) = CountInside(pixels, width, line);
                output.WriteLine($"{name}: {marker} marker pixels, {dark} dark pixels of {total} in the highlighted line");
                Assert.True(marker > total / 3, $"{name}: the line is highlighted");
                Assert.True(dark > total / 30, $"{name}: the text in the highlight stays dark");
            }
        }
    }

    /// <summary>Marker-colored (yellow) and dark pixels inside a page rectangle (points, page at 0,0).</summary>
    private static (int Marker, int Dark, int Total) CountInside(byte[] bgra, int width, RectD rect)
    {
        int marker = 0, dark = 0, total = 0;
        var scale = Dpi / 72;
        for (var y = (int)(rect.Top * scale) + 1; y < (int)(rect.Bottom * scale) - 1; y++)
        {
            for (var x = (int)(rect.Left * scale) + 1; x < (int)(rect.Right * scale) - 1; x++)
            {
                var i = ((y * width) + x) * 4;
                var (b, g, r) = (bgra[i], bgra[i + 1], bgra[i + 2]);
                total++;
                if (r > 220 && g > 200 && b < 170)
                {
                    marker++;
                }
                else if (r < 90 && g < 90 && b < 90)
                {
                    dark++;
                }
            }
        }

        return (marker, dark, total);
    }

    /// <summary>
    /// The preview (live pipeline: tile render path, multiplied highlights, vector ink and text boxes, form values through
    /// the form environment) against the print PDF as PDFium renders it for printing (<c>FPDF_PRINTING</c>, the
    /// written annotations, the flattened fields). Both are anti-aliased bitmaps, so the tolerance is tight. The GDI
    /// printer path of the same file is compared end to end through the spooler in <c>PrintJobTests</c>.
    /// </summary>
    [Fact]
    public async Task Preview_from_the_live_pipeline_matches_the_print_pdf()
    {
        PdfiumGlyphOutlines.Get(); // text box outlines (the views load them in the background)
        var (session, _) = await CreateAnnotatedSessionAsync();
        using (session)
        {
            var pages = new[] { session.Model[0], session.Model[1] }; // text page with annotations, form page with a value
            using var temp = Assemble(session, pages, annotations: true);
            using var doc = PdfiumPrintDocument.Open(temp.Path);
            for (var i = 0; i < pages.Length; i++)
            {
                var (width, height) = PixelSize(doc.GetPageSize(i));
                byte[] printed;
                using (var printPage = doc.LoadPage(i))
                using (var band = printPage.RenderBand(width, height, 0, 0, height, PrintRenderOptions.Annotations, CancellationToken.None))
                {
                    printed = band.Pixels[..(width * height * 4)];
                }

                var preview = RenderPreview(session, pages[i], width, height, annotations: true);
                var (max, mean) = PrintTestHelpers.CompareBlocks(preview, printed, width, height, 8);
                output.WriteLine($"page {i + 1}: block difference max {max:F1}, mean {mean:F2} (0..255)");
                Assert.True(mean < 0.5, $"page {i + 1}: mean block difference {mean:F2}");
                Assert.True(max < 40, $"page {i + 1}: largest block difference {max:F1} (a missing or shifted element is far above 60)");
            }
        }
    }

    /// <summary>What the print preview shows for a page (bitmap from the live pipeline plus vector annotations), as BGRA.</summary>
    internal static byte[] RenderPreview(DocumentSession session, PageRef page, int width, int height, bool annotations)
    {
        var pageAnnotations = annotations ? session.Model.GetAnnotations(page) : null;
        var unrotated = session.Sources.Get(page.SourceId).Document.GetPageSize(page.SourcePageIndex);
        var baseBitmap = PrintPreviewRenderer.RenderBase(session, page, width, height, annotations, CancellationToken.None);
        return PrintTestHelpers.OnSta(() => PrintTestHelpers.PixelsOf(PrintPreviewRenderer.Compose(baseBitmap, pageAnnotations, page, unrotated, width, height)));
    }

    [Fact]
    public async Task Without_annotations_neither_preview_nor_print_shows_them()
    {
        PdfiumGlyphOutlines.Get();
        var (session, line) = await CreateAnnotatedSessionAsync();
        using (session)
        {
            var page = session.Model[0];
            using var temp = Assemble(session, new[] { page }, annotations: false);
            using var doc = PdfiumPrintDocument.Open(temp.Path);
            var (width, height) = PixelSize(doc.GetPageSize(0));
            var printed = PrintTestHelpers.RenderViaEmf(doc, 0, width, height, PrintRenderOptions.None).Pixels;
            var baseBitmap = PrintPreviewRenderer.RenderBase(session, page, width, height, annotations: false, CancellationToken.None);
            var unrotated = session.Sources.Get(page.SourceId).Document.GetPageSize(page.SourcePageIndex);
            var preview = PrintTestHelpers.OnSta(() => PrintTestHelpers.PixelsOf(PrintPreviewRenderer.Compose(baseBitmap, null, page, unrotated, width, height)));

            foreach (var (name, pixels) in new[] { ("print", printed), ("preview", preview) })
            {
                Assert.Equal(0, CountInside(pixels, width, line).Marker); // no highlight
                Assert.Equal(0, RedPixels(pixels)); // no ink
            }
        }
    }

    private static int RedPixels(byte[] bgra)
    {
        var red = 0;
        for (var i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i + 2] > 180 && bgra[i + 1] < 110 && bgra[i] < 110)
            {
                red++;
            }
        }

        return red;
    }
}
