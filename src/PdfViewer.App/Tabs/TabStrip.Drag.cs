using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App.Tabs;

/// <summary>
/// Dragging tabs in the bar (decision 84), Chrome-like: after the system drag distance the pressed tab follows the
/// pointer horizontally (clamped to the bar), the other tabs slide aside animated, releasing puts the tab at its new
/// place, Esc lets everything slide back. The decisions come from <see cref="TabDragController"/> (Core) through one
/// <see cref="TabDragOperation"/> per gesture; this partial feeds it the input and the bar's geometry in screen pixels
/// and shows what it decides. The order of the window's tabs changes only once, on release.
/// </summary>
internal sealed partial class TabStrip
{
    /// <summary>How long the other tabs take to slide aside, and the dropped tab to settle (ms).</summary>
    private const double SlideMilliseconds = 150;

    /// <summary>Near the left or right end of a scrolling bar (DIP), the bar scrolls along while dragging.</summary>
    private const double EdgeScrollZone = 24;

    /// <summary>Scroll step per mouse move or timer tick while dragging at an edge (DIP).</summary>
    private const double EdgeScrollStep = 10;

    private static readonly QuadraticEase SlideEasing = CreateEasing();

    private TabDragOperation? _drag;
    private TabHeader? _draggedHeader;

    /// <summary>The gesture of the last press (UI test, the window: whether a tab is being dragged).</summary>
    internal TabDragOperation? Drag => _drag;

    /// <summary>A tab is being dragged (the press became a drag and has not ended).</summary>
    internal bool IsDraggingTab => _drag is { IsDragging: true };

    private void InitializeDragging()
    {
        PreviewMouseMove += OnDragMouseMove;
        PreviewMouseLeftButtonUp += OnDragMouseUp;
        LostMouseCapture += (_, _) => _drag?.OnCaptureLost();
    }

    // ---------------------------------------------------------------- input

    /// <summary>The left button went down on a tab header (not on its close button); the tab was activated already.</summary>
    private void OnHeaderPressed(DocumentTab<DocumentSession> tab)
    {
        if (_drag is { IsActive: true })
        {
            return;
        }

        _drag = TabDragOperation.Start(this, tab, NativeWindows.CursorPosition(), synthetic: false);
    }

    private void OnDragMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag is not { IsActive: true } drag || drag.IsSynthetic)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            drag.Release(); // the button went up where we did not see it
            return;
        }

        drag.Move(NativeWindows.CursorPosition());
    }

    private void OnDragMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag is { IsActive: true, IsSynthetic: false } drag)
        {
            e.Handled = drag.IsDragging;
            drag.Release();
        }
    }

    // ---------------------------------------------------------------- geometry (screen pixels)

    /// <summary>
    /// The bar as the drag controller sees it: window frame, bar and one slot per tab in physical screen pixels (WPF's
    /// <c>PointToScreen</c> returns device pixels of the window's monitor), scrolled like the bar. Null while the bar is not
    /// shown in a window.
    /// </summary>
    internal TabBarGeometry? GetGeometry()
    {
        if (PresentationSource.FromVisual(this) is null || Window.GetWindow(this) is not { } window)
        {
            return null;
        }

        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var topLeft = PointToScreen(new Point(0, 0));
        var bar = new RectD(topLeft.X, topLeft.Y, ActualWidth * scale, ActualHeight * scale);
        var origin = _panel.PointToScreen(new Point(0, 0));
        var pitch = _tabWidth * scale;
        var slots = new RectD[_tabs.Count];
        for (var i = 0; i < slots.Length; i++)
        {
            slots[i] = new RectD(origin.X + (i * pitch), bar.Top, pitch, bar.Height);
        }

        var frame = NativeWindows.FrameBounds(window) ?? bar;
        return new TabBarGeometry(frame, bar, slots, scale);
    }

    /// <summary>Scrolls a scrolling bar when the pointer is near its left or right end. True if it scrolled.</summary>
    internal bool ScrollAtEdge(PointD pointer)
    {
        if (!_overflow || PresentationSource.FromVisual(_scroller) is null)
        {
            return false;
        }

        var x = _scroller.PointFromScreen(new Point(pointer.X, pointer.Y)).X;
        var before = _scroller.HorizontalOffset;
        if (x < EdgeScrollZone)
        {
            _scroller.ScrollToHorizontalOffset(before - EdgeScrollStep);
        }
        else if (x > _scroller.ViewportWidth - EdgeScrollZone)
        {
            _scroller.ScrollToHorizontalOffset(before + EdgeScrollStep);
        }

        _scroller.UpdateLayout();
        return Math.Abs(_scroller.HorizontalOffset - before) > 0.01;
    }

    // ---------------------------------------------------------------- visuals while reordering

    /// <summary>
    /// The dragged tab (still at <paramref name="sourceIndex"/> in the window's order) is drawn <paramref name="offset"/> DIP
    /// from its slot, above its neighbors; the tabs between its slot and <paramref name="targetIndex"/> slide one slot
    /// towards the gap, all others back to their slots.
    /// </summary>
    internal void ShowReorder(DocumentTab<DocumentSession> tab, int sourceIndex, int targetIndex, double offset)
    {
        if (!_headers.TryGetValue(tab, out var dragged))
        {
            return;
        }

        if (_draggedHeader != dragged)
        {
            _draggedHeader = dragged;
            Panel.SetZIndex(dragged, 1);
        }

        SetShift(dragged, offset, animate: false);
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (i == sourceIndex || !_headers.TryGetValue(_tabs[i], out var header))
            {
                continue;
            }

            var shift = sourceIndex < targetIndex && i > sourceIndex && i <= targetIndex ? -_tabWidth
                : targetIndex < sourceIndex && i >= targetIndex && i < sourceIndex ? _tabWidth
                : 0;
            SetShift(header, shift, animate: true);
        }
    }

    /// <summary>
    /// Released at another place: the window's order changes (<see cref="MoveRequested"/>, which rebuilds the bar), the
    /// others are at their new slots already (no jump), and the dropped tab settles from where it was drawn into its new
    /// slot.
    /// </summary>
    internal void CommitReorder(DocumentTab<DocumentSession> tab, int sourceIndex, int targetIndex, double offset)
    {
        var drawnAt = (sourceIndex * _tabWidth) + offset;
        MoveRequested?.Invoke(this, new TabMoveEventArgs(tab, targetIndex));
        foreach (var header in _headers.Values)
        {
            SetShift(header, 0, animate: false);
        }

        if (_headers.TryGetValue(tab, out var dragged))
        {
            var index = IndexOf(tab);
            SetShift(dragged, drawnAt - (Math.Max(0, index) * _tabWidth), animate: false);
            SetShift(dragged, 0, animate: true);
        }

        EndReorderVisual();
    }

    /// <summary>Esc, or released at its own place: every tab slides back to its slot.</summary>
    internal void RevertReorder()
    {
        foreach (var header in _headers.Values)
        {
            SetShift(header, 0, animate: true);
        }

        EndReorderVisual();
    }

    /// <summary>The tab left the bar (torn off): the others close the gap at once, nothing stays displaced.</summary>
    internal void ClearReorder()
    {
        foreach (var header in _headers.Values)
        {
            SetShift(header, 0, animate: false);
        }

        EndReorderVisual();
    }

    private void EndReorderVisual()
    {
        if (_draggedHeader is { } header)
        {
            Panel.SetZIndex(header, 0);
            _draggedHeader = null;
        }
    }

    private static void SetShift(TabHeader header, double value, bool animate)
    {
        if (!animate)
        {
            header.Shift.BeginAnimation(TranslateTransform.XProperty, null);
            header.Shift.X = value;
            header.ShiftTarget = value;
            return;
        }

        if (Math.Abs(header.ShiftTarget - value) < 0.01)
        {
            return; // already there or sliding there
        }

        header.ShiftTarget = value;

        // From the value drawn right now (the animated one), so a direction change mid-way does not jump; the base value
        // is the end value, which stays when the animation stops.
        var animation = new DoubleAnimation(header.Shift.X, value, TimeSpan.FromMilliseconds(SlideMilliseconds))
        {
            EasingFunction = SlideEasing,
            FillBehavior = FillBehavior.Stop,
        };
        header.Shift.X = value;
        header.Shift.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    private static QuadraticEase CreateEasing()
    {
        var easing = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        easing.Freeze();
        return easing;
    }

    // ---------------------------------------------------------------- scripted UI test (mouse gestures cannot be scripted)

    /// <summary>Center of a tab's slot in screen pixels (where a test presses or moves the pointer).</summary>
    internal PointD SlotCenterForTest(int index)
    {
        var geometry = GetGeometry() ?? throw new InvalidOperationException("Die Tab-Leiste ist nicht sichtbar.");
        var slot = geometry.Slots[Math.Clamp(index, 0, geometry.Count - 1)];
        return slot.Center;
    }

    /// <summary>Presses a tab at <paramref name="pointer"/> (default: its center) like the left button would, without capturing the real mouse.</summary>
    internal TabDragOperation PressForTest(DocumentTab<DocumentSession> tab, PointD? pointer = null)
    {
        ActivateRequested?.Invoke(this, tab);
        _drag = TabDragOperation.Start(this, tab, pointer ?? SlotCenterForTest(IndexOf(tab)), synthetic: true);
        return _drag;
    }

    /// <summary>A point 8 DIP inside the right end of the scrolling part of the bar, in screen pixels (UI test: edge scrolling).</summary>
    internal PointD ScrollEndForTest => ScrollerPointForTest(_scroller.ViewportWidth - 8);

    /// <summary>A point 8 DIP inside the left end of the scrolling part of the bar, in screen pixels (UI test: edge scrolling).</summary>
    internal PointD ScrollStartForTest => ScrollerPointForTest(8);

    private PointD ScrollerPointForTest(double x)
    {
        var p = _scroller.PointToScreen(new Point(x, _scroller.ActualHeight / 2));
        return new PointD(p.X, p.Y);
    }

    /// <summary>Shift of a tab header right now (UI test: the dragged tab follows the pointer, the others slide aside).</summary>
    internal double ShiftForTest(DocumentTab<DocumentSession> tab) =>
        _headers.TryGetValue(tab, out var header) ? header.ShiftTarget : double.NaN;

    /// <summary>Simulates dragging a tab to a slot, optionally canceled with Esc (UI test).</summary>
    internal void DragTabForTest(DocumentTab<DocumentSession> tab, int target, bool cancel)
    {
        var drag = PressForTest(tab);
        var from = SlotCenterForTest(IndexOf(tab));
        var to = SlotCenterForTest(target);
        drag.Move(new PointD((from.X + to.X) / 2, from.Y));
        drag.Move(to);
        if (cancel)
        {
            drag.Cancel();
        }

        drag.Release();
    }
}
