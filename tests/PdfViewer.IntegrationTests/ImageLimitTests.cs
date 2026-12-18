using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Limits;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Image import, clipboard and dropped image data against the limits (decisions 108, 109): sizes are checked before
/// anything is decoded, with real WIC decoders and the synthetic files of <see cref="OversizedFiles"/>.
/// Not in parallel with other tests: the memory and time checks would otherwise measure them too.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class ImageLimitTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerTests-" + Guid.NewGuid().ToString("N"));

    public ImageLimitTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(20_000, 20_000, 8)]
    [InlineData(30_000, 30_000, 8)]
    [InlineData(60_000, 60_000, 1)]
    public void HugePng_IsRejectedBeforeDecoding(int width, int height, int bits)
    {
        var path = Path.Combine(_dir, "huge.png");
        File.WriteAllBytes(path, OversizedFiles.Png(width, height, bits));
        var questions = new List<string>();

        var before = PeakPrivateBytes();
        var error = Assert.Throws<PdfOpenException>(() => ImageImporter.ConvertToPdf(path, TestConsent.Recording(questions, true)));

        Assert.Equal(PdfOpenError.TooLarge, error.Error);
        Assert.Contains("100 Megapixel", error.Message, StringComparison.Ordinal);
        Assert.Empty(questions);

        // Decoding would need at least width × height bytes (measured before: 450–883 MB for the 1-bit/8-bit files).
        Assert.True(PeakPrivateBytes() - before < 200L * 1024 * 1024, $"peak grew by {(PeakPrivateBytes() - before) / 1048576} MB");
    }

    [Fact]
    public void PngAtTheLimit_IsImportedWithoutQuestion()
    {
        var path = Path.Combine(_dir, "grenze.png");
        File.WriteAllBytes(path, OversizedFiles.Png(10_000, 10_000, 1));
        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));
        Assert.Equal(1, doc.PageCount);
    }

    [Fact]
    public void TiffAbove500Pages_IsRejectedOnItsFrameCount()
    {
        var path = Path.Combine(_dir, "viele.tif");
        OversizedFiles.WriteTiff(path, 501, 16, 16);
        var error = Assert.Throws<PdfOpenException>(() => ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));
        Assert.Equal(PdfOpenError.TooLarge, error.Error);
        Assert.Contains("501 Seiten", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TiffWith500Pages_IsImported()
    {
        var path = Path.Combine(_dir, "500.tif");
        OversizedFiles.WriteTiff(path, 500, 16, 16);
        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, TestConsent.NoQuestions()));
        Assert.Equal(500, doc.PageCount);
    }

    [Fact]
    public void TiffWithManyLargePages_AsksAndNoStopsBeforeDecoding()
    {
        // 30 pages of 3000 × 3000 = 270 megapixels: above the question threshold (250).
        var path = Path.Combine(_dir, "scans.tif");
        OversizedFiles.WriteTiff(path, 30, 3000, 3000);
        var questions = new List<string>();

        var sw = Stopwatch.StartNew();
        var error = Assert.Throws<PdfOpenException>(() => ImageImporter.ConvertToPdf(path, TestConsent.Recording(questions, false)));

        Assert.Equal(PdfOpenError.Declined, error.Error);
        var question = Assert.Single(questions);
        Assert.Contains("30 Seiten", question, StringComparison.Ordinal);
        Assert.Contains("270 Megapixel", question, StringComparison.Ordinal);
        Assert.True(sw.ElapsedMilliseconds < 5000, $"{sw.ElapsedMilliseconds} ms: frames were decoded before the question");
    }

    [Fact]
    public void SourceLoader_ReportsRejectedAndDeclinedImagesAndKeepsTheOthers()
    {
        var huge = Path.Combine(_dir, "riesig.png");
        File.WriteAllBytes(huge, OversizedFiles.Png(20_000, 20_000));
        var scans = Path.Combine(_dir, "scans.tif");
        OversizedFiles.WriteTiff(scans, 30, 3000, 3000);
        var small = Path.Combine(_dir, "klein.png");
        File.WriteAllBytes(small, OversizedFiles.Png(200, 100));
        var asked = new List<string>();

        var (loaded, errors, declined) = SourceLoader.Load(new[] { huge, scans, small }, name =>
        {
            asked.Add(name);
            return ResourceConsent.AnswerNo();
        });

        Assert.Equal("klein.png", Assert.Single(loaded).Name);
        Assert.StartsWith("riesig.png: Das Bild ist 20.000 × 20.000 Pixel groß.", Assert.Single(errors), StringComparison.Ordinal);
        Assert.Equal("scans.tif", Assert.Single(declined));
        Assert.Equal(new[] { "riesig.png", "scans.tif", "klein.png" }, asked);
        loaded[0].Document.Dispose();
    }

    // ---------------------------------------------------------------- clipboard and dropped image data

    [Fact]
    public void RawPng_ReadsTheSizeFromTheHeaderAndRejectsWithoutWriting()
    {
        var raw = RawImageData.FromBytes(OversizedFiles.Png(30_000, 30_000), isPng: true, "Zwischenablage");
        Assert.Equal(new PixelSize(30_000, 30_000), raw.ReadSize());

        var (path, error) = raw.Save();

        Assert.Null(path);
        Assert.Contains("30.000 × 30.000 Pixel", error, StringComparison.Ordinal);
    }

    [Fact]
    public void RawPng_IsWrittenAsItIsAndImported()
    {
        var png = OversizedFiles.Png(300, 200);
        var (path, error) = RawImageData.FromBytes(png, isPng: true, "Zwischenablage").Save();

        Assert.Null(error);
        Assert.EndsWith(".png", path, StringComparison.Ordinal);
        Assert.Equal(png, File.ReadAllBytes(path!));
        using var doc = PdfiumDocument.Open(ImageImporter.ConvertToPdf(path!, TestConsent.NoQuestions()));
        Assert.Equal(1, doc.PageCount);
        File.Delete(path!);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(8)]
    public void RawDib_BecomesABmpFileWithTheSamePixels(int bits)
    {
        var (dib, source) = Dib(120, 80, bits);
        var raw = RawImageData.FromBytes(dib, isPng: false, "Zwischenablage");
        Assert.Equal(new PixelSize(120, 80), raw.ReadSize());

        var (path, error) = raw.Save();

        Assert.Null(error);
        Assert.EndsWith(".bmp", path, StringComparison.Ordinal);
        var decoded = BitmapFrame.Create(new Uri(path!), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal(120, decoded.PixelWidth);
        Assert.Equal(80, decoded.PixelHeight);
        Assert.Equal(Pixels(source), Pixels(decoded));
        File.Delete(path!);
    }

    [Fact]
    public void RawDib_WithHugeHeaderButNoPixels_IsRejectedOnItsHeader()
    {
        // A forged BITMAPINFOHEADER: 60.000 × 60.000 at 32 bit (14,4 GB of pixels), top-down, without pixel data.
        var dib = new byte[40];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), 60_000);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), -60_000);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 32);
        var raw = RawImageData.FromBytes(dib, isPng: false, "Zwischenablage");

        Assert.Equal(new PixelSize(60_000, 60_000), raw.ReadSize());
        var (path, error) = raw.Save();
        Assert.Null(path);
        Assert.Contains("100 Megapixel", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3 })]
    [InlineData(new byte[] { 99, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 })] // unknown header size
    public void RawData_Damaged_IsReportedNotThrown(byte[] bytes)
    {
        foreach (var png in new[] { true, false })
        {
            var raw = RawImageData.FromBytes(bytes, png, "Zwischenablage");
            Assert.Null(raw.ReadSize());
            var (path, error) = raw.Save();
            Assert.Null(path);
            Assert.Contains("beschädigt", error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DroppedPngData_IsCopiedNotDecoded()
    {
        var png = OversizedFiles.Png(20_000, 20_000); // decoding would need 400 MB
        var data = new DataObject();
        data.SetData("PNG", new MemoryStream(png));

        var items = DroppedData.Materialize(data);

        Assert.Empty(items.Files);
        Assert.NotNull(items.Image);
        Assert.True(items.Image!.IsPng);
        Assert.Equal(png.LongLength, items.Image.Length);
        Assert.Equal(new[] { "Bild.png" }, items.Names);
        var (files, error) = items.Resolve();
        Assert.Empty(files);
        Assert.Contains("100 Megapixel", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DroppedDibData_IsPreferredToTheDecodedBitmap()
    {
        var (dib, _) = Dib(40, 30, 24);
        var data = new DataObject();
        data.SetData(DataFormats.Dib, new MemoryStream(dib));

        var raw = RawImageData.Read(data, "Gezogenes Bild");

        Assert.NotNull(raw);
        Assert.False(raw!.IsPng);
        Assert.Equal(dib.LongLength, raw.Length);
    }

    [Fact]
    public void DroppedFiles_AreReturnedAsTheyAre()
    {
        var file = Path.Combine(_dir, "a.png");
        File.WriteAllBytes(file, OversizedFiles.Png(10, 10));
        var items = DroppedData.Materialize(new DataObject(DataFormats.FileDrop, new[] { file }));
        Assert.Null(items.Image);
        Assert.Equal(new[] { file }, items.Resolve().Files);
    }

    /// <summary>A DIB as the clipboard holds it: a BMP file without its 14-byte file header.</summary>
    private static (byte[] Dib, BitmapSource Source) Dib(int width, int height, int bits)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(i % 251);
            pixels[i + 1] = (byte)(i / stride % 256);
            pixels[i + 2] = (byte)(255 - (i % 199));
            pixels[i + 3] = 255;
        }

        BitmapSource source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        source = bits switch
        {
            24 => new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0),
            8 => BitmapSource.Create(width, height, 96, 96, PixelFormats.Indexed8,
                new BitmapPalette(Enumerable.Range(0, 256).Select(i => Color.FromRgb((byte)i, (byte)(255 - i), (byte)(i / 2))).ToList()),
                pixels.Where((_, i) => i % 4 == 0).ToArray(), width),
            _ => new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0),
        };
        source.Freeze();
        var encoder = new BmpBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var bmp = new MemoryStream();
        encoder.Save(bmp);
        return (bmp.ToArray()[14..], source);
    }

    private static byte[] Pixels(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 0; // Bgr32: the fourth byte is undefined
        }

        return pixels;
    }

    private static long PeakPrivateBytes()
    {
        using var process = Process.GetCurrentProcess();
        return process.PeakPagedMemorySize64;
    }
}
