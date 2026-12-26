using System.IO;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Printing;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// H4/H5: complete print jobs through the real Windows spooler with "Microsoft Print to PDF" (part of Windows, prints
/// into a file, no paper): the pages of the print worker against the preview and against the way before
/// (<see cref="DirectPrintDocument"/>), cancellation, errors, resources. Never a real printer.
/// Without that printer (it can be removed in Windows) the spooler tests are skipped (decision 138).
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed partial class PrintJobTests(ITestOutputHelper output) : IDisposable
{
    internal const string PdfPrinter = "Microsoft Print to PDF";
    private const double Dpi = 150;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "PdfViewerPrintJob-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SandboxedPrint.StartedForTests = null;
        SandboxedPrint.ForgeForTests = null;
        WorkerConnection.TimeLimitForTests = null;
        for (var i = 0; Directory.Exists(_root); i++)
        {
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException) when (i < 100)
            {
                Thread.Sleep(100); // the spooler still holds the file of a job that was taken back
            }
        }
    }

    internal static PrinterCapabilities? PdfPrinterCapabilities()
    {
        var (names, _) = PrinterCatalog.LoadPrinters();
        return names.Contains(PdfPrinter, StringComparer.OrdinalIgnoreCase) ? PrinterCatalog.LoadCapabilities(PdfPrinter) : null;
    }

    internal static PrintJobSettings Settings(PrinterCapabilities caps, string outputFile, PrintSelection? selection = null, bool annotations = true, bool asImage = false, string? printer = null) => new(
        printer ?? PdfPrinter,
        caps.Papers.FirstOrDefault(p => p.Name.StartsWith("A4", StringComparison.OrdinalIgnoreCase)) ?? caps.DefaultPaper,
        PrintOrientation.Auto,
        PrintDuplex.None,
        Color: true,
        Copies: 1,
        Collate: true,
        selection ?? new PrintSelection(),
        new PrintLayoutOptions(PrintScaleMode.ActualSize),
        annotations,
        asImage,
        PrintQuality.Standard,
        OutputFile: outputFile);

    private static async Task<string> WaitForFileAsync(string path)
    {
        for (var i = 0; i < 200 && !(File.Exists(path) && new FileInfo(path).Length > 0); i++)
        {
            await Task.Delay(50);
        }

        await Task.Delay(300); // the driver finishes writing
        Assert.True(File.Exists(path), "the PDF printer wrote no file");
        return path;
    }

    private static byte[] RenderPage(string pdf, int page, int width, int height)
    {
        using var doc = PdfiumDocument.Open(pdf);
        var size = doc.GetPageSize(page);
        using var buffer = doc.RenderTile(page, new RectD(0, 0, size.Width, size.Height), width, height, CancellationToken.None);
        return buffer.Pixels[..(width * height * 4)];
    }

    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Printed_pdf_through_the_spooler_matches_the_preview()
    {
        var caps = PdfPrinterCapabilities()!;

        PdfiumGlyphOutlines.Get();
        var (session, _) = await PrintPathTests.CreateAnnotatedSessionAsync();
        using (session)
        {
            var outFile = Path.Combine(_root, "out.pdf");
            Directory.CreateDirectory(_root);
            var settings = Settings(caps, outFile, new PrintSelection(PrintRangeKind.Custom, "1-2"));
            using var job = PrintJob.Create(session, settings, caps, 0, Array.Empty<int>());
            job.Assemble(null, CancellationToken.None);
            await PrintJobRunner.RunAsync(job, null, CancellationToken.None);
            await WaitForFileAsync(outFile);

            using (var printed = PdfiumDocument.Open(outFile))
            {
                Assert.Equal(2, printed.PageCount);
            }

            for (var i = 0; i < 2; i++)
            {
                var width = (int)Math.Round(595 * Dpi / 72);
                var height = (int)Math.Round(842 * Dpi / 72);
                var paper = RenderPage(outFile, i, width, height);
                var preview = PrintPathTests.RenderPreview(session, session.Model[i], width, height, annotations: true);
                var (max, mean) = PrintTestHelpers.CompareBlocks(preview, paper, width, height, 8);
                output.WriteLine($"page {i + 1} preview vs. printed: block difference max {max:F1}, mean {mean:F2}");
                Assert.True(mean < 1.0, $"page {i + 1}: mean {mean:F2}");
                Assert.True(max < 70, $"page {i + 1}: max {max:F1} (missing elements give far more than 100)");
            }
        }
    }

    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Cancel_after_the_first_page_aborts_the_job_and_ends_the_worker()
    {
        var caps = PdfPrinterCapabilities()!;

        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Abbruch", pages: 6)), "abbruch.pdf", null);
        using var session = new DocumentSession(sources, s);
        Directory.CreateDirectory(_root);
        var outFile = Path.Combine(_root, "canceled.pdf");
        using var cts = new CancellationTokenSource();
        var workers = SandboxedDocument.WorkerCount;
        var job = PrintJob.Create(session, Settings(caps, outFile), caps, 0, Array.Empty<int>());
        try
        {
            job.Assemble(null, CancellationToken.None);
            var progress = new SyncProgress(p =>
            {
                if (p.Text.StartsWith("Seite 2 ", StringComparison.Ordinal))
                {
                    cts.Cancel();
                }
            });
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrintJobRunner.RunAsync(job, progress, cts.Token));
        }
        finally
        {
            job.Dispose();
        }

        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
        await Task.Delay(1000);
        var complete = File.Exists(outFile) && new FileInfo(outFile).Length > 0 && TryPageCount(outFile) == 6;
        Assert.False(complete, "the aborted job must not produce the complete document");
    }

    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Four_pages_per_sheet_through_the_spooler()
    {
        var caps = PdfPrinterCapabilities()!;

        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("NUp", pages: 8)), "nup.pdf", null);
        using var session = new DocumentSession(sources, s);
        Directory.CreateDirectory(_root);
        var outFile = Path.Combine(_root, "nup.pdf");
        var settings = Settings(caps, outFile) with { Layout = new PrintLayoutOptions(), PagesPerSheet = 4, NUp = new NUpOptions(Frames: true) };
        using (var job = PrintJob.Create(session, settings, caps, 0, Array.Empty<int>()))
        {
            job.Assemble(null, CancellationToken.None);
            await PrintJobRunner.RunAsync(job, null, CancellationToken.None);
            Assert.Equal("8 Seiten auf 2 Blatt", job.Plan!.Summary);
        }

        await WaitForFileAsync(outFile);
        using var printed = PdfiumDocument.Open(outFile);
        Assert.Equal(2, printed.PageCount);

        // The four quarters of the first sheet each hold a page: dark text pixels in every quadrant.
        var width = (int)Math.Round(printed.GetPageSize(0).Width * Dpi / 72);
        var height = (int)Math.Round(printed.GetPageSize(0).Height * Dpi / 72);
        var pixels = RenderPage(outFile, 0, width, height);
        for (var q = 0; q < 4; q++)
        {
            var (qx, qy) = (q % 2, q / 2);
            var dark = FormDisplayTests.Dark(new Core.Rendering.PixelBuffer(width, height, width * 4, pixels), (x, y) => x / (width / 2) == qx && y / (height / 2) == qy);
            Assert.True(dark > 200, $"quadrant {q} holds a page ({dark} dark pixels)");
        }
    }

    private static int TryPageCount(string path)
    {
        try
        {
            using var doc = PdfiumDocument.Open(path);
            return doc.PageCount;
        }
        catch (PdfOpenException)
        {
            return -1;
        }
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Unknown_printer_fails_with_a_clear_message_and_ends_the_worker()
    {
        using var sources = new PdfiumSources();
        var s = sources.Add(PdfiumDocument.Open(PdfiumSourcesTests.CreateTextPdf("Fehler", pages: 2)), "fehler.pdf", null);
        using var session = new DocumentSession(sources, s);
        var caps = new PrinterCapabilities("Gibt es nicht", true, Array.Empty<PrinterPaper>(), null, false, false, false, 1, false, true);
        var settings = Settings(caps, Path.Combine(_root, "x.pdf"), printer: "Drucker, den es nicht gibt " + Guid.NewGuid().ToString("N")[..6]);
        var workers = SandboxedDocument.WorkerCount;
        var job = PrintJob.Create(session, settings, caps, 0, Array.Empty<int>());
        Exception? error;
        try
        {
            job.Assemble(null, CancellationToken.None);
            error = await Record.ExceptionAsync(() => PrintJobRunner.RunAsync(job, null, CancellationToken.None));
        }
        finally
        {
            job.Dispose();
        }

        Assert.NotNull(error);
        var message = PrintErrors.Describe(error!, settings.PrinterName);
        output.WriteLine($"{error!.GetType().Name}: {message}");
        Assert.Contains(settings.PrinterName, message, StringComparison.Ordinal);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    /// <summary>Progress that reports synchronously on the print thread (the test reacts at once).</summary>
    private sealed class SyncProgress(Action<PrintProgress> action) : IProgress<PrintProgress>
    {
        public void Report(PrintProgress value) => action(value);
    }
}
