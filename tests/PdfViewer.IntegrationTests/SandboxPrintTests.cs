using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using Xunit.Abstractions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// The print worker itself (decisions 174, 175), without a printer: it puts the pages together, keeps them and draws them; the pixels are
/// those PDFium renders in this process, the way before.
/// </summary>
[Collection(SandboxTestGroup.Name)]
public sealed partial class SandboxPrintTests(ITestOutputHelper report) : IDisposable
{
    private const int Width = 1240;
    private const int Height = 1754;

    public void Dispose()
    {
        SandboxedPrint.StartedForTests = null;
        WorkerConnection.TimeLimitForTests = null;
        WorkerLauncher.AdjustForTests = null;
    }

    private static PrintTarget FullPage(int width = Width, int height = Height, int turns = 0) => new(width, height, 0, 0, width, height, 0, 0, width, height, turns);

    private static SandboxedPrint Prepare(DocumentSession session, bool annotations = true, IReadOnlyList<PageRef>? pages = null, CancellationToken cancellation = default) =>
        new PdfiumAssembler(session.Sources).PreparePrint(pages ?? session.Model.Pages, PrintAssembly.OptionsFor(session, annotations), null, cancellation);

    private static DocumentSession SessionOf(byte[] pdf)
    {
        var sources = new PdfiumSources();
        return new DocumentSession(sources, sources.Add(PdfiumDocument.Open(pdf), "druck.pdf", null));
    }

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(done());
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Bands_of_the_worker_are_the_pixels_PDFium_renders_here()
    {
        var (session, _) = await PrintPathTests.CreateAnnotatedSessionAsync();
        using (session)
        {
            foreach (var annotations in new[] { true, false })
            {
                using var direct = PrintTestHelpers.OpenDirectly(session, session.Model.Pages, annotations);
                using var print = Prepare(session, annotations);
                for (var page = 0; page < session.PageCount; page++)
                {
                    foreach (var (turns, grayscale) in new[] { (0, false), (1, true), (3, false) })
                    {
                        var (w, h) = turns == 0 ? (Width, Height) : (Height, Width);
                        var options = (annotations ? DirectPrintOptions.Annotations : DirectPrintOptions.None) | (grayscale ? DirectPrintOptions.Grayscale : DirectPrintOptions.None);
                        using var loaded = direct.LoadPage(page);
                        using var expected = loaded.RenderBand(w, h, turns, 300, 411, options);
                        var actual = PrintTestHelpers.Band(print, page, w, h, turns, 300, 411, annotations, grayscale);
                        Assert.True(expected.Pixels.AsSpan(0, actual.Length).SequenceEqual(actual), $"page {page + 1}, {turns} turns");
                    }
                }
            }
        }
    }

    /// <summary>
    /// "Als Bild": the bands put together are the page rendered as a whole, also at the seams. A step in a circle that a viewer shows at such a
    /// seam comes from the viewer, which rounds every picture to whole pixels of the screen (decision 177).
    /// </summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public void Bands_fit_together_without_a_step()
    {
        const string Content = "q /GS1 gs 1 0 0 rg 340 500 m 340 555 260 555 260 500 c 260 445 340 445 340 500 c f Q "
            + "q 0 0 1 RG 5 w 240 500 m 240 555 160 555 160 500 c 160 445 240 445 240 500 c S Q "
            + "q 0 .5 0 rg 100 300 m 500 700 l 520 700 l 120 300 l f Q BT /F1 200 Tf 50 250 Td (Sog) Tj ET";
        const int Allowed = 8; // of 255; a step of one pixel would be more than 100
        using var session = SessionOf(PrintTestHelpers.DifficultPages(Content));
        using var print = Prepare(session);
        var (w, h) = (2 * Width, 2 * Height);
        var whole = PrintTestHelpers.Band(print, 0, w, h, 0, 0, h, true, false);
        foreach (var rows in new[] { 845, 97 }) // 8 MB as in a job, and many seams
        {
            for (var top = 0; top < h; top += rows)
            {
                var band = PrintTestHelpers.Band(print, 0, w, h, 0, top, Math.Min(rows, h - top), true, false);
                var worst = 0;
                for (var i = 0; i < band.Length; i++)
                {
                    worst = Math.Max(worst, Math.Abs(band[i] - whole[(top * w * 4) + i]));
                }

                Assert.True(worst <= Allowed, $"{rows} rows, band at {top}: {worst}");
            }
        }
    }

    /// <summary>The recording of every page drawn into a bitmap shows the page: text, fields and clipped parts at their place.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Recordings_of_the_worker_show_the_page()
    {
        var (session, _) = await PrintPathTests.CreateAnnotatedSessionAsync();
        using (session)
        using (var difficult = SessionOf(PrintTestHelpers.DifficultPages()))
        {
            foreach (var document in new[] { session, difficult })
            {
                using var print = Prepare(document);
                for (var page = 0; page < document.PageCount; page++)
                {
                    var expected = PrintTestHelpers.Band(print, page, Width, Height, 0, 0, Height, true, false);
                    var recording = print.RecordPage(page, FullPage(), annotations: true)!;
                    var drawn = PrintTestHelpers.Draw(recording, Width, Height);
                    var (max, mean) = PrintTestHelpers.CompareBlocks(expected, drawn, Width, Height, 8);
                    report.WriteLine($"page {page + 1}: {recording.Length} bytes, block difference max {max:F1}, mean {mean:F2}");
                    Assert.True(mean < 1.2, $"page {page + 1}: mean {mean:F2}");
                    Assert.True(max < 100, $"page {page + 1}: max {max:F1}");
                }
            }
        }
    }

    /// <summary>The printer decides about the units, not the screen of the worker: the same page at 600 dpi has four times the coordinates.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public void A_recording_has_the_resolution_of_the_printer()
    {
        using var session = SessionOf(PdfiumSourcesTests.CreateTextPdf("Schärfe", pages: 1));
        using var print = Prepare(session);
        var bounds = new[] { (Width, Height), (4 * Width, 4 * Height), (8 * Width, 8 * Height) }.Select(size =>
        {
            var target = new PrintTestHelpers.CountingTarget();
            print.RecordPage(0, FullPage(size.Item1, size.Item2), annotations: true)!.Play(target, CancellationToken.None);
            Assert.Equal(0, target.Bitmaps);
            Assert.True(target.Paths > 100);
            return (target.Right, target.Bottom);
        }).ToList();
        report.WriteLine(string.Join(", ", bounds));
        Assert.InRange(bounds[1].Right, (4 * bounds[0].Right) - 8, (4 * bounds[0].Right) + 8);
        Assert.InRange(bounds[2].Bottom, (8 * bounds[0].Bottom) - 16, (8 * bounds[0].Bottom) + 16);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public async Task Dashed_and_transparent_paths_need_no_GDI_plus()
    {
        using var session = SessionOf(PrintTestHelpers.DifficultPages());
        SandboxedPrint.StartedForTests = worker =>
        {
            using var process = Process.GetProcessById(worker.Process.Id);
            var modules = process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).ToList();
            Assert.Contains(modules, m => m.Equals("pdfium.dll", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(modules, m => m.Equals("gdiplus.dll", StringComparison.OrdinalIgnoreCase));
        };
        var before = SandboxedDocument.WorkerCount;
        using (var print = Prepare(session))
        {
            var target = new PrintTestHelpers.CountingTarget();
            print.RecordPage(0, FullPage(), annotations: true)!.Play(target, CancellationToken.None);
            Assert.True(target.Lines > 60); // the dashes, one by one
        }

        await WaitAsync(() => SandboxedDocument.WorkerCount == before);
    }

    [RequiresFact(TestRequirement.Sandbox)]
    public void A_page_that_does_not_exist_or_is_too_large_fails_and_the_next_one_works()
    {
        using var session = SessionOf(PdfiumSourcesTests.CreateTextPdf("Eins", pages: 2));
        using var print = Prepare(session);
        Assert.Contains("beschädigt", Assert.Throws<PrintingFailedException>(() => print.RecordPage(2, FullPage(), true)).Message, StringComparison.Ordinal);
        Assert.Null(Assert.Throws<PrintingFailedException>(() => PrintTestHelpers.Band(print, 9, 10, 10, 0, 0, 10, true, false)).Failure);
        Assert.True(print.RecordPage(1, FullPage(), true)!.Length > 1000);
    }

    /// <summary>More than 16 dash lengths: Windows has no pen for it. The page says so and is rendered instead, never drawn wrongly.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public void A_page_with_a_pattern_Windows_cannot_draw_is_rendered()
    {
        using var session = SessionOf(PrintTestHelpers.DifficultPages("0 0 0 RG 6 w [1 2 3 4 5 6 7 8 9 1 2 3 4 5 6 7 8 9] 0 d 50 600 m 300 600 l S"));
        using var print = Prepare(session);
        Assert.Null(print.RecordPage(0, FullPage(), annotations: true));
        Assert.Null(print.RecordPage(1, FullPage(), annotations: true));
        Assert.Contains(PrintTestHelpers.Band(print, 0, Width, Height, 0, 0, Height, true, false), b => b == 0);
    }

    /// <summary>The job is as independent of the document as before: its sources may be closed once the pages are put together.</summary>
    [RequiresFact(TestRequirement.Sandbox)]
    public void The_document_may_be_closed_while_it_is_printed()
    {
        var session = SessionOf(PdfiumSourcesTests.CreateTextPdf("Zu", pages: 3));
        var memory = SharedMemory.LiveCount;
        using var print = Prepare(session);
        Assert.Equal(memory, SharedMemory.LiveCount);
        session.Dispose();
        Assert.True(print.RecordPage(2, FullPage(), true)!.Length > 1000);
    }
}
