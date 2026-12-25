using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Documents;
using PdfViewer.Core;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>Images become one-page PDFs (WIC decoding, EXIF orientation, DPI page size, A4 limit, JPEG pass-through).</summary>
public sealed class ImageImportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerTests-" + Guid.NewGuid().ToString("N"));

    public ImageImportTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>Left half red, right half blue, top 10 rows transparent.</summary>
    private static BitmapSource TwoColorImage(int width, int height, double dpi = 96)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * stride) + (x * 4);
                var red = x < width / 2;
                pixels[i] = red ? (byte)0 : (byte)255; // B
                pixels[i + 1] = 0; // G
                pixels[i + 2] = red ? (byte)255 : (byte)0; // R
                pixels[i + 3] = y < 10 ? (byte)0 : (byte)255; // A
            }
        }

        return BitmapSource.Create(width, height, dpi, dpi, PixelFormats.Bgra32, null, pixels, stride);
    }

    private string Save(string name, BitmapEncoder encoder)
    {
        var path = Path.Combine(_dir, name);
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    private static (byte B, byte G, byte R) PixelAt(PdfiumDocument doc, double fx, double fy)
    {
        var size = doc.GetPageSize(0);
        var w = (int)Math.Ceiling(size.Width);
        var h = (int)Math.Ceiling(size.Height);
        using var buffer = doc.RenderTile(0, new RectD(0, 0, size.Width, size.Height), w, h, CancellationToken.None);
        var i = ((int)(fy * (h - 1)) * buffer.Stride) + ((int)(fx * (w - 1)) * 4);
        return (buffer.Pixels[i], buffer.Pixels[i + 1], buffer.Pixels[i + 2]);
    }

    [Fact]
    public void Png_becomes_one_page_with_the_image_size_at_its_dpi_and_transparency_on_white()
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(TwoColorImage(400, 300, dpi: 96)));
        var path = Save("bild.png", png);

        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));

        Assert.Equal(1, doc.PageCount);
        Assert.Equal(300, doc.GetPageSize(0).Width, 0.5); // 400 px at 96 DPI = 300 pt
        Assert.Equal(225, doc.GetPageSize(0).Height, 0.5);
        Assert.True(PixelAt(doc, 0.25, 0.5).R > 200 && PixelAt(doc, 0.25, 0.5).B < 60, "left half red");
        Assert.True(PixelAt(doc, 0.75, 0.5).B > 200 && PixelAt(doc, 0.75, 0.5).R < 60, "right half blue");
        var top = PixelAt(doc, 0.25, 0.005);
        Assert.True(top.R > 240 && top.G > 240 && top.B > 240, "transparent rows composited onto white");
    }

    [Fact]
    public void Jpeg_with_exif_orientation_6_is_rotated_clockwise()
    {
        var metadata = new BitmapMetadata("jpg");
        metadata.SetQuery("System.Photo.Orientation", (ushort)6);
        var jpeg = new JpegBitmapEncoder { QualityLevel = 95 };
        jpeg.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(TwoColorImage(400, 200), PixelFormats.Bgr24, null, 0), null, metadata, null));
        var path = Save("foto.jpg", jpeg);

        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));

        // Displayed upright: 200 x 400 px, the former left (red) half is now on top.
        Assert.Equal(150, doc.GetPageSize(0).Width, 0.5);
        Assert.Equal(300, doc.GetPageSize(0).Height, 0.5);
        Assert.True(PixelAt(doc, 0.5, 0.25).R > 180, "top half red");
        Assert.True(PixelAt(doc, 0.5, 0.75).B > 180, "bottom half blue");
    }

    [Fact]
    public void Upright_jpeg_is_embedded_without_re_encoding()
    {
        var jpeg = new JpegBitmapEncoder { QualityLevel = 90 };
        jpeg.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(TwoColorImage(800, 600), PixelFormats.Bgr24, null, 0)));
        var path = Save("scan.jpeg", jpeg);
        var jpegBytes = File.ReadAllBytes(path);

        var pdf = ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions());

        Assert.Contains("/DCTDecode", Encoding.ASCII.GetString(pdf), StringComparison.Ordinal);
        Assert.True(pdf.Length < jpegBytes.Length + 4096, "the JPEG data is embedded as is");
    }

    [Fact]
    public void Large_photo_is_scaled_down_to_fit_a4()
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(TwoColorImage(3000, 2000, dpi: 72)));
        var path = Save("gross.png", png);

        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));
        var size = doc.GetPageSize(0);

        Assert.Equal(841.89, size.Width, 0.5); // landscape A4
        Assert.Equal(841.89 * 2000 / 3000, size.Height, 0.5);
    }

    [Fact]
    public void Multi_page_tiff_gives_one_page_per_frame()
    {
        var tiff = new TiffBitmapEncoder();
        tiff.Frames.Add(BitmapFrame.Create(TwoColorImage(200, 300)));
        tiff.Frames.Add(BitmapFrame.Create(TwoColorImage(300, 200)));
        var path = Save("mehrseitig.tif", tiff);

        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));

        Assert.Equal(2, doc.PageCount);
        Assert.True(doc.GetPageSize(1).Width > doc.GetPageSize(1).Height);
    }

    [Fact]
    public void Damaged_image_reports_invalid_data()
    {
        var path = Path.Combine(_dir, "kaputt.png");
        File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });

        Assert.Throws<InvalidDataException>(() => ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void Loader_reports_bad_files_and_loads_the_others()
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(TwoColorImage(100, 100)));
        var good = Save("gut.png", png);
        var pdf = Path.Combine(_dir, "gut.pdf");
        File.WriteAllBytes(pdf, PdfiumSourcesTests.CreateTextPdf("Gut", pages: 3));
        var broken = Path.Combine(_dir, "defekt.pdf");
        File.WriteAllText(broken, "%PDF-1.4 kaputt");
        var missing = Path.Combine(_dir, "fehlt.pdf");

        var (loaded, errors, declined) = SourceLoader.Load(new[] { good, broken, pdf, missing }, _ => TestConsent.NoQuestions());

        Assert.Equal(new[] { "gut.png", "gut.pdf" }, loaded.Select(l => l.Name));
        Assert.Equal(3, loaded[1].Document.PageCount);
        Assert.Equal(2, errors.Count);
        Assert.Empty(declined);
        Assert.Contains(errors, e => e.StartsWith("defekt.pdf", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("fehlt.pdf", StringComparison.Ordinal));
        foreach (var l in loaded)
        {
            l.Document.Dispose();
        }
    }
}
