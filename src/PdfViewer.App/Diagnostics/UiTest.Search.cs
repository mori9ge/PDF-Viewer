using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.Core.Search;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Search popup (phase J2): Ctrl+F opens it with the focus in the field, typing searches after the debounce without
/// Enter, new input cancels at once, one character is not searched, "Keine Treffer" turns the field red, Enter cycles,
/// Esc closes it before clearing a text selection (focus in the main view), reopening restores and selects the last
/// query and searches again, a tab switch searches the other document, the popup follows window size changes and stays
/// clear of the scroll bar, the hit limit, and scrolling while a search runs.
/// </summary>
internal sealed partial class UiTest
{
    private async Task SearchPopupScenarioAsync()
    {
        var search = _window.SearchForTest;
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(29);
        await WaitIdleAsync();

        // Ctrl+F: the popup appears, the field has the (logical) focus.
        ApplicationCommands.Find.Execute(null, _window);
        await RenderFrameAsync();
        Log($"search popup: open {_window.SearchPopupVisibleForTest}, focus in field {FocusManager.GetFocusedElement(_window) == _window.SearchInputForTest}, toolbar button \"{_window.SearchButtonToolTipForTest}\"");

        // Typing without Enter: nothing is searched until the pause, then the first hit after the reading position.
        var input = _window.SearchInputForTest;
        var sw = Stopwatch.StartNew();
        foreach (var text in new[] { "Te", "Tes", "Test" })
        {
            input.Text = text;
            await Task.Delay(40);
        }

        var pendingAfterTyping = search.IsPending && search.Results is null or { Query: not "Test" };
        var typedAt = sw.Elapsed.TotalMilliseconds;
        while (search.IsPending && sw.ElapsedMilliseconds < 2000)
        {
            await Task.Delay(5);
        }

        var startedAfter = sw.Elapsed.TotalMilliseconds - typedAt;
        await SearchIdleAsync();
        Log(Inv($"search typing: pending while typing {pendingAfterTyping}, search started {startedAfter:F0} ms after the last key (debounce {SearchController.DebounceMilliseconds} ms), query \"{search.Results?.Query}\", {Canvas.SearchHitCount} hits, current hit on page {search.Results?.Current?.Page + 1} (view was at page 30), counter \"{_window.SearchCounterForTest}\""));
        await WaitIdleAsync();
        CaptureWindow("80-search-popup");

        // New input cancels the running search at once.
        input.Text = "Seite";
        search.SearchNow();
        var running = search.IsRunning;
        input.Text = "Seite 1";
        Log($"search cancel: running before {running}, running right after new input {search.IsRunning}, pending {search.IsPending}");
        await SearchIdleAsync();
        Log($"search 'Seite 1': {Canvas.SearchHitCount} hits, counter \"{_window.SearchCounterForTest}\"");

        // One character: not searched.
        input.Text = "S";
        await Task.Delay(SearchController.DebounceMilliseconds + 100);
        Log($"search one character: hits {Canvas.SearchHitCount}, running {search.IsRunning}, counter \"{_window.SearchCounterForTest}\"");

        // No hits: message and red field.
        await _window.SearchForTestAsync("xyzzyq", skipDebounce: false);
        var red = input.Background is SolidColorBrush { Color.R: > 0xF0, Color.G: < 0xF0 };
        Log($"search no hits: counter \"{_window.SearchCounterForTest}\", red field {red}");
        CaptureWindow("81-search-no-hits");

        // Enter = next (cyclic), Shift+Enter = previous.
        await _window.SearchForTestAsync("Testdokument");
        var first = Canvas.CurrentSearchHit;
        RaiseKeyOn(input, Key.Enter);
        RaiseKeyOn(input, Key.Enter);
        var afterTwo = Canvas.CurrentSearchHit;
        search.Previous();
        Log($"search Enter: current {first + 1} -> two times Enter {afterTwo + 1} -> Shift+Enter {Canvas.CurrentSearchHit + 1}, page shown {Canvas.CurrentPage + 1}, counter \"{_window.SearchCounterForTest}\"");
        var count = Canvas.SearchHitCount;
        while (Canvas.CurrentSearchHit != count - 1)
        {
            search.Next();
        }

        search.Next();
        Log($"search cyclic: after the last hit ({count}) comes hit {Canvas.CurrentSearchHit + 1} on page {Canvas.CurrentPage + 1}");

        // Esc with the focus in the main view and a text selection: closes the popup first, the selection stays.
        Canvas.GoToPage(29);
        await WaitIdleAsync();
        var page = await Session.Text.GetAsync(29);
        await DragAsync(page, page.Lines[1], 0.0, page.Lines[2], 0.5);
        Canvas.Focus();
        RaiseKey(Key.Escape);
        Log($"search Esc in the main view: popup open {_window.SearchPopupVisibleForTest}, hits shown {Canvas.SearchHitCount}, selection kept {!Canvas.Selection.IsEmpty}");
        RaiseKey(Key.Escape);
        Log($"search second Esc: selection cleared {Canvas.Selection.IsEmpty}");

        // Reopen: the last query is back, fully selected, and searched again at once.
        ApplicationCommands.Find.Execute(null, _window);
        var runningAtOnce = search.IsRunning;
        await SearchIdleAsync();
        await RenderFrameAsync();
        Log($"search reopen: field \"{input.Text}\", selected {input.SelectionLength == input.Text.Length && input.Text.Length > 0}, searching at once {runningAtOnce}, hits {Canvas.SearchHitCount}");

        // Ctrl+F while open: focus and select only, no new search.
        input.Select(0, 0);
        ApplicationCommands.Find.Execute(null, _window);
        await RenderFrameAsync();
        Log($"search Ctrl+F while open: selected {input.SelectionLength == input.Text.Length}, running {search.IsRunning}");

        // Tab switch with the popup open: the other document is searched with the same query; back: the kept hits.
        var rotated = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "rotated.pdf");
        if (File.Exists(rotated))
        {
            var hitsA = Canvas.SearchHitCount;
            await _window.OpenFilesHereAsync(new[] { rotated });
            for (var i = 0; i < 200 && search.Results is not { IsComplete: true }; i++)
            {
                await Task.Delay(25); // the tab loads in the background; the search starts when its document is there
            }

            Log($"search tab switch: popup open {_window.SearchPopupVisibleForTest}, field \"{input.Text}\" in \"{_window.TabsManager.ActiveTab?.DisplayName}\": {Canvas.SearchHitCount} hits, counter \"{_window.SearchCounterForTest}\"");
            input.Text = "Seite";
            search.SearchNow();
            await SearchIdleAsync();
            _window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
            await SearchIdleAsync();
            Log($"search back to the first tab: query \"{search.Query}\", {Canvas.SearchHitCount} hits (with \"Testdokument\" before: {hitsA}), counter \"{_window.SearchCounterForTest}\"");
            input.Text = "Testdokument";
            search.SearchNow();
            await SearchIdleAsync();
        }

        // Window size: the popup moves with the right edge, stays inside and clear of the vertical scroll bar.
        var savedWidth = _window.Width;
        foreach (var width in new[] { 1000.0, 640.0, 420.0 })
        {
            _window.Width = width;
            await RenderFrameAsync();
            _window.UpdateLayout();
            LogPopupPlacement(width);
        }

        _window.Width = savedWidth;
        await RenderFrameAsync();
        CaptureWindow("82-search-popup-resized");

        // Hit limit.
        sw.Restart();
        await _window.SearchForTestAsync("e");
        Log($"search one letter 'e': hits {Canvas.SearchHitCount}, counter \"{_window.SearchCounterForTest}\"");
        await _window.SearchForTestAsync("en");
        Log($"search 'en': {Canvas.SearchHitCount} hits in {sw.ElapsedMilliseconds} ms, limit {search.Results?.LimitReached}, counter \"{_window.SearchCounterForTest}\"");

        // Scrolling while a search runs: frames stay short (compared with the same scrolling without a search).
        _window.CloseSearchForTest();
        var frames = new List<double>();
        foreach (var withSearch in new[] { false, true })
        {
            await _window.OpenFileForTestAsync(_firstPdf!);
            Canvas.GoToPage(200);
            await WaitIdleAsync();
            Session.Perf.ResetMaxFrame();
            if (withSearch)
            {
                _window.OpenSearchForTest();
                input.Text = "Seite";
                search.SearchNow();
            }

            for (var i = 0; i < 60; i++)
            {
                Canvas.SetVerticalOffset(Canvas.VerticalOffset + 300);
                await Task.Delay(16);
            }

            await SearchIdleAsync();
            frames.Add(Session.Perf.MaxFrameMilliseconds);
        }

        Log(Inv($"search while scrolling: max OnRender {frames[1]:F2} ms with a running search, {frames[0]:F2} ms without, hits {Canvas.SearchHitCount}"));
        _window.CloseSearchForTest();
    }

    /// <summary>Waits for the search to finish (at most 30 s, so a hang shows up in the report instead of a timeout).</summary>
    private async Task SearchIdleAsync()
    {
        var idle = _window.SearchForTest.WhenIdleAsync();
        await idle.WaitAsync(TimeSpan.FromSeconds(30))
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!idle.IsCompleted)
        {
            Log($"search: NOT IDLE after 30 s (pending {_window.SearchForTest.IsPending}, running {_window.SearchForTest.IsRunning})");
        }
    }

    private void LogPopupPlacement(double windowWidth)
    {
        var popup = _window.SearchPopupForTest;
        var scroller = (ScrollViewer)Canvas.ScrollOwner!;
        var topLeft = popup.TranslatePoint(new Point(0, 0), _window);
        var right = topLeft.X + popup.ActualWidth;
        var root = (FrameworkElement)_window.Content;
        var scrollBarLeft = scroller.TranslatePoint(new Point(scroller.ActualWidth, 0), _window).X
            - (scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0);
        var toolbarBottom = _window.SearchButtonForTest.TranslatePoint(new Point(0, _window.SearchButtonForTest.ActualHeight), _window).Y;
        Log(Inv($"search popup at window width {windowWidth:F0}: x {topLeft.X:F0}..{right:F0} (content {root.ActualWidth:F0}), inside {topLeft.X >= 0 && right <= root.ActualWidth}, clear of the scroll bar {right <= scrollBarLeft + 0.5} (bar at {scrollBarLeft:F0}), top {topLeft.Y:F0} below the toolbar {topLeft.Y >= toolbarBottom}, width {popup.ActualWidth:F0}"));
    }

    /// <summary>Raises PreviewKeyDown and KeyDown on an element (route from the window).</summary>
    private static void RaiseKeyOn(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target)!;
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(preview);
        var bubble = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent, Handled = preview.Handled };
        target.RaiseEvent(bubble);
    }
}
