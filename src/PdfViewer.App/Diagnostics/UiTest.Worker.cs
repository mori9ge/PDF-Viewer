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

        // Writing asks first after a crash (default No), then works.
        var (confirm, questions) = (_window.Confirm, new List<string>());
        try
        {
            _window.Confirm = (title, _) =>
            {
                questions.Add(title);
                return questions.Count > 1;
            };
            var refused = await _window.SaveAsync(saveAs: false);
            var saved = await _window.SaveAsync(saveAs: false);
            Log($"worker save after a crash: questions {string.Join(" | ", questions)}; answered No: saved {refused}, dirty kept; answered Yes: saved {saved}, dirty {Session.IsDirty}, asks again {Session.HasLostWorker}");
        }
        finally
        {
            _window.Confirm = confirm;
        }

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
        await WaitForAsync(() => SandboxedDocument.WorkerCount == 0);
        Log($"worker processes after closing one tab {afterOne} (expected 1), after closing all {SandboxedDocument.WorkerCount} (expected 0), documents open {OpenDocuments}");
        await _window.OpenFileForTestAsync(_firstPdf!);
        await WaitIdleAsync();
    }
}
