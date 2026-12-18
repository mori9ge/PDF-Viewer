using System.Globalization;
using System.IO;
using PdfViewer.App.Tabs;
using PdfViewer.Core;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Docking a whole window onto another window's tab bar (phase J5.5, decision 88). Windows' modal move loop cannot be
/// scripted: the scenario feeds the message sequence of a title bar drag (SC_MOVE + HTCAPTION, WM_ENTERSIZEMOVE,
/// WM_MOVING, WM_EXITSIZEMOVE) with synthetic pointer positions and keys into the same code
/// (<see cref="WindowMoveDocking"/> → <see cref="WindowDockPolicy"/>); the target bars and the translucency are real
/// (the latter through the real <c>WM_STYLECHANGING</c> of the window).
/// </summary>
internal sealed partial class UiTest
{
    private static readonly string[] DockSourceSamples = { "sample-500.pdf", "rotated.pdf", "form.pdf" };
    private static readonly string[] DockTargetSamples = { "watermark.pdf", "notext.pdf" };

    private async Task WindowDockScenarioAsync()
    {
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        _window.CloseSearchForTest();
        _window.DiscardAllTabsForTest();
        await _window.OpenFilesHereAsync(DockTargetSamples.Select(n => Path.Combine(dir, n)).ToList());
        var moved = _window.OpenNewWindow();
        moved.Top = _window.Top + 1000; // away from the target; only the pointer counts
        await moved.OpenFilesHereAsync(DockSourceSamples.Select(n => Path.Combine(dir, n)).ToList());
        await WaitForTabsAsync(moved, DockSourceSamples.Length);
        await WaitIdleAsync();
        await WaitIdleOfAsync(moved);
        var strip = _window.TabBarForTest;
        var bar = strip.GetGeometry()!;
        var scale = bar.Scale;
        var between = new PointD((bar.Slots[0].Center.X + bar.Slots[1].Center.X) / 2, bar.Slots[0].Center.Y); // insertion 1
        var nowhere = new PointD(bar.Bar.Left + (200 * scale), bar.Bar.Bottom + (300 * scale)); // the target's document view
        var hwnd = NativeWindows.Handle(moved);
        var pointer = nowhere;
        var ctrl = false;
        var released = true;
        var dock = moved.MoveDock;
        dock.Input = new WindowMoveDocking.MoveInput(() => pointer, () => ctrl, () => released);
        string Feedback() => string.Create(CultureInfo.InvariantCulture,
            $"{dock.Decision.Action} at {dock.Decision.Index}, marker {strip.InsertionMarkerSlotForTest}, placeholder \"{strip.DockPlaceholderForTest}\", hint \"{moved.TabBarForTest.DockHintForTest}\", opacity {NativeWindows.Opacity(hwnd):F2}");
        void MoveTo(PointD p)
        {
            pointer = p;
            dock.OnMessage(WindowMoveTracker.WmMoving, 0);
        }

        void BeginMove(long command)
        {
            dock.OnMessage(WindowMoveTracker.WmSysCommand, command);
            dock.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
        }

        try
        {
            Log($"windock: target {_window.TabsManager.Count} tabs, moved window {moved.TabsManager.Count} tabs, bar scale {scale}");

            // The empty part of the header row moves the window like the title bar; tabs and buttons do not.
            var menu = _window.MenuButton.PointToScreen(new System.Windows.Point(_window.MenuButton.ActualWidth / 2, _window.MenuButton.ActualHeight / 2));
            var emptyBar = new PointD(bar.Slots[^1].Right + (60 * scale), bar.Slots[0].Center.Y);
            Log($"windock drag area: empty part of the bar {_window.IsWindowDragAreaForTest(emptyBar)}, tab {_window.IsWindowDragAreaForTest(bar.Slots[0].Center)}, " +
                $"menu button {_window.IsWindowDragAreaForTest(new PointD(menu.X, menu.Y))}, document {_window.IsWindowDragAreaForTest(nowhere)}");

            // Title bar drag (SC_MOVE | HTCAPTION): nothing while the pointer is elsewhere; over the bar the marker with
            // "3 Tabs" at the pointer, the moved window translucent.
            BeginMove(0xF012);
            MoveTo(nowhere);
            var elsewhere = Feedback();
            var first = dock.MaxEvaluateMilliseconds;
            dock.ResetTimingForTest();
            MoveTo(between);
            await RenderFrameAsync();
            Log(string.Create(CultureInfo.InvariantCulture, $"windock move: mouse move {dock.IsMouseMove}; elsewhere: {elsewhere} (first evaluation {first:F1} ms); over the bar between tab 1 and 2: {Feedback()}"));
            CaptureWindowOf(_window, "40-windock-placeholder");

            // Ctrl held: no marker, opaque; released again: back.
            ctrl = true;
            dock.Refresh();
            var withCtrl = Feedback();
            ctrl = false;
            dock.Refresh();
            Log($"windock Ctrl: held {withCtrl}; released {Feedback()}");

            // Right of the last tab, then just below the bar (within the 12 DIP of a bar already hit), then beyond it.
            MoveTo(new PointD(bar.Slots[^1].Center.X + (20 * scale), between.Y));
            var atEnd = Feedback();
            MoveTo(new PointD(between.X, bar.Bar.Bottom + (10 * scale)));
            var below10 = Feedback();
            MoveTo(new PointD(between.X, bar.Bar.Bottom + (14 * scale)));
            var below14 = Feedback();
            MoveTo(new PointD(between.X, bar.Bar.Bottom + (10 * scale)));
            Log($"windock edges: end {atEnd}; 10 DIP below {below10}; 14 DIP below {below14}; back to 10 DIP below {Feedback()}");

            // A document of the moved window being saved: no marker, the hint, opaque.
            var busy = moved.TabsManager.Tabs[1].Session!;
            busy.IsSaving = true;
            MoveTo(between);
            await RenderFrameAsync();
            Log($"windock busy: {Feedback()}");
            CaptureWindowOf(moved, "41-windock-busy");
            busy.IsSaving = false;
            MoveTo(between);

            // Esc: the loop ends with the button still down: nothing docks, every marker disappears.
            released = false;
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            released = true;
            Log($"windock Esc: result {dock.LastResult.Action}, {Feedback()}, target tabs {_window.TabsManager.Count}, moved tabs {moved.TabsManager.Count}");

            // Resizing at an edge and moving with the keyboard never dock, even with the pointer over the bar.
            BeginMove(0xF001);
            dock.OnMessage(WindowMoveTracker.WmSizing, 0);
            MoveTo(between);
            var resize = Feedback();
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            var resizeResult = dock.LastResult.Action;
            BeginMove(0xF010);
            MoveTo(between);
            var keyboard = Feedback();
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            Log($"windock resize: {resize}, result {resizeResult}; keyboard move: {keyboard}, result {dock.LastResult.Action}");

            // Released with Ctrl over the bar: no dock.
            BeginMove(0xF012);
            MoveTo(nowhere);
            MoveTo(between);
            ctrl = true;
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            ctrl = false;
            Log($"windock release with Ctrl: result {dock.LastResult.Action}, {Feedback()}, target tabs {_window.TabsManager.Count}, moved tabs {moved.TabsManager.Count}, " +
                $"slowest evaluation {dock.MaxEvaluateMilliseconds:F1} ms");

            // A window shown only during the move (like the shell's snap bar) over the bar does not cover it; the same
            // window already there when the move began does.
            BeginMove(0xF012);
            MoveTo(nowhere);
            var overlay = ShowCover(new RectD(between.X - (100 * scale), bar.Bar.Top - (20 * scale), 300 * scale, 100 * scale));
            MoveTo(between);
            var duringMove = Feedback();
            ctrl = true;
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            ctrl = false;
            BeginMove(0xF012);
            MoveTo(nowhere);
            MoveTo(between);
            var beforeMove = Feedback();
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            var coveredResult = dock.LastResult.Action;
            overlay.Close();
            Log($"windock covers: window shown during the move: {duringMove}; window there before: {beforeMove}, result {coveredResult}");

            // An overlay of this app exactly over the target (Visual Studio's XAML diagnostics layer: owned, layered,
            // non-activating, already there when the move begins) never covers its bar (decision 98).
            var layer = ShowDiagnosticsLayer(_window);
            BeginMove(0xF012);
            MoveTo(nowhere);
            MoveTo(between);
            var underLayer = Feedback();
            ctrl = true;
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            ctrl = false;
            layer.Close();
            Log($"windock diagnostics layer over the target: {underLayer}");

            // A click on the title bar lying over the bar never docks; moved a few pixels, it does.
            pointer = between;
            BeginMove(0xF012);
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            var click = dock.LastResult.Action;
            BeginMove(0xF012);
            MoveTo(new PointD(between.X + (2 * scale), between.Y));
            var trembling = Feedback();
            MoveTo(new PointD(between.X + (10 * scale), between.Y));
            var movedAlong = Feedback();
            ctrl = true;
            dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            ctrl = false;
            Log($"windock click over the bar: result {click}; 2 DIP: {trembling}; 10 DIP along the bar: {movedAlong}; tabs {_window.TabsManager.Count}/{moved.TabsManager.Count}");

            await DockAllTabsAsync(moved, dock, between, nowhere, p => pointer = p);
        }
        finally
        {
            dock.Input = WindowMoveDocking.MoveInput.Native;
            if (moved.IsVisible)
            {
                moved.DiscardAllTabsForTest();
                moved.Close();
            }

            _window.DiscardAllTabsForTest();
            await RenderFrameAsync();
        }
    }

    /// <summary>A plain topmost window of another kind over <paramref name="screen"/> (physical pixels): a foreign cover.</summary>
    private static System.Windows.Window ShowCover(RectD screen)
    {
        var cover = new System.Windows.Window
        {
            WindowStyle = System.Windows.WindowStyle.None,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            ShowActivated = false,
            ShowInTaskbar = false,
            Topmost = true,
            WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
            Width = 100,
            Height = 100,
            Background = System.Windows.Media.Brushes.Gray,
        };
        cover.Show();
        NativeWindows.SetBounds(NativeWindows.Handle(cover), screen);
        return cover;
    }

    /// <summary>
    /// A transparent window like the layer Visual Studio's XAML diagnostics puts over every window of a debugged app:
    /// owned by <paramref name="owner"/> (so right above it in z order), exactly its frame, layered and non-activating.
    /// </summary>
    private static System.Windows.Window ShowDiagnosticsLayer(MainWindow owner)
    {
        var layer = new System.Windows.Window
        {
            WindowStyle = System.Windows.WindowStyle.None,
            AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent,
            ResizeMode = System.Windows.ResizeMode.NoResize,
            ShowActivated = false,
            ShowInTaskbar = false,
            Owner = owner,
            WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
            Left = owner.Left,
            Top = owner.Top,
            Width = 100,
            Height = 100,
        };
        layer.Show();
        var hwnd = NativeWindows.Handle(layer);
        NativeWindows.AddNoActivateForTest(hwnd);
        if (NativeWindows.FrameBounds(owner) is { } frame)
        {
            NativeWindows.SetBounds(hwnd, frame);
        }

        return layer;
    }

    /// <summary>
    /// J5.5.3: released over the bar, all three tabs move into the target as one block at the marker, the active one stays
    /// active, state and undo survive, the view of a narrower window is restored in page coordinates, the moved window is
    /// gone. Then a target closed between release and take-over: nothing moves, nothing is lost.
    /// </summary>
    private async Task DockAllTabsAsync(MainWindow moved, WindowMoveDocking dock, PointD between, PointD nowhere, Action<PointD> setPointer)
    {
        string Names(MainWindow w) => string.Join(",", w.TabsManager.Tabs.Select(t => Path.GetFileNameWithoutExtension(t.DisplayName)));
        var hwnd = NativeWindows.Handle(moved);

        // State in the moved window, narrower than the target: a rotated page (dirty, undo), zoom and position, another tab active.
        moved.Width = _window.ActualWidth - 250;
        moved.UpdateLayout();
        var tabs = moved.TabsManager;
        var sample = tabs.Tabs[0];
        tabs.Activate(sample);
        await WaitIdleOfAsync(moved);
        var session = sample.Session!;
        session.Model.Rotate(FirstPage, 90);
        moved.Canvas.SetZoom(1.25);
        moved.Canvas.GoToPage(7);
        moved.Canvas.SetHorizontalOffset(300); // far enough right that the wider target can put the same point at its top center
        await WaitIdleOfAsync(moved);
        var anchorBefore = moved.Canvas.TopCenterAnchorForTest;
        var active = tabs.Tabs[1];
        tabs.Activate(active);
        await WaitIdleOfAsync(moved);
        var sessions = tabs.Sessions.ToList();
        var activeSession = active.Session;

        // Release over the bar between the target's two tabs.
        dock.OnMessage(WindowMoveTracker.WmSysCommand, 0xF012);
        dock.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
        setPointer(nowhere);
        dock.OnMessage(WindowMoveTracker.WmMoving, 0);
        setPointer(between);
        dock.OnMessage(WindowMoveTracker.WmMoving, 0);
        dock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
        var opacityAfterRelease = NativeWindows.Opacity(hwnd);
        await RenderFrameAsync();
        await RenderFrameAsync();
        await WaitIdleAsync();
        var target = _window.TabsManager;
        Log(string.Create(CultureInfo.InvariantCulture,
            $"windock dock: result {dock.LastResult.Action} at {dock.LastResult.Index}, transfer {dock.LastTransfer?.Outcome} ({dock.LastTransfer?.Count} tabs) in {MainWindow.LastDockMilliseconds:F0} ms, " +
            $"translucent until gone {opacityAfterRelease:F2}, target tabs {Names(_window)}, active \"{target.ActiveTab?.DisplayName}\" (was \"{active.DisplayName}\"), " +
            $"same sessions {sessions.All(s => target.Sessions.Contains(s))}, disposed {sessions.Count(s => s.IsDisposed)}, moved window gone {!moved.IsVisible}, windows {WindowCount()}, " +
            $"marker {_window.TabBarForTest.InsertionMarkerSlotForTest}, placeholder \"{_window.TabBarForTest.DockPlaceholderForTest}\""));
        CaptureWindowOf(_window, "42-windock-docked");

        // The tab left in the narrower window: dirty, undo, zoom, and the same document point at the top center.
        target.Activate(target.FindTab(session));
        await WaitIdleAsync();
        var anchorAfter = Canvas.TopCenterAnchorForTest;
        var sameAnchor = anchorBefore is { } a && anchorAfter is { } b && a.Page == b.Page
            && Math.Abs(a.PagePoint.X - b.PagePoint.X) < 1 && Math.Abs(a.PagePoint.Y - b.PagePoint.Y) < 1;
        var undo = session.Model.UndoDescription;
        var undone = session.Model.Undo() && session.Model[0].Rotation == 0;
        session.Model.Redo();
        await _window.SearchForTestAsync("Testdokument");
        var hits = Canvas.SearchHitCount;
        _window.CloseSearchForTest();
        Log(string.Create(CultureInfo.InvariantCulture,
            $"windock state: dirty {session.IsDirty}, undo \"{undo}\" works {undone}, zoom {Canvas.Zoom:P0}, page {Canvas.CurrentPage + 1}, " +
            $"anchor before {anchorBefore?.Page}/{anchorBefore?.PagePoint.X:F0}/{anchorBefore?.PagePoint.Y:F0} after {anchorAfter?.Page}/{anchorAfter?.PagePoint.X:F0}/{anchorAfter?.PagePoint.Y:F0} same {sameAnchor}, " +
            $"viewport {Canvas.ViewportWidth:F0} (was narrower), search hits {hits}, active session moved {ReferenceEquals(target.FindTab(activeSession!)?.Session, activeSession)}"));
        session.Model.MarkSaved();

        // The target closes between release and take-over: nothing moves, the window stays opaque with its tab.
        var dir = Path.GetDirectoryName(_firstPdf!)!;
        var single = _window.OpenNewWindow();
        await single.OpenFilesHereAsync(new[] { Path.Combine(dir, "form.pdf") });
        await WaitForTabsAsync(single, 1);
        var closing = _window.OpenNewWindow();
        closing.Top = _window.Top + 1500;
        await closing.OpenFilesHereAsync(new[] { Path.Combine(dir, "notext.pdf") });
        await WaitForTabsAsync(closing, 1);
        await RenderFrameAsync();
        var singleDock = single.MoveDock;
        var closingBar = closing.TabBarForTest.GetGeometry()!;
        var p = nowhere;
        singleDock.Input = new WindowMoveDocking.MoveInput(() => p, () => false, () => true);
        try
        {
            singleDock.OnMessage(WindowMoveTracker.WmSysCommand, 0xF012);
            singleDock.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
            singleDock.OnMessage(WindowMoveTracker.WmMoving, 0);
            p = closingBar.Slots[0].Center;
            singleDock.OnMessage(WindowMoveTracker.WmMoving, 0);
            var placeholder = closing.TabBarForTest.DockPlaceholderForTest;
            singleDock.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
            closing.DiscardAllTabsForTest();
            closing.Close(); // before the take-over runs
            await RenderFrameAsync();
            await RenderFrameAsync();
            Log(string.Create(CultureInfo.InvariantCulture,
                $"windock target closed meanwhile: placeholder of one tab \"{placeholder}\", result {singleDock.LastResult.Action}, transfer {singleDock.LastTransfer?.Outcome}, " +
                $"tabs still here {Names(single)}, window stays {single.IsVisible}, opacity {NativeWindows.Opacity(NativeWindows.Handle(single)):F2}, disposed {single.TabsManager.Sessions.Count(s => s.IsDisposed)}"));
        }
        finally
        {
            singleDock.Input = WindowMoveDocking.MoveInput.Native;
            single.DiscardAllTabsForTest();
            single.Close();
            await RenderFrameAsync();
        }
    }
}
