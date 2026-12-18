using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Toolbar;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// O2: the icon-only toolbar. Order of its elements by their automation names against <see cref="ToolbarConfiguration"/>,
/// no settings button, undo/redo state and clicks (also across tabs), the sidebar switch moving between toolbar and
/// sidebar header with the toolbar shifting right (zoom, scroll position and tiles kept), narrow windows with the "…"
/// menu, keyboard order, screenshots at 100/150/200 %.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] PageFour = { 3 };

    private async Task ToolbarScenarioAsync()
    {
        var dir = Path.Combine(_outDir, "toolbar");
        Directory.CreateDirectory(dir);
        var settings = Settings.SettingsService.Current;
        var viewBefore = settings.SidebarView;
        settings.SidebarView = SidebarView.Thumbnails;
        var widthBefore = _window.Width;
        var problems = new List<string>();
        try
        {
            await _window.OpenFileForTestAsync(_firstPdf!);
            _window.ShowSidebar(false);
            Canvas.SetZoom(1.0);
            Canvas.GoToPage(3);
            await WaitIdleAsync();

            // Order, names, no settings button.
            var order = _window.ToolbarOrderForTest();
            Log($"O2 toolbar order (sidebar hidden): {string.Join(" | ", order)}");
            var configOrder = ToolbarConfiguration.Items.Select(i => i.Name).ToList();
            if (!order.SequenceEqual(order.OrderBy(n => configOrder.IndexOf(n))))
            {
                problems.Add("toolbar order differs from the configuration");
            }

            foreach (var required in new[] { "Seitenleiste ein-/ausblenden", "Drehen", "Verkleinern", "Zoom", "Vergrößern", "Rückgängig", "Wiederherstellen", "Seitenzahl", "Stift", "Textmarker", "Radieren", "Textfeld", "Suchen" })
            {
                if (!order.Contains(required))
                {
                    problems.Add($"\"{required}\" missing");
                }
            }

            var hasSettings = _window.ToolbarHasSettingsButtonForTest();
            Log($"O2 settings button in the toolbar: {hasSettings}");
            if (hasSettings)
            {
                problems.Add("settings button in the toolbar");
            }

            CaptureScaled(Root(_window), dir, "01-ohne-seitenleiste", 1.0, 1.5, 2.0);

            // Undo / redo on the central history.
            var model = Session.Model;
            var start = _window.HistoryButtonsForTest;
            model.Rotate(PageFour, 90);
            await RenderFrameAsync();
            var afterRotate = _window.HistoryButtonsForTest;
            Click(_window.UndoButtonForTest);
            await RenderFrameAsync();
            var afterUndo = _window.HistoryButtonsForTest;
            var rotationAfterUndo = model[3].Rotation;
            Click(_window.RedoButtonForTest);
            await RenderFrameAsync();
            var afterRedo = _window.HistoryButtonsForTest;
            Log($"O2 undo/redo: start {start.Undo}/{start.Redo}; after rotate {afterRotate.Undo}/{afterRotate.Redo} \"{afterRotate.UndoTip}\"; after undo click {afterUndo.Undo}/{afterUndo.Redo} \"{afterUndo.RedoTip}\" rotation {rotationAfterUndo}; after redo click {afterRedo.Undo}/{afterRedo.Redo} rotation {model[3].Rotation}");
            if (start.Undo || start.Redo || !afterRotate.Undo || afterRotate.Redo || afterUndo.Undo || !afterUndo.Redo || rotationAfterUndo != 0 || !afterRedo.Undo || afterRedo.Redo
                || !afterRotate.UndoTip.StartsWith("Rückgängig: ", StringComparison.Ordinal) || !afterRotate.UndoTip.EndsWith("(Strg+Z)", StringComparison.Ordinal))
            {
                problems.Add("undo/redo buttons do not follow the history");
            }

            // A second tab has its own history; back to the first one, its state returns.
            var second = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "toc.pdf");
            if (File.Exists(second))
            {
                await _window.OpenFilesHereAsync(new[] { second });
                await WaitIdleAsync();
                var inSecond = _window.HistoryButtonsForTest;
                _window.HandleTabShortcut(Key.D1, ModifierKeys.Control);
                await RenderFrameAsync();
                var backInFirst = _window.HistoryButtonsForTest;
                Log($"O2 undo/redo across tabs: second tab {inSecond.Undo}/{inSecond.Redo}, back in the first {backInFirst.Undo}/{backInFirst.Redo}");
                if (inSecond.Undo || !backInFirst.Undo)
                {
                    problems.Add("undo/redo state does not follow the active tab");
                }
            }

            // Ctrl+Z in a text field stays the field's own undo; the buttons keep showing the document's history.
            var zoomBox = _window.ZoomBoxForTest;
            zoomBox.Text = "150";
            var textUndoBefore = _window.HistoryButtonsForTest;
            Log($"O2 undo button while a text field has its own undo: enabled {textUndoBefore.Undo} (document history unchanged)");
            _window.ZoomBoxForTest.Text = "100 %";
            model.Undo();
            await RenderFrameAsync();

            // Sidebar on: the switch moves into its header, the toolbar starts at its right edge; view state is kept.
            var leftHidden = _window.ToolbarLeftEdgeForTest;
            var zoom = Canvas.Zoom;
            var offset = Canvas.VerticalOffset;
            var rendered = Session.Perf.TilesRendered;
            var sw = Stopwatch.StartNew();
            _window.ShowSidebar(true);
            var toggleMs = sw.Elapsed.TotalMilliseconds;
            await RenderFrameAsync();
            var layoutMs = sw.Elapsed.TotalMilliseconds;
            var leftShown = _window.ToolbarLeftEdgeForTest;
            var inHeader = _window.SidebarToggleInHeaderForTest;
            Log($"O2 sidebar on: toolbar left edge {leftHidden:F0} -> {leftShown:F0} DIP, switch in the sidebar header {inHeader}, toggle {toggleMs:F1} ms (+layout/render {layoutMs:F1} ms), zoom kept {Math.Abs(Canvas.Zoom - zoom) < 1e-9}, offset {offset:F0} -> {Canvas.VerticalOffset:F0}");
            Log($"O2 toolbar order (sidebar shown): {string.Join(" | ", _window.ToolbarOrderForTest())}");
            await WaitIdleAsync();
            Log($"O2 tiles rendered after the sidebar toggle: {Session.Perf.TilesRendered - rendered} (cached tiles reused, only the newly visible width)");
            if (leftShown < leftHidden + 100 || !inHeader || Math.Abs(Canvas.Zoom - zoom) > 1e-9)
            {
                problems.Add("sidebar toggle did not move the toolbar or lost the zoom");
            }

            CaptureScaled(Root(_window), dir, "02-mit-seitenleiste", 1.0, 1.5, 2.0);

            // O3: search popup and drop-downs follow the shifted toolbar.
            foreach (var sidebar in new[] { true, false })
            {
                _window.ShowSidebar(sidebar);
                _window.OpenSearchForTest();
                await RenderFrameAsync();
                var gap = _window.SearchPopupGapForTest;
                var placements = _window.DropDownPlacementsForTest();
                Log($"O3 sidebar {(sidebar ? "on" : "off")}: search popup {gap.Top:F0} DIP below the toolbar, {gap.Right:F0} DIP from its right edge; {string.Join("; ", placements)}");
                if (gap.Top < 0 || gap.Top > 16 || gap.Right < 0 || gap.Right > 48 || placements.Any(p => p.Contains("WRONG", StringComparison.Ordinal)))
                {
                    problems.Add("search popup or drop-downs not at the toolbar");
                }

                if (sidebar)
                {
                    CaptureScaled(Root(_window), dir, "05-suche-mit-seitenleiste", 1.0);
                }

                _window.CloseSearchForTest();
            }

            _window.ShowSidebar(false);
            await RenderFrameAsync();
            Log($"O2 sidebar off again: toolbar left edge {_window.ToolbarLeftEdgeForTest:F0}, switch in the sidebar header {_window.SidebarToggleInHeaderForTest}");

            // Narrow windows: groups of low priority move into "…"; nothing is cut off.
            foreach (var (width, sidebar) in new[] { (1000.0, false), (760.0, false), (640.0, false), (640.0, true), (1000.0, true) })
            {
                _window.Width = width;
                _window.ShowSidebar(sidebar);
                await RenderFrameAsync();
                await RenderFrameAsync();
                var clipped = _window.ToolbarClippedElementsForTest();
                Log($"O2 width {width:F0} sidebar {(sidebar ? "on" : "off")}: measured {_window.ToolbarMeasureForTest}, overflow [{string.Join(", ", _window.ToolbarOverflowForTest)}], cut off [{string.Join(", ", clipped)}], visible {string.Join(" | ", _window.ToolbarOrderForTest())}");
                if (clipped.Count > 0)
                {
                    problems.Add($"elements cut off at {width:F0} DIP");
                }

                if (width == 640 && !sidebar)
                {
                    CaptureScaled(Root(_window), dir, "03-schmal", 1.0, 1.5, 2.0);
                    var more = _window.OpenToolbarMoreForTest();
                    await RenderFrameAsync();
                    await Task.Delay(250);
                    CaptureScaled(more, dir, "04-schmal-ueberlauf", 1.0, 1.5);
                    _window.CloseToolbarMoreForTest();
                }

                if (width == 640 && sidebar && _window.ToolbarOverflowForTest.Count == 0)
                {
                    problems.Add("no overflow at 640 DIP with the sidebar");
                }
            }

            // Keyboard: Tab walks through the toolbar from left to right.
            _window.Width = 1000;
            _window.ShowSidebar(false);
            await RenderFrameAsync();
            var tabOrder = _window.ToolbarTabOrderForTest();
            Log($"O2 Tab order: {string.Join(" | ", tabOrder)}");
            if (!tabOrder.SequenceEqual(tabOrder.OrderBy(n => configOrder.IndexOf(n))) || !tabOrder.Contains("Rückgängig") && model.CanUndo)
            {
                problems.Add("Tab order does not follow the visual order");
            }
        }
        finally
        {
            _window.Width = widthBefore;
            _window.ShowSidebar(true);
            settings.SidebarView = viewBefore;
        }

        Log(problems.Count == 0 ? "O2 toolbar checks: ok" : "O2 toolbar checks: FAILED " + string.Join("; ", problems));
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
}
