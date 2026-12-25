using System.Diagnostics;
using System.IO;
using PdfViewer.App.Theme;
using PdfViewer.Core.Theming;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// "worker" (decision 168): the PDF worker is ended while its document is shown, as in the Task Manager. The first time another one
/// takes over unnoticed, the second time the tab shows the error; "Neu laden" brings the document back with every change. Also in a
/// torn-off window and after docking it again; at the end no process is left.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] RotatedPage = { 1 };
    private static readonly int[] DeletedPage = { 3 };

    private SandboxedDocument Worker => (SandboxedDocument)Session.FileDocument!;

    private async Task KillWorkerAsync()
    {
        await WaitForAsync(() => Worker.WorkerProcessId is not null);
        var failures = Worker.FailureCount;
        using (var process = Process.GetProcessById(Worker.WorkerProcessId!.Value))
        {
            process.Kill();
        }

        await WaitForAsync(() => Worker.FailureCount > failures);
        await RenderFrameAsync();
    }

    /// <summary>
    /// Writing runs in a worker of its own (decision 171): it needs no question after a crash. If that worker is ended, the file stays
    /// as it was and saving again works. Printing is the same (decision 176): no question, and a lost print worker only ends the job.
    /// </summary>
    private async Task WorkerWritingAsync(string file)
    {
        await _window.InsertFilesAsync(new[] { _firstPdf! }, 1);
        await WaitIdleAsync();
        var (confirm, questions, pages, original) = (_window.Confirm, new List<string>(), Session.PageCount, await File.ReadAllBytesAsync(file));
        try
        {
            _window.Confirm = (title, _) =>
            {
                questions.Add(title);
                return false;
            };
            SandboxedAssembly.StartedForTests = worker => worker.Process.Kill();
            var lost = await _window.SaveAsync(saveAs: false);
            SandboxedAssembly.StartedForTests = null;
            var now = await File.ReadAllBytesAsync(file);
            var same = original.AsSpan().SequenceEqual(now);
            Log($"worker ended while saving: saved {lost} (expected False), file unchanged {same}, dirty {Session.IsDirty}, pages {Session.PageCount} (was {pages}), error shown {_window.FailedStateVisibleForTest} (expected False), status \"{_window.StatusTextForTest}\"");

            var before = Session.HasLostWorker;
            var saved = await _window.SaveAsync(saveAs: false);
            await WaitIdleAsync();
            Log($"worker save after crashes ({before}): saved {saved}, dirty {Session.IsDirty}, pages {Session.PageCount} (was {pages}), questions {questions.Count} (expected 0), processes {SandboxedDocument.WorkerCount} (expected 1)");

            // The page is dragged out and printed while the document has just lost its worker again.
            await KillWorkerAsync();
            var dragged = _window.CanExportDraggedPages() ? _window.CreateDragExportFile(FirstPage, new[] { Session.Model.Pages[0] }) : null;
            Log($"worker drag export after a crash: file {dragged is not null && File.Exists(dragged)} (expected True), questions {questions.Count} (expected 0)");
            var caps = await Task.Run(() => Printing.PrinterCatalog.LoadCapabilities("Microsoft Print to PDF"));
            if (caps.IsValid)
            {
                var printed = Path.Combine(Path.GetDirectoryName(file)!, "druck.pdf");
                File.Delete(printed);
                var settings = new Printing.PrintJobSettings("Microsoft Print to PDF", caps.DefaultPaper, Core.Printing.PrintOrientation.Auto, Core.Printing.PrintDuplex.None, true, 1, true,
                    new Core.Printing.PrintSelection(Core.Printing.PrintRangeKind.Custom, "1-2"), new Core.Printing.PrintLayoutOptions(), Annotations: true, AsImage: false, Printing.PrintQuality.Standard, OutputFile: printed);
                var workers = SandboxedDocument.WorkerCount;
                await _window.PrintForTest(settings, caps);
                await WaitForAsync(() => File.Exists(printed));
                Log($"worker print after a crash: file {File.Exists(printed)} (expected True), questions {questions.Count} (expected 0), error \"{_window.LastPrintError}\"");

                SandboxedPrint.StartedForTests = worker => worker.Process.Kill();
                await _window.PrintForTest(settings, caps);
                SandboxedPrint.StartedForTests = null;
                await WaitForAsync(() => SandboxedDocument.WorkerCount <= workers);
                Log($"print worker ended: error \"{_window.LastPrintError}\", document shown {!_window.FailedStateVisibleForTest} (expected True), pages {Session.PageCount} (was {pages}), processes {SandboxedDocument.WorkerCount - workers} more (expected 0)");
                File.Delete(printed);
                await _window.PrintForTest(settings, caps);
                await WaitForAsync(() => File.Exists(printed));
                Log($"worker print repeated: file {File.Exists(printed)} (expected True), error \"{_window.LastPrintError}\" (expected none)");
            }
        }
        finally
        {
            SandboxedPrint.StartedForTests = null;
            SandboxedAssembly.StartedForTests = null;
            _window.Confirm = confirm;
        }

        await KillWorkerAsync();
        await WaitForAsync(() => _window.FailedStateVisibleForTest);
        Log($"worker reloaded after saving and printing: {await _window.ReloadDocumentAsync()}, pages {Session.PageCount} (was {pages}), error shown {_window.FailedStateVisibleForTest} (expected False)");
        await WaitIdleAsync();
    }

    private async Task WorkerScenarioAsync()
    {
        var folder = Path.Combine(_outDir, "worker");
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, "worker.pdf");
        File.Copy(_firstPdf!, copy, overwrite: true);
        await _window.OpenFileForTestAsync(copy);
        await WaitIdleAsync();
        await WaitForAsync(() => SandboxedDocument.WorkerCount == 1);
        Log($"worker: one document, processes {SandboxedDocument.WorkerCount}");
        Session.Model.Rotate(RotatedPage, 90);
        Session.Model.Delete(DeletedPage);
        var (pages, rendered) = (Session.PageCount, Session.Perf.TilesRendered);

        await KillWorkerAsync();
        Canvas.GoToPage(20);
        await WaitIdleAsync();
        Log($"worker killed once: error shown {_window.FailedStateVisibleForTest} (expected False), tiles rendered after it {Session.Perf.TilesRendered - rendered}, failed tiles {Session.FailedTileCount}, pages {Session.PageCount} (was {pages}), dirty {Session.IsDirty}");
        Capture("worker-1-replaced");

        await KillWorkerAsync();
        await WaitForAsync(() => _window.FailedStateVisibleForTest);
        Canvas.GoToPage(40);
        await WaitIdleAsync();
        Log($"worker killed twice: error shown {_window.FailedStateVisibleForTest} \"{_window.FailedTitleForTest}\", pages {Session.PageCount} (was {pages}), dirty {Session.IsDirty}, can undo {Session.Model.CanUndo}, failed tiles {Session.FailedTileCount}, status \"{_window.StatusTextForTest}\"");
        // Only what this scenario shows: the theme scenario before it collects findings without reporting them.
        _unreadable.Clear();
        _readableTexts = 0;
        foreach (var (mode, name) in new[] { (AppearanceMode.Dark, "dark"), (AppearanceMode.Light, "light") })
        {
            Settings.SettingsService.Current.Appearance = mode;
            ThemeService.Refresh();
            await RenderFrameAsync();
            CheckReadable(_window, "worker-error-" + name);
            CaptureWindow("worker-2-error-" + name);
            ReportReadable("worker error, " + name, minimum: 20);
        }

        rendered = Session.Perf.TilesRendered;
        var sw = Stopwatch.StartNew();
        var reloaded = await _window.ReloadDocumentAsync();
        await WaitIdleAsync();
        await WaitForAsync(() => Session.Perf.TilesRendered > rendered);
        Log($"worker reloaded {reloaded} in {sw.ElapsedMilliseconds} ms: error shown {_window.FailedStateVisibleForTest} (expected False), page {Canvas.CurrentPage + 1}, tiles rendered {Session.Perf.TilesRendered - rendered}, pages {Session.PageCount} (was {pages}), page 2 rotated {Session.Model[1].Rotation}, dirty {Session.IsDirty}, processes {SandboxedDocument.WorkerCount}");
        Capture("worker-3-reloaded");
        await Session.Indexer.WhenCompleteAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Log($"worker index complete after the reload: {Session.SearchIndex.Count} pages");

        await WorkerWritingAsync(copy);

        // The worker belongs to the document, not to the window: tear the tab off and dock it back.
        await _window.OpenFilesHereAsync(new[] { _firstPdf! });
        await WaitIdleAsync();
        var process = Worker.WorkerProcessId;
        var other = _window.TearOffTab(_window.TabsManager.ActiveTab!, w => (w.Left, w.Top) = (-20000, 0))!;
        await WaitIdleAsync();
        var moved = ((SandboxedDocument)other.TabsManager.ActiveSession!.FileDocument!).WorkerProcessId;
        var back = other.MoveAllTabsTo(_window, 1, activate: true);
        await WaitIdleAsync();
        Log($"worker after tearing off and docking: same process {process == moved && process == Worker.WorkerProcessId} ({back.Error?.Message ?? "ok"}), processes {SandboxedDocument.WorkerCount} for {_window.TabCountForTest} tabs");

        await _window.TabsManager.CloseAsync(_window.TabsManager.ActiveTab!);
        await WaitForAsync(() => SandboxedDocument.WorkerCount == 1);
        var afterOne = SandboxedDocument.WorkerCount;
        await _window.TabsManager.CloseAllAsync();
        await WaitForAsync(() => SandboxedDocument.WorkerCount == 0 && OpenDocuments == 0);
        Log($"worker processes after closing one tab {afterOne} (expected 1), after closing all {SandboxedDocument.WorkerCount} (expected 0), documents open {OpenDocuments} (expected 0)");
        await _window.OpenFileForTestAsync(_firstPdf!);
        await WaitIdleAsync();
    }
}
