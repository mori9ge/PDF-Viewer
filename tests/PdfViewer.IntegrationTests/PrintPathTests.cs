using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// H1: the print path against real PDFium. The pages, put together like a save (decision 52), are drawn by the print worker as the app draws
/// them on a printer (decision 174), here into a bitmap: text and paths stay vectors, black text stays dark under a highlighter in the vector
/// and in the raster path, and the print preview built from the live pipeline matches the print path pixel by pixel within a small
/// tolerance (decision 53).
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed class PrintPathTests(ITestOutputHelper output)
{
    private const double Dpi = 150;
    private static readonly AnnotationColor Yellow = AnnotationPalette.DefaultHighlight;
    private static readonly AnnotationColor Red = new(0xE5, 0x39, 0x35);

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

    private static SandboxedPrint Prepare(DocumentSession session, IReadOnlyList<PageRef> pages, bool annotations) =>
        new PdfiumAssembler(session.Sources).PreparePrint(pages, PrintAssembly.OptionsFor(session, annotations), null, CancellationToken.None);

    private static PageRecording Record(SandboxedPrint print, int page, int width, int height, bool annotations) =>
        print.RecordPage(page, new PrintTarget(width, height, 0, 0, width, height, 0, 0, width, height, 0), annotations)!;

    private static (int Width, int Height) PixelSize(SizeD size) =>
        ((int)Math.Round(size.Width * Dpi / 72), (int)Math.Round(size.Height * Dpi / 72));

    [RequiresFact(TestRequirement.Sandbox)]
    public void Vector_output_keeps_text_as_paths_and_is_far_smaller_than_a_raster_page()
    {
        var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Vektor", pages: 1)), "v.pdf", null);
        using var session = new DocumentSession(sources, s);
        using var print = Prepare(session, session.Model.Pages, annotations: true);

        // 300 dpi like a typical laser printer.
        var width = (int)Math.Round(595 * 300 / 72.0);
        var height = (int)Math.Round(842 * 300 / 72.0);
        var recording = Record(print, 0, width, height, annotations: true);
        var drawn = new PrintTestHelpers.CountingTarget();
        recording.Play(drawn, CancellationToken.None);
        var rasterBytes = (long)width * height * 4;
        output.WriteLine($"recording {recording.Length / 1024} KB, raster page {rasterBytes / 1024 / 1024} MB, paths {drawn.Paths}, bitmaps {drawn.Bitmaps}");

        Assert.True(drawn.Paths > 100, "glyphs are vector paths");
        Assert.Equal(0, drawn.Bitmaps); // nothing rasterized
        Assert.True(recording.Length * 20L < rasterBytes, "vector spool data is far smaller than one raster page");
        Assert.True(FormDisplayTestsDark(PrintTestHelpers.Draw(recording, width, height)) > 2000, "text is drawn");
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

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Black_text_stays_dark_under_the_highlighter_in_the_vector_and_the_raster_path()
    {
        var (session, line) = await CreateAnnotatedSessionAsync();
        using (session)
        {
            using var print = Prepare(session, new[] { session.Model[0] }, annotations: true);
            var (width, height) = PixelSize(session.PageSizes[0]);
            var vector = PrintTestHelpers.Draw(Record(print, 0, width, height, annotations: true), width, height);
            var raster = PrintTestHelpers.Band(print, 0, width, height, 0, 0, height, true, false);
            foreach (var (name, pixels) in new[] { ("vector", vector), ("raster", raster) })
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
    /// The preview (live pipeline: tile render path, multiplied highlights, vector ink and text boxes, form values through the form environment)
    /// against what the worker prints: its bands (both are anti-aliased, so the tolerance is tight) and its recordings, which GDI draws
    /// without anti-aliasing. End to end through the spooler: <c>PrintJobTests</c>.
    /// </summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Preview_from_the_live_pipeline_matches_the_print_pdf()
    {
        PdfiumGlyphOutlines.Get(); // text box outlines (the views load them in the background)
        var (session, _) = await CreateAnnotatedSessionAsync();
        using (session)
        {
            var pages = new[] { session.Model[0], session.Model[1] }; // text page with annotations, form page with a value
            using var print = Prepare(session, pages, annotations: true);
            for (var i = 0; i < pages.Length; i++)
            {
                var (width, height) = PixelSize(session.PageSizes[i]);
                var printed = PrintTestHelpers.Band(print, i, width, height, 0, 0, height, true, false);
                var preview = RenderPreview(session, pages[i], width, height, annotations: true);
                var (max, mean) = PrintTestHelpers.CompareBlocks(preview, printed, width, height, 8);
                output.WriteLine($"page {i + 1}: block difference max {max:F1}, mean {mean:F2} (0..255)");
                Assert.True(mean < 0.5, $"page {i + 1}: mean block difference {mean:F2}");
                Assert.True(max < 40, $"page {i + 1}: largest block difference {max:F1} (a missing or shifted element is far above 60)");
                var drawn = PrintTestHelpers.Draw(Record(print, i, width, height, annotations: true), width, height);
                (max, mean) = PrintTestHelpers.CompareBlocks(preview, drawn, width, height, 8);
                output.WriteLine($"page {i + 1} as vectors: block difference max {max:F1}, mean {mean:F2}");
                Assert.True(mean < 1.0 && max < 70, $"page {i + 1} as vectors: mean {mean:F2}, max {max:F1}");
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

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Without_annotations_neither_preview_nor_print_shows_them()
    {
        PdfiumGlyphOutlines.Get();
        var (session, line) = await CreateAnnotatedSessionAsync();
        using (session)
        {
            var page = session.Model[0];
            using var print = Prepare(session, new[] { page }, annotations: false);
            var (width, height) = PixelSize(session.PageSizes[0]);
            var printed = PrintTestHelpers.Draw(Record(print, 0, width, height, annotations: false), width, height);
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
