using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Documents;
using PdfViewer.Core.Documents;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// PDFium as the writing library: pages from several sources (also with compressed object streams), duplicates,
/// rotation, images. The result must reopen with the right page count, order, rotation and an intact text layer.
/// </summary>
public class AssemblerTests
{
    private static string FirstLine(PdfiumDocument doc, int page)
    {
        var text = doc.GetPageText(page, CancellationToken.None);
        return text.Lines.Count == 0 ? string.Empty : text.GetText(text.Lines[0].Start, text.Lines[0].End);
    }

    private static byte[] Assemble(PdfiumSources sources, IReadOnlyList<PageRef> pages, List<double>? progress = null)
    {
        using var ms = new MemoryStream();
        new PdfiumAssembler(sources).Assemble(pages, ms, progress is null ? null : new SyncProgress(progress), CancellationToken.None);
        return ms.ToArray();
    }

    [Fact]
    public void Pages_of_several_sources_in_new_order_with_duplicates_and_rotation()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Alpha", pages: 3)), "a.pdf", null);
        var b = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Beta", pages: 2)), "b.pdf", null);
        var pages = new[]
        {
            new PageRef(b.Id, 1), new PageRef(a.Id, 0), new PageRef(a.Id, 2, 90), new PageRef(b.Id, 1), new PageRef(a.Id, 1, 270),
        };
        var progress = new List<double>();

        using var result = PdfiumDocument.Open(Assemble(sources, pages, progress));

        Assert.Equal(5, result.PageCount);
        Assert.Equal(new[] { "Beta Seite 2", "Alpha Seite 1", "Alpha Seite 3", "Beta Seite 2", "Alpha Seite 2" }, Enumerable.Range(0, 5).Select(p => FirstLine(result, p)));
        Assert.Equal(new[] { 0, 0, 90, 0, 270 }, Enumerable.Range(0, 5).Select(result.GetPageRotation));
        Assert.Equal(new Core.SizeD(842, 595), result.GetPageSize(2));
        Assert.Equal(1.0, progress[^1]);
        Assert.True(progress.SequenceEqual(progress.Order()), "progress only grows");
    }

    [Fact]
    public void Text_layer_and_vector_content_are_kept_not_rasterized()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(WatermarkTextLayerTests.CreateWatermarkPdf(9)), "wm.pdf", null);

        var bytes = Assemble(sources, new[] { new PageRef(a.Id, 0) });
        using var result = PdfiumDocument.Open(bytes);
        var text = result.GetPageText(0, CancellationToken.None);

        Assert.Equal(30, text.Streams[0].LineCount);
        Assert.Contains(text.Classes, c => c == Core.Text.CharClassification.Decorative); // the watermark is still text
        Assert.DoesNotContain("/Subtype /Image", Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
        Assert.True(bytes.Length < 64 * 1024, $"no raster images, small file ({bytes.Length} bytes)");
    }

    [Fact]
    public void Source_with_compressed_object_and_xref_streams_is_copied()
    {
        var objStm = ObjectStreamPdf.Create("Seite aus Objektstrom");
        Assert.Contains("/ObjStm", Encoding.ASCII.GetString(objStm), StringComparison.Ordinal);
        using var sources = new PdfiumSources();
        var o = sources.Add(PdfiumDocument.Open(objStm), "objstm.pdf", null);
        var a = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Alpha", pages: 1)), "a.pdf", null);

        using var result = PdfiumDocument.Open(Assemble(sources, new[] { new PageRef(a.Id, 0), new PageRef(o.Id, 0, 180) }));

        Assert.Equal(2, result.PageCount);
        Assert.Equal("Seite aus Objektstrom", FirstLine(result, 1));
        Assert.Equal(180, result.GetPageRotation(1));
    }

    [Fact]
    public void Image_pages_keep_their_embedded_image()
    {
        var dir = Path.Combine(Path.GetTempPath(), "PdfViewerTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(64, 64, 96, 96, PixelFormats.Gray8, null, new byte[64 * 64], 64)));
            var path = Path.Combine(dir, "bild.png");
            using (var s = File.Create(path))
            {
                png.Save(s);
            }

            using var sources = new PdfiumSources();
            var img = sources.Add(PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions())), "bild.png", path);
            var a = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Alpha", pages: 1)), "a.pdf", null);

            var bytes = Assemble(sources, new[] { new PageRef(img.Id, 0), new PageRef(a.Id, 0) });
            using var result = PdfiumDocument.Open(bytes);

            Assert.Equal(2, result.PageCount);
            Assert.Contains("/Image", Encoding.ASCII.GetString(bytes), StringComparison.Ordinal);
            Assert.Equal("Alpha Seite 1", FirstLine(result, 1));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Shared_resources_of_one_source_are_copied_once()
    {
        // 40 pages that share one embedded image: importing per source in one call keeps one image copy.
        using var builder = new PdfiumPdfBuilder();
        var noise = new byte[256 * 256 * 4];
        new Random(42).NextBytes(noise); // incompressible: a duplicated image would multiply the file size
        var pixels = new Core.Rendering.PixelBuffer(256, 256, 256 * 4, noise);
        var page0 = builder.AddPage(595, 842);
        builder.AddImage(page0, pixels, new Core.RectD(50, 50, 400, 400));
        var single = builder.ToArray();
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(single), "img.pdf", null);

        var many = Assemble(sources, Enumerable.Repeat(new PageRef(s.Id, 0), 40).ToArray());

        Assert.True(single.Length > 150_000, $"test image must be large ({single.Length} bytes)");
        Assert.True(many.Length < single.Length * 1.5, $"40 pages reuse the image ({single.Length} -> {many.Length} bytes)");
    }

    [Fact]
    public void Cancellation_stops_assembling()
    {
        using var sources = new PdfiumSources();
        var a = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Alpha", pages: 2)), "a.pdf", null);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            new PdfiumAssembler(sources).Assemble(new[] { new PageRef(a.Id, 0) }, Stream.Null, null, cts.Token));
    }

    /// <summary>Records progress synchronously (Progress&lt;T&gt; would post to a context).</summary>
    private sealed class SyncProgress(List<double> values) : IProgress<double>
    {
        public void Report(double value) => values.Add(value);
    }
}
