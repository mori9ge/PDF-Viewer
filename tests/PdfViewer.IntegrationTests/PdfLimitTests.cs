using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.Core;
using PdfViewer.Core.Limits;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Opening PDFs against the limits with real PDFium (decision 110): file size, page count and page size, the one copy of
/// the file in memory, closed handles after every refusal, the overflow fixes, and the consent across a password prompt.
/// Not in parallel with other tests: the handle and allocation counts would otherwise include theirs.
/// </summary>
[Collection(TimingTestGroup.Name)]
public sealed class PdfLimitTests : IDisposable
{
    private const string Password = "groß123";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PdfViewerTests-" + Guid.NewGuid().ToString("N"));

    public PdfLimitTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(1e7, 1e7)]
    [InlineData(1e9, 1e9)]
    [InlineData(1, 1e6)]
    public void HugeMediaBox_IsRejectedAndEveryHandleClosed(double width, double height)
    {
        var path = Write("riesig.pdf", OversizedFiles.PdfWithPageSize(width, height));
        var (live, native) = (PdfiumDocument.LiveCount, PdfiumDocument.NativeDocumentCount);

        var result = PdfiumDocument.TryOpen(path, null, TestConsent.NoQuestions());

        Assert.Null(result.Document);
        Assert.Equal(PdfOpenError.TooLarge, result.Error!.Error);
        Assert.Contains("200.000 pt", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(live, PdfiumDocument.LiveCount);
        Assert.Equal(native, PdfiumDocument.NativeDocumentCount);
    }

    [Fact]
    public void LargeMediaBox_AsksAndNoClosesEverything()
    {
        var path = Write("plan.pdf", OversizedFiles.PdfWithPageSize(20_000, 30_000));
        var native = PdfiumDocument.NativeDocumentCount;
        var questions = new List<string>();

        var declined = PdfiumDocument.TryOpen(path, null, TestConsent.Recording(questions, false));

        Assert.Equal(PdfOpenError.Declined, declined.Error!.Error);
        Assert.StartsWith("Die Seite ist 20.000 × 30.000 pt (7,06 × 10,58 m) groß", Assert.Single(questions), StringComparison.Ordinal);
        Assert.Equal(native, PdfiumDocument.NativeDocumentCount);

        using var opened = PdfiumDocument.Open(path, null, TestConsent.Recording(questions, true));
        Assert.Equal(new SizeD(20_000, 30_000), opened.GetPageSize(0));
        Assert.Equal(2, questions.Count);
    }

    [Fact]
    public void ManyPages_AskBeforeThePagesAreRead()
    {
        var path = Path.Combine(_dir, "seiten.pdf");
        OversizedFiles.WritePdfWithPages(path, (int)ResourceLimits.AskPageCount + 1);
        var native = PdfiumDocument.NativeDocumentCount;
        var questions = new List<string>();

        var result = PdfiumDocument.TryOpen(path, null, TestConsent.Recording(questions, false));

        Assert.Equal(PdfOpenError.Declined, result.Error!.Error);
        Assert.Contains("100.001 Seiten", Assert.Single(questions), StringComparison.Ordinal);
        Assert.Equal(native, PdfiumDocument.NativeDocumentCount);
    }

    [Fact]
    public void TenThousandPages_OpenWithoutQuestion()
    {
        var path = Path.Combine(_dir, "seiten.pdf");
        OversizedFiles.WritePdfWithPages(path, 10_000);
        using var doc = PdfiumDocument.Open(path, null, TestConsent.NoQuestions());
        Assert.Equal(10_000, doc.PageCount);
        Assert.Equal(new SizeD(595, 842), doc.GetPageSize(9_999));
    }

    [Fact]
    public void FileFrom512MB_AsksBeforeReading()
    {
        // Not a PDF and sparse on disk: "no" must stop before a single byte is read.
        var path = Path.Combine(_dir, "gross.pdf");
        using (var file = File.Create(path))
        {
            file.SetLength(ResourceLimits.AskFileBytes);
        }

        var questions = new List<string>();
        var allocated = GC.GetTotalAllocatedBytes(precise: true);

        var result = PdfiumDocument.TryOpen(path, null, TestConsent.Recording(questions, false));

        Assert.Equal(PdfOpenError.Declined, result.Error!.Error);
        Assert.Contains("512 MB", Assert.Single(questions), StringComparison.Ordinal);
        Assert.True(GC.GetTotalAllocatedBytes(precise: true) - allocated < 1024 * 1024);
    }

    [Fact]
    public void TheFileIsReadOnceIntoNativeMemoryWithoutAManagedCopy()
    {
        var path = Path.Combine(_dir, "gross.pdf");
        OversizedFiles.WriteLargePdf(path, 64L * 1024 * 1024);
        var allocated = GC.GetTotalAllocatedBytes(precise: true);

        using (var doc = PdfiumDocument.Open(path, null, TestConsent.NoQuestions()))
        {
            // Before decision 110 File.ReadAllBytes allocated the whole file (64 MB) on the managed heap.
            Assert.True(GC.GetTotalAllocatedBytes(precise: true) - allocated < 4 * 1024 * 1024);
            Assert.Equal(1, doc.PageCount);
        }

        // The file was never locked: it can be replaced while the document is open (atomic save).
        using (var doc = PdfiumDocument.Open(path, null, TestConsent.NoQuestions()))
        {
            File.WriteAllBytes(path + ".neu", OversizedFiles.PdfWithPageSize(595, 842));
            File.Replace(path + ".neu", path, null);
            Assert.Equal(new SizeD(595, 842), doc.GetPageSize(0));
        }
    }

    [Fact]
    public void WithoutConsentNothingIsChecked()
    {
        // The reopening after a save passes no consent: a page beyond the limits still opens.
        var path = Write("riesig.pdf", OversizedFiles.PdfWithPageSize(1e9, 1e9));
        using var doc = PdfiumDocument.Open(path);
        Assert.Equal(1e9, doc.GetPageSize(0).Width, 0);
    }

    [Fact]
    public void HugePage_FailsTheTileInsteadOfOverflowing_AndTextHasPageCoordinates()
    {
        var path = Write("riesig.pdf", OversizedFiles.PdfWithPageSize(1e9, 1e9));
        using var doc = PdfiumDocument.Open(path);

        // 400 %: the page is 5,3·10⁹ device pixels wide. Before, (int)Math.Round made int.MinValue of it and the tile
        // stayed white; now the tile fails (the view shows it as failed, PDFium never gets a wrong size).
        var scale = 4 * 96 / 72.0;
        Assert.Throws<ArgumentOutOfRangeException>(() => doc.RenderTile(0, new RectD(0, 0, 256 / scale, 256 / scale), 256, 256, CancellationToken.None));

        // The text matrix is probed at a smaller scale: the text sits at its place 20 pt above the bottom edge.
        var text = doc.GetPageText(0, CancellationToken.None);
        Assert.Equal("Oversized page", text.Text.Trim());
        var line = Assert.Single(text.Lines);
        Assert.InRange(line.Bounds.Bottom, 1e9 - 40, 1e9);
        Assert.InRange(line.Bounds.Left, 10, 40);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1073741824.0, 1 << 30)]
    [InlineData(-1073741824.0, -(1 << 30))]
    [InlineData(12.5, 12)] // banker's rounding as Math.Round
    public void DevicePixels_WithinTheRange(double value, int expected) => Assert.Equal(expected, PdfiumDocument.ToDevicePixels(value));

    [Theory]
    [InlineData(1073741825.0)]
    [InlineData(-5.3e9)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void DevicePixels_BeyondTheRangeThrow(double value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfiumDocument.ToDevicePixels(value));

    [Fact]
    public void PasswordRetry_DoesNotAskAgain()
    {
        var plain = OversizedFiles.PdfWithPageSize(20_000, 842);
        var path = Write("geschützt.pdf", PasswordOpenTests.Encrypt(plain, PasswordOpenTests.Method.Aes256, Password, "besitzer"));
        var questions = new List<string>();
        var consent = TestConsent.Recording(questions, true);

        // The page size is known only after the password: the first attempt asks nothing.
        var first = PdfiumDocument.TryOpen(path, null, consent);
        Assert.Equal(PdfOpenError.PasswordRequired, first.Error!.Error);
        Assert.Empty(questions);

        using (var opened = PdfiumDocument.Open(path, Password, consent))
        {
            Assert.Single(questions);
        }

        using (var again = PdfiumDocument.Open(path, Password, consent))
        {
            Assert.Single(questions); // the same opening operation remembers the answer
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void SourceLoader_ReportsRejectedPdfsAndKeepsTheOthers()
    {
        var huge = Write("riesig.pdf", OversizedFiles.PdfWithPageSize(1e9, 1e9));
        var plan = Write("plan.pdf", OversizedFiles.PdfWithPageSize(20_000, 842));
        var normal = Write("normal.pdf", PdfiumSourcesTests.CreateTextPdf("Normal", pages: 2));
        var native = PdfiumDocument.NativeDocumentCount;

        var (loaded, errors, declined) = SourceLoader.Load(new[] { huge, plan, normal }, _ => ResourceConsent.AnswerNo());

        Assert.Equal("normal.pdf", Assert.Single(loaded).Name);
        Assert.StartsWith("riesig.pdf: Die Seite ist 1.000.000.000", Assert.Single(errors), StringComparison.Ordinal);
        Assert.Equal("plan.pdf", Assert.Single(declined));
        loaded[0].Document.Dispose();
        Assert.Equal(native, PdfiumDocument.NativeDocumentCount);
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
