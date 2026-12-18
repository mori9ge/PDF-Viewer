using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Tabs;

/// <summary>
/// One gesture on a tab (decisions 84, 85), from the left button going down on it until it is released, Esc is pressed
/// or the mouse capture is lost. The decisions come from the <see cref="TabDragController"/> (Core); this class feeds it
/// the pointer, the bar's geometry and the windows under the pointer, and carries them out:
/// <list type="bullet">
/// <item>Reordering: the <see cref="TabStrip"/> shows it; release moves the tab once.</item>
/// <item>Torn off: a new window of the source window's size takes the tab's session (or, for the only tab of a window,
/// that window itself is dragged, restored first if it was maximized) and follows the pointer with the grabbed point of
/// the tab under it, moved in physical pixels with <c>SetWindowPos</c>. The source bar keeps the mouse capture, so
/// every move arrives here wherever the pointer is.</item>
/// <item>Over the bar of a window of the app (the source window included), that bar shows an insertion marker; release
/// moves the session there and the window that carried it closes if it is empty. Released anywhere else, the new window
/// stays and is activated. Esc puts the tab back to its place in the source window (or the moved window back where it
/// was, maximized again if it was).</item>
/// </list>
/// Real gestures read the cursor with <c>GetCursorPos</c>; the scripted UI test drives the same code with synthetic
/// positions (<see cref="IsSynthetic"/>: no mouse capture, no keyboard hook, no activation).
/// </summary>
internal sealed class TabDragOperation
{
    /// <summary>Scroll interval while the pointer rests at the end of a scrolling bar (ms).</summary>
    private const int EdgeScrollIntervalMilliseconds = 40;

    private readonly TabStrip _strip;
    private readonly TabDragController _controller = new();
    private MainWindow? _sourceWindow;
    private DocumentSession? _session;
    private MainWindow? _draggedWindow;
    private PointD _anchor;
    private object? _originalPlacement;
    private RectD? _originalBounds;
    private bool _wasMaximized;
    private TabStrip? _markerStrip;
    private DispatcherTimer? _edgeTimer;
    private PointD _pointer;
    private bool _captured;
    private bool _escapeHooked;
    private bool _releasingCapture;
    private bool _hintShown;

    private TabDragOperation(TabStrip strip, DocumentTab<DocumentSession> tab, bool synthetic)
    {
        _strip = strip;
        Tab = tab;
        IsSynthetic = synthetic;
    }

    /// <summary>Windows that carry a tab stay reachable on a screen; the UI test drags them far outside every screen.</summary>
    internal static bool KeepWindowsOnScreen { get; set; } = true;

    /// <summary>The pressed tab (in its source window).</summary>
    public DocumentTab<DocumentSession> Tab { get; }

    /// <summary>Driven by the UI test (no mouse capture, no keyboard hook, no activation).</summary>
    public bool IsSynthetic { get; }

    /// <summary>The decisions (UI test reads state, target and offsets).</summary>
    public TabDragController Controller => _controller;

    /// <summary>The button is down on the tab and the gesture was not canceled.</summary>
    public bool IsActive => _controller.IsActive;

    /// <summary>The press became a drag.</summary>
    public bool IsDragging => _controller.IsDragging;

    /// <summary>Torn off: the window that follows the pointer (a new one, or the source window for its only tab).</summary>
    public MainWindow? DraggedWindow => _draggedWindow;

    /// <summary>The window the gesture started in.</summary>
    public MainWindow? SourceWindow => _sourceWindow;

    /// <summary>What the last release or Esc did (UI test).</summary>
    public TabDragResult LastResult { get; private set; } = TabDragResult.Nothing;

    /// <summary>Time to create and show the torn-off window (UI test, README).</summary>
    public double TearOffMilliseconds { get; private set; }

    /// <summary>The left button went down on <paramref name="tab"/> at <paramref name="pointer"/> (screen pixels).</summary>
    public static TabDragOperation Start(TabStrip strip, DocumentTab<DocumentSession> tab, PointD pointer, bool synthetic)
    {
        var operation = new TabDragOperation(strip, tab, synthetic)
        {
            _pointer = pointer,
            _sourceWindow = Window.GetWindow(strip) as MainWindow,
            _session = tab.Session,
        };
        var index = strip.IndexOf(tab);
        if (strip.GetGeometry() is { } bar && index >= 0 && !double.IsNaN(pointer.X))
        {
            var canDetach = operation._sourceWindow?.CanDetachTab(tab) == true;
            operation._controller.Press(pointer, index, bar, SystemParameters.MinimumHorizontalDragDistance, canDetach, operation._sourceWindow);
        }

        return operation;
    }

    /// <summary>The pointer moved (screen pixels).</summary>
    public void Move(PointD pointer)
    {
        _pointer = pointer;
        if (!IsActive)
        {
            return;
        }

        var before = _controller.State;
        TabBarGeometry? bar = null;
        var scrolled = false;
        if (before is TabDragState.Pressed or TabDragState.Reordering)
        {
            // Scroll first, then read the geometry: the dragged tab stays exactly under the pointer while the bar moves.
            scrolled = before == TabDragState.Reordering && _strip.ScrollAtEdge(pointer);
            bar = _strip.GetGeometry();
            if (bar is null || _strip.IndexOf(Tab) != _controller.SourceIndex)
            {
                Cancel(); // the tab was closed or moved by something else meanwhile
                return;
            }
        }
        else if (before == TabDragState.Merging && _markerStrip is { } target)
        {
            scrolled = target.ScrollAtEdge(pointer); // a crowded target bar scrolls along under the marker
        }

        var state = _controller.Move(pointer, bar, () => MainWindow.TabDropWindowsAt(pointer));
        if (before == TabDragState.Pressed && state != TabDragState.Pressed && state != TabDragState.Cancelled)
        {
            BeginDragging();
        }

        switch (state)
        {
            case TabDragState.Reordering:
                _strip.ShowReorder(Tab, _controller.SourceIndex, _controller.TargetIndex, _controller.DragOffset / bar!.Scale);
                ShowDetachHint();
                KeepEdgeScrolling(scrolled);
                break;

            case TabDragState.Detached or TabDragState.Merging:
                if (before is TabDragState.Pressed or TabDragState.Reordering && !BeginDetached())
                {
                    Cancel();
                    return;
                }

                FollowPointer(pointer);
                ShowInsertionMarker();
                KeepEdgeScrolling(scrolled);
                break;
        }
    }

    /// <summary>The left button went up.</summary>
    public void Release()
    {
        if (_controller.State == TabDragState.Idle)
        {
            return;
        }

        if (_controller.State == TabDragState.Cancelled)
        {
            _controller.Release(); // the button going up after Esc: the gesture just ends
            EndGesture();
            return;
        }

        var wasReordering = _controller.State == TabDragState.Reordering;
        var offset = _controller.DragOffset / (_strip.GetGeometry()?.Scale ?? 1);
        var source = _controller.SourceIndex;
        var result = _controller.Release();
        LastResult = result;
        EndGesture();
        HideInsertionMarker();
        switch (result.Outcome)
        {
            case TabDragOutcome.Reordered:
                _strip.CommitReorder(Tab, source, result.Index, offset);
                break;
            case TabDragOutcome.Detached:
                FinishDetached();
                break;
            case TabDragOutcome.Merged:
                Merge(result.TargetWindow as MainWindow, result.Index);
                break;
            default:
                if (wasReordering)
                {
                    _strip.RevertReorder(); // dropped at its own place: it settles into its slot
                }

                break;
        }
    }

    /// <summary>Esc: the tab goes back to its place in the source window (a moved window back where it was); the rest of the gesture is ignored.</summary>
    public void Cancel()
    {
        if (!IsActive)
        {
            return;
        }

        var state = _controller.State;
        LastResult = _controller.Cancel();
        EndGesture();
        HideInsertionMarker();
        if (state == TabDragState.Reordering)
        {
            _strip.RevertReorder();
        }
        else if (state is TabDragState.Detached or TabDragState.Merging)
        {
            ReturnToSource();
        }
    }

    /// <summary>The mouse capture was taken away (Alt+Tab, a dialog): like releasing the button where the pointer is.</summary>
    public void OnCaptureLost()
    {
        if (!_releasingCapture && _captured)
        {
            _captured = false;
            Release();
        }
    }

    // ---------------------------------------------------------------- torn off

    /// <summary>The tab was just torn off: a new window takes it (or the source window itself is dragged).</summary>
    private bool BeginDetached()
    {
        _strip.ClearReorder();
        if (_sourceWindow is not { } source || _session is null)
        {
            return false;
        }

        if (_controller.IsWindowMove)
        {
            var hwnd = NativeWindows.Handle(source);
            _originalPlacement = NativeWindows.GetPlacement(hwnd);
            _originalBounds = NativeWindows.OuterBounds(hwnd);
            _wasMaximized = source.WindowState == WindowState.Maximized;
            if (_wasMaximized)
            {
                source.WindowState = WindowState.Normal; // dragged at its restored size, as in Chrome
                source.UpdateLayout();
            }

            _draggedWindow = source;
            _anchor = ExactAnchor(source);
            return true;
        }

        var sw = Stopwatch.StartNew();
        var estimate = EstimatedAnchor();
        var window = source.TearOffTab(Tab, w =>
        {
            _draggedWindow = w;
            _anchor = estimate;
            FollowPointer(_pointer); // in place before it becomes visible: no flash elsewhere
        });
        if (window is null)
        {
            _draggedWindow = null;
            return false;
        }

        _draggedWindow = window;
        _controller.SetDraggedWindow(window);
        _anchor = ExactAnchor(window);
        NativeWindows.BringToTop(NativeWindows.Handle(window));
        TearOffMilliseconds = sw.Elapsed.TotalMilliseconds;
        AppLog.Info(LogCategory.Document, FormattableString.Invariant($"tabs: \"{Tab.DisplayName}\" torn off into a new window in {TearOffMilliseconds:F0} ms"));
        return true;
    }

    /// <summary>
    /// Before the new window is laid out: its tab bar sits where the source window's bar sits (same layout above it), the
    /// tab first in it; the grabbed point keeps its place on the tab.
    /// </summary>
    private PointD EstimatedAnchor()
    {
        var hwnd = _sourceWindow is null ? IntPtr.Zero : NativeWindows.Handle(_sourceWindow);
        if (NativeWindows.OuterBounds(hwnd) is not { } outer || _strip.GetGeometry() is not { } bar)
        {
            return new PointD(_controller.GrabOffset.X / _controller.SourceScale, _controller.GrabOffset.Y / _controller.SourceScale);
        }

        var scale = bar.Scale;
        return new PointD(
            (bar.Bar.Left - outer.Left + _controller.GrabOffset.X) / scale,
            (bar.Bar.Top - outer.Top + _controller.GrabOffset.Y) / scale);
    }

    /// <summary>
    /// The grabbed point relative to the window's top left (DIP of the window): the tab's slot in the window's bar plus the
    /// grab offset, horizontally at the same relative position on the tab (its width may differ from the source bar's).
    /// </summary>
    private PointD ExactAnchor(MainWindow window)
    {
        var hwnd = NativeWindows.Handle(window);
        var index = _session is null ? -1 : window.TabBar.Tabs.ToList().FindIndex(t => ReferenceEquals(t.Session, _session));
        if (NativeWindows.OuterBounds(hwnd) is not { } outer || window.TabBar.GetGeometry() is not { } bar || index < 0 || index >= bar.Count)
        {
            return EstimatedAnchor();
        }

        var slot = bar.Slots[index];
        var grabX = TabWindowPlacement.ScaleGrab(_controller.GrabOffset.X, _controller.GrabbedTabWidth, slot.Width);
        var grabY = _controller.GrabOffset.Y / _controller.SourceScale * bar.Scale;
        return new PointD((slot.Left - outer.Left + grabX) / bar.Scale, (slot.Top - outer.Top + grabY) / bar.Scale);
    }

    /// <summary>
    /// The dragged window follows the pointer, placed in physical pixels with its own current scale. Crossing onto a
    /// monitor with another scaling, Windows rescales the window (WM_DPICHANGED) while it is moved: it is placed once more
    /// with the new scale, so the grabbed point stays under the pointer.
    /// </summary>
    private void FollowPointer(PointD pointer)
    {
        if (_draggedWindow is not { } window || double.IsNaN(pointer.X))
        {
            return;
        }

        var hwnd = NativeWindows.Handle(window);
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var scale = NativeWindows.DpiScale(hwnd);
            var topLeft = TabWindowPlacement.UnderPointer(pointer, _anchor, scale);
            if (KeepWindowsOnScreen)
            {
                topLeft = TabWindowPlacement.KeepTitleBarOnScreen(topLeft, NativeWindows.WorkAreaAt(pointer));
            }

            NativeWindows.MoveTo(hwnd, topLeft.X, topLeft.Y);
            if (Math.Abs(NativeWindows.DpiScale(hwnd) - scale) < 0.001)
            {
                break;
            }
        }
    }

    /// <summary>Released outside every bar: the window stays there (inside the visible area) and becomes the active window.</summary>
    private void FinishDetached()
    {
        if (_draggedWindow is not { } window)
        {
            return;
        }

        var hwnd = NativeWindows.Handle(window);
        if (KeepWindowsOnScreen && NativeWindows.FrameBounds(hwnd) is { } frame && NativeWindows.OuterBounds(hwnd) is { } outer)
        {
            var scale = NativeWindows.DpiScale(hwnd);
            var kept = TabWindowPlacement.KeepVisible(frame, NativeWindows.WorkAreaAt(_pointer), TabWindowPlacement.MinVisible * scale);
            if (kept != frame)
            {
                NativeWindows.MoveTo(hwnd, outer.Left + (kept.Left - frame.Left), outer.Top + (kept.Top - frame.Top));
            }
        }

        window.ShowAdoptedSearchPopup();
        if (!IsSynthetic)
        {
            window.Activate();
        }
    }

    /// <summary>
    /// Released over a bar: the session moves into that window at the marker; the window that carried it closes if empty.
    /// The dragged window carries only this tab (torn off, or a window's only tab), so this is the same move as docking a
    /// whole window by its title bar (<see cref="MainWindow.MoveAllTabsTo"/>, decision 88): one implementation for both.
    /// </summary>
    private void Merge(MainWindow? target, int index)
    {
        if (target is null || _draggedWindow is not { } dragged || _session is not { } session || ReferenceEquals(target, dragged))
        {
            return;
        }

        if (dragged.TabsManager.Count == 1 && ReferenceEquals(dragged.TabsManager.Tabs[0].Session, session))
        {
            dragged.MoveAllTabsTo(target, index, activate: !IsSynthetic);
            return;
        }

        if (dragged.ReleaseTab(session) is not { } released)
        {
            return;
        }

        target.AcceptTab(released, index);
        dragged.CloseAfterLastTabLeft();
        AppLog.Info(LogCategory.Document, $"tabs: \"{session.DisplayName}\" moved into another window at {index}");
        if (!IsSynthetic)
        {
            target.Activate();
        }
    }

    /// <summary>Esc while torn off: back to the original place.</summary>
    private void ReturnToSource()
    {
        if (_draggedWindow is not { } dragged)
        {
            return;
        }

        if (_controller.IsWindowMove)
        {
            var hwnd = NativeWindows.Handle(dragged);
            if (_wasMaximized)
            {
                NativeWindows.SetPlacement(hwnd, _originalPlacement); // maximized again on its monitor, with its normal bounds
            }
            else if (_originalBounds is { } bounds)
            {
                // Exactly where it was; a second time if the way back crossed monitors and Windows rescaled it meanwhile.
                var scale = NativeWindows.DpiScale(hwnd);
                NativeWindows.SetBounds(hwnd, bounds);
                if (Math.Abs(NativeWindows.DpiScale(hwnd) - scale) > 0.001)
                {
                    NativeWindows.SetBounds(hwnd, bounds);
                }
            }

            return;
        }

        if (_sourceWindow is { } source && _session is { } session && !ReferenceEquals(source, dragged) && dragged.ReleaseTab(session) is { } released)
        {
            source.AcceptTab(released, _controller.SourceIndex);
            dragged.CloseAfterLastTabLeft();
        }
    }

    /// <summary>The bar under the pointer shows where the tab would go; any other bar hides its marker.</summary>
    private void ShowInsertionMarker()
    {
        var strip = _controller.State == TabDragState.Merging && _controller.TargetWindow is MainWindow target ? target.TabBar : null;
        if (!ReferenceEquals(strip, _markerStrip))
        {
            _markerStrip?.HideTabInsertionMarker();
            _markerStrip = strip;
        }

        strip?.ShowTabInsertionMarker(_controller.TargetIndex);
    }

    private void HideInsertionMarker()
    {
        _markerStrip?.HideTabInsertionMarker();
        _markerStrip = null;
    }

    /// <summary>A tab that may not leave its window was pulled out: the status bar says why, once per gesture.</summary>
    private void ShowDetachHint()
    {
        if (_controller.DetachBlocked && !_hintShown && _sourceWindow is { } window)
        {
            _hintShown = true;
            window.ShowStatus(MainWindow.DetachBlockedMessage(Tab));
        }
    }

    // ---------------------------------------------------------------- gesture resources

    private void BeginDragging()
    {
        if (IsSynthetic)
        {
            return;
        }

        _captured = _strip.CaptureMouse();
        InputManager.Current.PreProcessInput += OnPreProcessInput;
        _escapeHooked = true;
    }

    /// <summary>Releases the capture, the keyboard hook and the edge timer (every way a gesture ends goes through here).</summary>
    private void EndGesture()
    {
        _edgeTimer?.Stop();
        if (_escapeHooked)
        {
            InputManager.Current.PreProcessInput -= OnPreProcessInput;
            _escapeHooked = false;
        }

        if (_captured)
        {
            _captured = false;
            _releasingCapture = true;
            try
            {
                if (_strip.IsMouseCaptured)
                {
                    _strip.ReleaseMouseCapture();
                }
            }
            finally
            {
                _releasingCapture = false;
            }
        }
    }

    /// <summary>Esc during a drag cancels it before any other handler sees the key (the search popup would close instead).</summary>
    private void OnPreProcessInput(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is KeyEventArgs { Key: Key.Escape } key && key.RoutedEvent == Keyboard.PreviewKeyDownEvent && IsDragging)
        {
            e.Cancel();
            Cancel();
        }
    }

    /// <summary>At the end of a scrolling bar the bar keeps scrolling while the pointer rests there.</summary>
    private void KeepEdgeScrolling(bool scrolled)
    {
        if (!scrolled || IsSynthetic)
        {
            _edgeTimer?.Stop();
            return;
        }

        if (_edgeTimer is null)
        {
            _edgeTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(EdgeScrollIntervalMilliseconds) };
            _edgeTimer.Tick += (_, _) =>
            {
                if (_controller.State is TabDragState.Reordering or TabDragState.Merging)
                {
                    Move(_pointer); // scrolls one more step and updates the target under the resting pointer
                }
                else
                {
                    _edgeTimer.Stop();
                }
            };
        }

        _edgeTimer.Start();
    }
}
