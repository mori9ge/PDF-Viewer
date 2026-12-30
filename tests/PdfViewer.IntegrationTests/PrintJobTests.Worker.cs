using System.Diagnostics;
using System.Drawing.Printing;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PdfViewer.App.Printing;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>Decisions 174 to 176: the same paper as before, and what happens when the print worker fails.</summary>
public sealed partial class PrintJobTests
{
    private const int PixelWidth = 1240;
    private const int PixelHeight = 1754;

    private static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 1200 && !done(); i++)
        {
            await Task.Delay(25);
        }

        Assert.True(done());
    }

    private static DocumentSession SessionOf(byte[] pdf, string name = "druck.pdf")
    {
        var sources = new PdfiumSources();
        return new DocumentSession(sources, sources.Add(PdfiumDocument.Open(pdf), name, null));
    }

    private string Output(string name)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, name);
        File.Delete(path);
        return path;
    }

    private static async Task PrintAsync(DocumentSession session, PrintJobSettings settings, PrinterCapabilities caps, IProgress<PrintProgress>? progress = null, CancellationToken cancellation = default)
    {
        using var job = PrintJob.Create(session, settings, caps, 0, Array.Empty<int>());
        await Task.Run(() => job.Assemble(null, cancellation), CancellationToken.None);
        await PrintJobRunner.RunAsync(job, progress, cancellation);
    }

    /// <summary>
    /// The way before: the same plan, but PDFium opens the pages in this process and draws on the device context of the printer itself.
    /// </summary>
    private static void PrintDirectly(DocumentSession session, PrintJobSettings settings, PrinterCapabilities caps)
    {
        var plan = PrintPlanner.Build(session.PageSizes, settings.PlanOptions(caps), landscape => PrinterCatalog.MeasureSheet(settings.PrinterName, settings.Paper, landscape, settings.DevMode));
        using var pages = PrintTestHelpers.OpenDirectly(session, session.Model.Pages, settings.Annotations);
        var printer = PrintJobRunner.CreatePrinterSettings(settings, caps, plan.Sides[0].Landscape);
        using var document = new PrintDocument { PrinterSettings = printer, PrintController = new StandardPrintController(), DocumentName = "vorher" };
        var index = 0;
        document.QueryPageSettings += (_, e) => PrintJobRunner.ApplyPage(e.PageSettings, printer, settings, caps, plan.Sides[index].Landscape);
        document.PrintPage += (_, e) =>
        {
            var hdc = e.Graphics!.GetHdc();
            var geometry = PrinterCatalog.ReadGeometry(hdc);
            var side = plan.Sides[index];
            foreach (var printed in side.Pages)
            {
                var (x, y, w, h) = geometry.ToDevice(printed.Placement.Bounds);
                var (cx, cy, cw, ch) = geometry.ToDevice(printed.Placement.Clip);
                using var page = pages.LoadPage(printed.Position);
                var saved = GdiNative.SaveDC(hdc);
                _ = GdiNative.IntersectClipRect(hdc, cx, cy, cx + cw, cy + ch);
                if (settings.AsImage)
                {
                    var (width, height) = ((int)Math.Round(printed.Placement.Bounds.Width / 72 * settings.QualityDpi), (int)Math.Round(printed.Placement.Bounds.Height / 72 * settings.QualityDpi));
                    var rows = Math.Clamp(PrintJob.MaxBandBytes / (width * 4), 16, height);
                    for (var top = 0; top < height; top += rows)
                    {
                        var count = Math.Min(rows, height - top);
                        var options = DirectPrintOptions.Annotations | (settings.Color ? DirectPrintOptions.None : DirectPrintOptions.Grayscale);
                        using var band = page.RenderBand(width, height, printed.Placement.QuarterTurns, top, count, options);
                        var (y0, y1) = (y + (int)((long)top * h / height), y + (int)((long)(top + count) * h / height));
                        var pinned = GCHandle.Alloc(band.Pixels, GCHandleType.Pinned);
                        GdiNative.DrawBand(hdc, x, y0, w, y1 - y0, pinned.AddrOfPinnedObject(), width, count);
                        pinned.Free();
                    }
                }
                else
                {
                    page.RenderToDevice(hdc, x, y, w, h, printed.Placement.QuarterTurns, DirectPrintOptions.Annotations);
                }

                GdiNative.RestoreDC(hdc, saved);
                if (side.Frames)
                {
                    GdiNative.DrawFrame(hdc, x, y, x + w, y + h, geometry.DpiX / 150);
                }
            }

            e.Graphics.ReleaseHdc(hdc);
            e.HasMorePages = ++index < plan.Sides.Count;
        };
        document.Print();
    }

    /// <summary>
    /// The same paper as before, pixel by pixel: text, highlight, ink, text box, form values, turned and mixed pages, clip paths, pictures,
    /// several pages per sheet, as vectors and as pictures. Only two things differ at their edges: transparent areas (the highlight) now have
    /// the full resolution of the printer, and what PDFium drew with GDI+ (dashes, half-transparent paths) is drawn without it.
    /// </summary>
    [RequiresTheory(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    [InlineData("plain", "vector", true)]
    [InlineData("annotated", "vector", false)]
    [InlineData("annotated", "picture", true)]
    [InlineData("annotated", "gray picture", true)]
    [InlineData("plain", "four per sheet", true)]
    [InlineData("difficult", "vector", false)]
    public async Task The_paper_is_the_same_as_before(string document, string way, bool exact)
    {
        var caps = PdfPrinterCapabilities()!;
        using var session = document == "difficult" ? SessionOf(PrintTestHelpers.DifficultPages()) : (await PrintPathTests.CreateAnnotatedSessionAsync()).Session;
        if (document == "plain")
        {
            var page = session.PageAt(0);
            session.Model.RemoveAnnotations(session.Model.GetAnnotations(page).Items.OfType<Core.Annotations.HighlightAnnotation>().Select(a => (page, a.Id)).ToList());
        }

        if (document != "difficult")
        {
            session.Model.Rotate(new[] { session.PageCount - 1 }, 90); // mixed: this one is landscape
        }

        var settings = Settings(caps, string.Empty, asImage: way.EndsWith("picture", StringComparison.Ordinal)) with { Color = way != "gray picture" };
        if (way == "four per sheet")
        {
            settings = settings with { Layout = new PrintLayoutOptions(), PagesPerSheet = 4, NUp = new NUpOptions(Frames: true) };
        }

        var (before, now) = (Output("vorher.pdf"), Output("jetzt.pdf"));
        PrintDirectly(session, settings with { OutputFile = before }, caps);
        await PrintAsync(session, settings with { OutputFile = now }, caps);
        await WaitForFileAsync(before);
        await WaitForFileAsync(now);
        var count = TryPageCount(before);
        Assert.Equal(count, TryPageCount(now));
        for (var page = 0; page < count; page++)
        {
            var expected = RenderPage(before, page, PixelWidth, PixelHeight);
            var actual = RenderPage(now, page, PixelWidth, PixelHeight);
            Assert.Contains(expected, b => b < 128);
            var (max, mean) = PrintTestHelpers.CompareBlocks(expected, actual, PixelWidth, PixelHeight, 8);
            output.WriteLine($"{document}, {way}, sheet {page + 1}: equal {expected.AsSpan().SequenceEqual(actual)}, block difference max {max:F1}, mean {mean:F3}");
            Assert.True(exact ? expected.AsSpan().SequenceEqual(actual) : mean < 0.25 && max < 110, $"sheet {page + 1}: max {max:F1}, mean {mean:F3}");
        }
    }

    /// <summary>Whatever happens to the worker: the job is taken back, the message says why, the document is untouched, and printing again works.</summary>
    [RequiresTheory(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    [InlineData("ended before", WorkerFailure.Crashed)]
    [InlineData("ended in the middle", WorkerFailure.Crashed)]
    [InlineData("hangs in the middle", WorkerFailure.TimedOut)]
    [InlineData("other bytes", WorkerFailure.InvalidResponse)]
    [InlineData("a changed record", WorkerFailure.InvalidResponse)]
    [InlineData("a page cut off", WorkerFailure.InvalidResponse)]
    [InlineData("a page instead of progress", WorkerFailure.InvalidResponse)]
    public async Task A_lost_worker_takes_the_job_back_and_printing_can_be_repeated(string what, WorkerFailure expected)
    {
        var caps = PdfPrinterCapabilities()!;
        using var session = SessionOf(PdfiumSourcesTests.CreateTextPdf("Ausfall", pages: 4));
        session.Model.Rotate(new[] { 1 }, 180);
        var workers = SandboxedDocument.WorkerCount;
        WorkerConnection? worker = null;
        SandboxedPrint.StartedForTests = started =>
        {
            worker = started;
            if (what == "ended before")
            {
                started.Process.Kill();
            }
        };
        var (page, parts) = (0, 0);
        SandboxedPrint.ForgeForTests = frame => (what, frame.Kind) switch
        {
            ("a page instead of progress", WorkerMessage.Progress) => frame with { Kind = WorkerMessage.Output },
            ("other bytes", WorkerMessage.Output) when page == 3 => frame with { Payload = "MZ und so weiter"u8.ToArray() },
            ("a changed record", WorkerMessage.Output) when page == 3 && parts++ == 0 => Changed(frame),
            ("a page cut off", WorkerMessage.Output) when page == 3 => frame with { Payload = frame.Payload[..(frame.Payload.Length / 2 / 4 * 4)] },
            _ => frame,
        };
        var progress = new SyncProgress(p =>
        {
            page = p.Text.StartsWith("Seite 3 ", StringComparison.Ordinal) ? 3 : page;
            if (page == 3 && what == "ended in the middle")
            {
                worker!.Process.Kill();
            }
            else if (page == 3 && what == "hangs in the middle")
            {
                WorkerConnection.TimeLimitForTests = TimeSpan.FromSeconds(1.5);
                _ = NtSuspendProcess(worker!.Process.Handle);
            }
        });
        var file = Output("ausfall.pdf");

        var error = await Assert.ThrowsAsync<PrintingFailedException>(() => PrintAsync(session, Settings(caps, file), caps, progress));

        Assert.Equal(expected, error.Failure);
        Assert.Equal(WorkerFailureText.PrintFailed(expected), PrintErrors.Describe(error, PdfPrinter));
        await Task.Delay(500);
        Assert.False(File.Exists(file) && TryPageCount(file) > 0, "half a job was printed");
        Assert.True(session is { IsDirty: true, HasLostWorker: false, Unavailable: null });
        Assert.True(session.Model.CanUndo);
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);

        Dispose();
        file = Output("nochmal.pdf");
        await PrintAsync(session, Settings(caps, file), caps);
        Assert.Equal(4, TryPageCount(await WaitForFileAsync(file)));

        // The first record behind header and units becomes a comment (EMF+).
        static WireFrame Changed(WireFrame frame)
        {
            var payload = (byte[])frame.Payload.Clone();
            payload[108 + 12 + 16 + 16] = 70;
            return frame with { Payload = payload };
        }
    }

    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Canceling_ends_a_stuck_worker_at_once()
    {
        var caps = PdfPrinterCapabilities()!;
        using var session = SessionOf(PdfiumSourcesTests.CreateTextPdf("Abbruch", pages: 3));
        var workers = SandboxedDocument.WorkerCount;
        using var cancel = new CancellationTokenSource();
        WorkerConnection? worker = null;
        SandboxedPrint.StartedForTests = started => worker = started;
        var stuck = new TaskCompletionSource();
        var progress = new SyncProgress(p =>
        {
            if (p.Text.StartsWith("Seite 2 ", StringComparison.Ordinal))
            {
                _ = NtSuspendProcess(worker!.Process.Handle);
                stuck.TrySetResult();
            }
        });
        var printing = PrintAsync(session, Settings(caps, Output("abbruch.pdf")), caps, progress, cancel.Token);
        await stuck.Task.WaitAsync(TimeSpan.FromSeconds(60));
        await Task.Delay(200);
        var sw = Stopwatch.StartNew();
        await cancel.CancelAsync();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), "canceling blocks the window");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => printing.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    /// <summary>A driver that takes longer for a page than a worker may: the worker has nothing to do meanwhile and is not blamed.</summary>
    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Waiting_for_the_driver_does_not_count_as_a_stuck_worker()
    {
        var caps = PdfPrinterCapabilities()!;
        using var session = SessionOf(PdfiumSourcesTests.CreateTextPdf("Langsam", pages: 2));
        SandboxedPrint.StartedForTests = _ => WorkerConnection.TimeLimitForTests = TimeSpan.FromSeconds(1.5);
        var file = Output("langsam.pdf");
        await PrintAsync(session, Settings(caps, file), caps, new SyncProgress(p => Thread.Sleep(p.Text.StartsWith("Seite", StringComparison.Ordinal) ? 4000 : 0)));
        Assert.Equal(2, TryPageCount(await WaitForFileAsync(file)));
    }

    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Damaged_and_malicious_files_are_printed_or_refused_with_a_message()
    {
        var caps = PdfPrinterCapabilities()!;
        var (workers, printed) = (SandboxedDocument.WorkerCount, 0);
        WorkerLauncher.AdjustForTests = info => info with { MemoryLimit = 384L << 20 }; // cyclic-form.pdf filled whatever it got before PDFium 8244 (decision 193)
        try
        {
            foreach (var file in SampleScript.Hostile())
            {
                var loads = PdfiumPasswords.LoadCount;
                var name = Path.GetFileName(file);
                using var session = SessionFactory.Create(file, null, TestConsent.Recording(new List<string>(), answer: true)).Session;
                if (session is null)
                {
                    continue;
                }

                await session.WhenFormModelsLoadedAsync();
                var error = await Record.ExceptionAsync(() => PrintAsync(session, Settings(caps, Output(name), new PrintSelection(PrintRangeKind.Custom, "1")), caps));
                output.WriteLine($"{name}: {error?.Message ?? "printed"}");
                Assert.True(error is null or PrintingFailedException, $"{name}: {error}");
                Assert.NotEqual(WorkerFailure.InvalidResponse, (error as PrintingFailedException)?.Failure); // damaged, but no attack on the protocol
                Assert.Equal(loads, PdfiumPasswords.LoadCount);
                printed += error is null ? 1 : 0;
            }
        }
        finally
        {
            WorkerLauncher.AdjustForTests = null;
        }

        Assert.True(printed >= 2, $"only {printed} files were printed");
        await WaitAsync(() => SandboxedDocument.WorkerCount == workers);
    }

    [RequiresFact(TestRequirement.PdfPrinter, TestRequirement.Sandbox)]
    public async Task Fifty_jobs_leave_no_processes_handles_GDI_objects_or_files()
    {
        var caps = PdfPrinterCapabilities()!;

        // Little to print, but every kind of object: pens, brushes, a clip path, a picture.
        using var session = SessionOf(PrintTestHelpers.DifficultPages("BT /F1 12 Tf 50 780 Td (Viele) Tj ET q 1 0 0 RG 3 w [12 6] 0 d 50 730 m 90 730 l S Q q 300 640 m 300 690 380 690 380 640 c h W n 290 580 90 90 re f Q q 9 0 0 9 50 500 cm /Im1 Do Q"));
        var expected = Count();
        var files = Files();
        for (var i = 0; i < 3; i++)
        {
            await PrintOneAsync(i); // warm
        }

        await WaitAsync(() => Count() == expected);
        var before = Measure();
        for (var i = 0; i < 50; i++)
        {
            await PrintOneAsync(i);
        }

        await WaitAsync(() => Count() == expected);
        var after = Measure();
        output.WriteLine($"{before} -> {after}");
        Assert.True(after.Handles - before.Handles < 40, $"handles {before.Handles} -> {after.Handles}");
        Assert.True(after.Gdi - before.Gdi < 10, $"GDI objects {before.Gdi} -> {after.Gdi}");
        Assert.Equal(files, Files());

        async Task PrintOneAsync(int number)
        {
            var file = Output("viele.pdf");
            var settings = Settings(caps, file, new PrintSelection(PrintRangeKind.Custom, number % 2 == 0 ? "1" : "2"), asImage: number % 10 == 9);
            if (number % 10 == 5)
            {
                SandboxedPrint.ForgeForTests = f => f.Kind == WorkerMessage.Output ? f with { Payload = f.Payload[..^4] } : f; // refused
                await Assert.ThrowsAsync<PrintingFailedException>(() => PrintAsync(session, settings, caps));
                SandboxedPrint.ForgeForTests = null;
                return;
            }

            await PrintAsync(session, settings, caps);
        }

        static (int Workers, int Memory) Count() => (SandboxedDocument.WorkerCount, SharedMemory.LiveCount);

        // Without the folders other parts of the app make: another test process may be at work.
        static string[] Files() => Directory.Exists(Core.IO.AppTempFolder.Default.Root)
            ? Directory.GetFileSystemEntries(Core.IO.AppTempFolder.Default.Root).Where(f => !Path.GetFileName(f).StartsWith("drag", StringComparison.Ordinal) && !Path.GetFileName(f).StartsWith("clipboard", StringComparison.Ordinal)).ToArray()
            : Array.Empty<string>();

        static (int Handles, int Gdi) Measure()
        {
            for (var i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            using var self = Process.GetCurrentProcess();
            return (self.HandleCount, GetGuiResources(self.SafeHandle, 0));
        }
    }

    [LibraryImport("ntdll")]
    private static partial int NtSuspendProcess(SafeProcessHandle process);

    [LibraryImport("user32")]
    private static partial int GetGuiResources(SafeProcessHandle process, int kind);
}
