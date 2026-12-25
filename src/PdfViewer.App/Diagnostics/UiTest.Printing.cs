using System.Diagnostics;
using System.Windows;
using PdfViewer.App.Printing;
using PdfViewer.Core.Printing;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Print dialog (H3): opens without waiting for the printers, range check with position, summary, preview over the live
/// pipeline (complete, then paging), options rebuild the plan. Nothing is printed here.
/// </summary>
internal sealed partial class UiTest
{
    private async Task PrintDialogScenarioAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(2);
        await WaitIdleAsync();

        var sw = Stopwatch.StartNew();
        var dialog = _window.OpenPrintDialogForTest();
        var openMs = sw.Elapsed.TotalMilliseconds;
        await RenderFrameAsync();
        Log($"print: dialog open in {openMs:F0} ms (first frame {sw.ElapsedMilliseconds} ms), printers loaded: {dialog.CanPrint}");
        try
        {
            await dialog.WhenPrinterReadyAsync;
            await Task.Delay(50);
            Log($"print: printers ready after {sw.ElapsedMilliseconds} ms, summary \"{dialog.Summary}\", can print {dialog.CanPrint}");
            await WaitForPreviewAsync(dialog);
            Log($"print: preview complete={dialog.PreviewControl.IsComplete}, bitmaps rendered {dialog.PreviewControl.RenderedCount}, sides {dialog.Plan?.Sides.Count}");
            CaptureElement(dialog.Content as FrameworkElement, "90-print-dialog");

            dialog.SetRangeForTest("1-3, x");
            Log($"print: range \"1-3, x\" -> error \"{dialog.RangeError}\", can print {dialog.CanPrint}");
            dialog.SetRangeForTest("1-3, 5, 8-");
            Log($"print: range \"1-3, 5, 8-\" -> {dialog.Plan?.PageCount} pages, summary \"{dialog.Summary}\", error \"{dialog.RangeError}\"");
            dialog.SetRangeForTest("-2");
            dialog.SetOptionsForTest(copies: 3, collate: true);
            Log($"print: 2 pages x 3 copies -> \"{dialog.Summary}\" (driver copies {dialog.Plan?.CopiesByDriver})");
            dialog.SetOptionsForTest(copies: 1, parity: PageParity.Odd, reverse: true);
            dialog.SetRangeForTest("1-6");
            Log($"print: odd + reverse of 1-6 -> positions {string.Join(",", dialog.Plan!.Sides.Select(s => s.Pages[0].Position))}, summary \"{dialog.Summary}\"");
            dialog.SetOptionsForTest(parity: PageParity.All, reverse: false, scale: PrintScaleMode.ActualSize, annotations: false);
            dialog.GoToSideForTest(1);
            await WaitForPreviewAsync(dialog);
            Log($"print: actual size, side {dialog.SideIndex + 1}: scale {dialog.Plan!.Sides[dialog.SideIndex].Pages[0].Placement.Scale:F2}, hint \"{dialog.Hint.Replace('\n', ' ')}\"");
            CaptureElement(dialog.Content as FrameworkElement, "91-print-dialog-actual-size");
            dialog.SetOptionsForTest(scale: PrintScaleMode.Fit, annotations: true, orientation: 2);
            await WaitForPreviewAsync(dialog);
            CaptureElement(dialog.Content as FrameworkElement, "92-print-dialog-landscape");
            dialog.SetRangeForTest("1-12");
            dialog.SetOptionsForTest(orientation: 0, pagesPerSheet: 4, frames: true);
            await WaitForPreviewAsync(dialog);
            Log($"print: 4 per sheet of 1-12 -> \"{dialog.Summary}\", side 1 has {dialog.Plan!.Sides[0].Pages.Count} pages, landscape {dialog.Plan.Sides[0].Landscape}");
            CaptureElement(dialog.Content as FrameworkElement, "93-print-dialog-4-up");
            dialog.SetOptionsForTest(pagesPerSheet: 6, columns: true, frames: false);
            await WaitForPreviewAsync(dialog);
            Log($"print: 6 per sheet by columns -> \"{dialog.Summary}\", landscape {dialog.Plan!.Sides[0].Landscape}");
            CaptureElement(dialog.Content as FrameworkElement, "94-print-dialog-6-up");
        }
        finally
        {
            dialog.Close();
        }

        await PrintJobScenarioAsync();
    }

    /// <summary>
    /// H4: a real job to "Microsoft Print to PDF" (into a file in the output folder, no paper): progress dialog, the app
    /// stays usable (scrolling while the spooler works), the result has the pages, the print worker is gone.
    /// </summary>
    private async Task PrintJobScenarioAsync()
    {
        const string printer = "Microsoft Print to PDF";
        var caps = await Task.Run(() => PrinterCatalog.LoadCapabilities(printer));
        if (!caps.IsValid)
        {
            Log($"print job: {printer} not installed, scenario skipped");
            return;
        }

        var outFile = System.IO.Path.Combine(_outDir, "print-job.pdf");
        System.IO.File.Delete(outFile);
        var settings = new PrintJobSettings(printer, caps.DefaultPaper, PrintOrientation.Auto, PrintDuplex.None, true, 1, true,
            new PrintSelection(PrintRangeKind.Custom, "1-12"), new PrintLayoutOptions(), Annotations: true, AsImage: false, PrintQuality.Standard, OutputFile: outFile);
        var sw = Stopwatch.StartNew();
        var job = _window.PrintForTest(settings, caps);
        var scrolls = 0;
        // How long the user interface is busy at a stretch: every piece of work of its thread while the job runs.
        var (pauses, full) = (GC.GetTotalPauseDuration(), GC.CollectionCount(2));
        var (busy, work, operations) = (new Stopwatch(), new List<(double Milliseconds, long At)>(), 0);
        void Started(object? sender, System.Windows.Threading.DispatcherHookEventArgs e) => busy.Restart();
        void Completed(object? sender, System.Windows.Threading.DispatcherHookEventArgs e) 
        {
            operations++;
            if (busy.Elapsed.TotalMilliseconds is var ms && ms > 8)
            {
                work.Add((ms, sw.ElapsedMilliseconds));
            }
        }

        _window.Dispatcher.Hooks.OperationStarted += Started;
        _window.Dispatcher.Hooks.OperationCompleted += Completed;
        Session.Perf.ResetMaxFrame();
        while (!job.IsCompleted && sw.Elapsed < TimeSpan.FromSeconds(60))
        {
            Canvas.SetVerticalOffset(Canvas.VerticalOffset + 200); // the UI stays usable while printing
            scrolls++;
            await Task.Delay(16);
        }

        await job;
        _window.Dispatcher.Hooks.OperationStarted -= Started;
        _window.Dispatcher.Hooks.OperationCompleted -= Completed;
        for (var i = 0; i < 100 && !System.IO.File.Exists(outFile); i++)
        {
            await Task.Delay(50);
        }

        await Task.Delay(300);
        var pages = 0;
        if (System.IO.File.Exists(outFile))
        {
            using var printed = Pdfium.PdfiumDocument.Open(outFile);
            pages = printed.PageCount;
        }

        Log($"print job: 12 pages to {printer} in {sw.ElapsedMilliseconds} ms, {scrolls} scroll steps meanwhile, max OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms, result {pages} pages, error \"{_window.LastPrintError}\", print workers {Pdfium.Sandbox.SandboxedDocument.WorkerCount - 1} (expected 0)");

        Log($"print job: work of the user interface thread over 8 ms, {operations} operations: {string.Join(", ", work.Select(w => $"{w.Milliseconds:F0} ms at {w.At} ms"))}; garbage collection paused {(GC.GetTotalPauseDuration() - pauses).TotalMilliseconds:F0} ms, {GC.CollectionCount(2) - full} full");

        // Cancel right away: nothing complete arrives, the print worker is gone.
        var canceledFile = System.IO.Path.Combine(_outDir, "print-canceled.pdf");
        System.IO.File.Delete(canceledFile);
        var canceled = _window.PrintForTest(settings with { OutputFile = canceledFile, Selection = new PrintSelection() }, caps);
        await Task.Delay(150);
        var cancel = Stopwatch.StartNew();
        _window.CancelPrintForTest();
        var blocked = cancel.Elapsed.TotalMilliseconds;
        await canceled;
        Log($"print job canceled: user interface busy {blocked:F1} ms, over after {cancel.ElapsedMilliseconds} ms, file written {System.IO.File.Exists(canceledFile)}, print workers {Pdfium.Sandbox.SandboxedDocument.WorkerCount - 1} (expected 0), status \"{_window.StatusTextForTest}\"");
    }

    private static async Task WaitForPreviewAsync(PrintDialogWindow dialog)
    {
        await RenderFrameAsync();
        for (var i = 0; i < 300 && !dialog.PreviewControl.IsComplete; i++)
        {
            await Task.Delay(20);
            await RenderFrameAsync();
        }
    }
}
