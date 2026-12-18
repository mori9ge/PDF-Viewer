using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Annotations;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Tabs (phases I3, I6.2): empty state, opening several files, per-tab state across switches (zoom, page, selection,
/// search, sidebar, undo), tool mode reset, duplicates, dragging a tab with Esc, closing rules, menus, and a load test
/// with 30 tabs (switch time, cache limit, closed tabs leave no handles, cache entries or reachable sessions).
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] TabTestPages = { 44, 45 };

    private static readonly string[] LoadTestSamples = { "sample-500.pdf", "rotated.pdf", "form.pdf", "watermark.pdf", "notext.pdf", "form-two-pages.pdf", "form-registration.pdf", "watermark-scan.pdf" };

    private async Task TabsScenarioAsync()
    {
        var tabs = _window.TabsManager;
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        _window.DiscardAllTabsForTest();
        await RenderFrameAsync();
        Log($"tabs empty: empty state {_window.EmptyStateVisibleForTest}, toolbar enabled {_window.ToolbarEnabledForTest}, title \"{_window.Title}\", " +
            $"print/save enabled {ApplicationCommands.Print.CanExecute(null, _window)}/{ApplicationCommands.Save.CanExecute(null, _window)}");
        CaptureWindow("30-tabs-empty");

        var menu = _window.OpenMainMenuForTest();
        await Task.Delay(150);
        await RenderFrameAsync();
        Log("menu: " + string.Join(" | ", menu.Items.OfType<MenuItem>().Select(i => $"{i.Header} [{i.InputGestureText}] {(i.IsEnabled ? "an" : "aus")}")));
        menu.IsOpen = false;

        var files = new[] { _firstPdf!, Path.Combine(dir, "rotated.pdf"), Path.Combine(dir, "form.pdf") }.Where(File.Exists).ToArray();
        var sw = Stopwatch.StartNew();
        var opening = _window.OpenFilesHereAsync(files);
        await RenderFrameAsync();
        Log($"tabs while opening: {tabs.Count} tabs after {sw.ElapsedMilliseconds} ms, loading {tabs.Tabs.Count(t => t.IsLoading)}");
        await opening;
        await WaitIdleAsync();
        Log($"tabs opened: {tabs.Count}, active \"{tabs.ActiveTab?.DisplayName}\", title \"{_window.Title}\", toolbar enabled {_window.ToolbarEnabledForTest}, tab width {_window.TabBarForTest.TabWidth:F0}");
        CaptureWindow("31-tabs-three");

        // Tab A: an edit (two pages rotated), zoom, page, search, text selection, sidebar selection.
        tabs.ActivateAt(0);
        await WaitIdleAsync();
        var a = Session;
        Thumbnails.Selection.Set(Canvas.PageCount, TabTestPages, 45);
        MainWindow.RotateRightCommand.Execute(null, Canvas); // pages 45 and 46 of A rotated: A is dirty
        Canvas.SetZoom(1.5);
        Canvas.GoToPage(40);
        await WaitIdleAsync();
        var text = await a.Text.GetAsync(40);
        var word = text.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(w => w.Length > 4 && w.All(char.IsLetter)) ?? "Seite";
        await _window.SearchForTestAsync(word);
        _window.SearchForTest.Next();
        Canvas.GoToPage(40);
        await WaitIdleAsync();
        await DragAsync(text, text.Lines[2], 0.0, text.Lines[3], 0.5);
        var selected = await SelectedTextAsync();
        Thumbnails.Selection.Set(Canvas.PageCount, TabTestPages, 45);
        var stateA = (Page: Canvas.CurrentPage, Offset: Canvas.VerticalOffset, Zoom: Canvas.Zoom, Search: Canvas.SearchQuery, Hits: Canvas.SearchHitCount, Hit: Canvas.CurrentSearchHit);
        var sidebarA = string.Join(",", Thumbnails.Selection.SelectedPages);
        // Ctrl+Tab to B.
        sw.Restart();
        _window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
        await RenderFrameAsync();
        var firstFrame = sw.Elapsed.TotalMilliseconds;
        Log(string.Create(CultureInfo.InvariantCulture,
            $"switch A->B: UI {_window.LastSwitchMilliseconds:F1} ms, first frame {firstFrame:F0} ms, active \"{tabs.ActiveTab?.DisplayName}\", tool mode {Canvas.Tools.Mode}, B dirty {Session.IsDirty}, A dirty {a.IsDirty}, title \"{_window.Title}\", search box \"{_window.SearchBoxTextForTest}\""));
        await WaitIdleAsync();
        CaptureWindow("32-tab-b");
        Canvas.Tools.Set(ToolMode.Pen); // a tool left on in B must not draw in A

        // Ctrl+Shift+Tab back to A: everything as left, cached tiles at once.
        var renderedBefore = a.Perf.TilesRendered;
        sw.Restart();
        _window.HandleTabShortcut(Key.Tab, ModifierKeys.Control | ModifierKeys.Shift);
        await RenderFrameAsync();
        firstFrame = sw.Elapsed.TotalMilliseconds;
        var renderedForFirstFrame = a.Perf.TilesRendered - renderedBefore;
        var selectedAgain = await SelectedTextAsync();
        Log(string.Create(CultureInfo.InvariantCulture,
            $"switch B->A: UI {_window.LastSwitchMilliseconds:F1} ms, first frame {firstFrame:F0} ms (tiles rendered for it {renderedForFirstFrame}), page {Canvas.CurrentPage + 1} (was {stateA.Page + 1}), " +
            $"offset same {Math.Abs(Canvas.VerticalOffset - stateA.Offset) < 0.5}, zoom {Canvas.Zoom:P0} (was {stateA.Zoom:P0}), selection same {selectedAgain == selected && selected.Length > 0}, " +
            $"search \"{Canvas.SearchQuery}\" {Canvas.SearchHitCount} hits current {Canvas.CurrentSearchHit} (was {stateA.Hits}/{stateA.Hit}), sidebar {string.Join(",", Thumbnails.Selection.SelectedPages)} (was {sidebarA}), " +
            $"dirty {a.IsDirty}, undo {a.Model.UndoDescription}, tool mode {Canvas.Tools.Mode}"));
        await WaitIdleAsync();
        CaptureWindow("33-tab-a-restored");
        _window.CloseSearchForTest(); // Esc must reach the tab drag below

        // Duplicate (other spelling) activates the existing tab.
        tabs.ActivateAt(2);
        await _window.OpenFilesHereAsync(new[] { _firstPdf!.ToUpperInvariant() });
        Log($"duplicate open: {tabs.Count} tabs, active \"{tabs.ActiveTab?.DisplayName}\"");

        // Dragging a tab: Esc puts it back, release keeps the new position.
        var first = tabs.Tabs[0];
        _window.TabBarForTest.DragTabForTest(first, 2, cancel: true);
        var afterEsc = string.Join(",", tabs.Tabs.Select(t => t.DisplayName));
        _window.TabBarForTest.DragTabForTest(first, 2, cancel: false);
        Log($"drag tab: after Esc {afterEsc}; after drop {string.Join(",", tabs.Tabs.Select(t => t.DisplayName))}");

        // Ctrl+1 / Ctrl+9, context menu entries of the middle tab.
        _window.HandleTabShortcut(Key.D1, ModifierKeys.Control);
        var ctrl1 = tabs.ActiveTab?.DisplayName;
        _window.HandleTabShortcut(Key.D9, ModifierKeys.Control);
        Log($"Ctrl+1 \"{ctrl1}\", Ctrl+9 \"{tabs.ActiveTab?.DisplayName}\"");
        var context = _window.TabBarForTest.ContextMenuFor!(tabs.Tabs[1]);
        Log("tab context menu: " + string.Join(" | ", context.Items.OfType<MenuItem>().Select(i => $"{i.Header} {(i.IsEnabled ? "an" : "aus")}")));

        // Closing the active middle tab activates its right neighbor; a changed tab asks (discarded here).
        tabs.ActivateAt(1);
        var right = tabs.Tabs[2].DisplayName;
        _window.HandleTabShortcut(Key.W, ModifierKeys.Control);
        await RenderFrameAsync();
        Log($"Ctrl+W on the middle tab: {tabs.Count} tabs, active \"{tabs.ActiveTab?.DisplayName}\" (right neighbor \"{right}\")");
        a.Model.MarkSaved(); // the edits of A are not saved; no question in the test
        await LoadTestAsync();
    }

    /// <summary>I6.2: 30 tabs of mixed samples; switching stays fast, caches stay within their one limit, closing frees everything.</summary>
    private async Task LoadTestAsync()
    {
        var tabs = _window.TabsManager;
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        var samples = LoadTestSamples
            .Select(n => Path.Combine(dir, n)).Where(File.Exists).ToList();
        var copies = Path.Combine(_outDir, "tabs");
        Directory.CreateDirectory(copies);
        var files = Enumerable.Range(0, 30).Select(i =>
        {
            var source = samples[i % samples.Count];
            var copy = Path.Combine(copies, $"{i + 1:00}-{Path.GetFileName(source)}");
            File.Copy(source, copy, overwrite: true);
            return copy;
        }).ToList();

        _window.DiscardAllTabsForTest();
        await WaitIdleAsync();
        var before = MeasureMemory();
        var liveBefore = PdfiumDocument.LiveCount;
        var sw = Stopwatch.StartNew();
        await _window.OpenFilesHereAsync(files);
        var openMs = sw.ElapsedMilliseconds;
        await WaitIdleAsync();
        var sessions = tabs.Sessions.ToList();
        Log($"load: 30 tabs opened in {openMs} ms ({tabs.Count} tabs, {sessions.Count} loaded), overflow {_window.TabBarForTest.IsOverflowing}, tab width {_window.TabBarForTest.TabWidth:F0}, " +
            $"active visible {_window.TabBarForTest.IsTabVisible(tabs.ActiveTab!)} ({tabs.ActiveIndex + 1}. tab; {_window.TabBarForTest.ScrollStateForTest})");
        CaptureWindow("34-tabs-overflow");
        tabs.ActivateAt(0);
        await RenderFrameAsync();
        Log($"load: first tab active, visible {_window.TabBarForTest.IsTabVisible(tabs.ActiveTab!)}");

        // Switch through all tabs twice, scrolling a little in each.
        double maxSwitch = 0, maxFirstFrame = 0, sumSwitch = 0, maxRender = 0;
        for (var i = 0; i < 60; i++)
        {
            sw.Restart();
            _window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
            await RenderFrameAsync();
            var frame = sw.Elapsed.TotalMilliseconds;
            maxFirstFrame = Math.Max(maxFirstFrame, frame);
            maxSwitch = Math.Max(maxSwitch, _window.LastSwitchMilliseconds);
            sumSwitch += _window.LastSwitchMilliseconds;
            Session.Perf.ResetMaxFrame();
            for (var s = 0; s < 5; s++)
            {
                Canvas.SetVerticalOffset(Canvas.VerticalOffset + 300);
                await Task.Delay(16);
            }

            maxRender = Math.Max(maxRender, Session.Perf.MaxFrameMilliseconds);
        }

        await WaitIdleAsync();
        var resources = ViewerResources.Shared;
        var during = MeasureMemory();
        Log(string.Create(CultureInfo.InvariantCulture,
            $"load: 60 switches, UI per switch avg {sumSwitch / 60:F1} ms max {maxSwitch:F1} ms, first frame max {maxFirstFrame:F0} ms, max OnRender while scrolling {maxRender:F2} ms; " +
            $"tiles {resources.Tiles.CurrentBytes / 1048576.0:F1} of {resources.Tiles.MaxBytes / 1048576.0:F0} MB, thumbnails {resources.Thumbnails.CurrentBytes / 1048576.0:F1} of {resources.Thumbnails.MaxBytes / 1048576.0:F0} MB, " +
            $"texts {resources.Texts.Count} of {resources.Texts.MaxBytes}; memory private {before.Private:F0} -> {during.Private:F0} MB ({(during.Private - before.Private) / 30:F1} MB per tab), managed {during.Managed:F0} MB, PDFium documents {PdfiumDocument.LiveCount - liveBefore}"));

        // Close all: no handles, no cache entries, no reachable session.
        var ids = sessions.SelectMany(s => s.SourceIds).ToList();
        var weak = sessions.Select(s => new WeakReference(s)).ToList();
        sessions.Clear();
        var closed = await tabs.CloseAllAsync();
        await Task.Delay(300); // sources close in the background (PDFium lock)
        await RenderFrameAsync();
        var after = MeasureMemory();
        var alive = weak.Count(w => w.IsAlive);
        var leftInCaches = ids.Count(resources.ContainsSource);
        Log($"load: close all {closed}, empty state {_window.EmptyStateVisibleForTest}, PDFium documents {PdfiumDocument.LiveCount - liveBefore}, source ids still cached {leftInCaches}, " +
            $"sessions still reachable {alive}, memory private {after.Private:F0} MB, managed {after.Managed:F1} MB");
        Directory.Delete(copies, recursive: true);
    }
}
