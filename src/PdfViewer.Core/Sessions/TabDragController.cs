namespace PdfViewer.Core.Sessions;

/// <summary>State of one tab drag gesture (decision 86).</summary>
public enum TabDragState
{
    /// <summary>No gesture.</summary>
    Idle,

    /// <summary>The button went down on a tab; it has not moved beyond the drag distance yet (still a click).</summary>
    Pressed,

    /// <summary>The tab follows the pointer horizontally inside its bar; the other tabs make room.</summary>
    Reordering,

    /// <summary>Torn off: the tab's own window follows the pointer (a new window, or the source window if it had only this tab).</summary>
    Detached,

    /// <summary>Torn off and over a tab bar (of another window, or its source window again): an insertion marker shows where it would go.</summary>
    Merging,

    /// <summary>Esc: everything went back; moves are ignored until the button is released.</summary>
    Cancelled,
}

/// <summary>
/// Pure logic of dragging a tab (decisions 84–86), without WPF: the app feeds pointer positions, the geometry of the
/// source tab bar (screen pixels, <see cref="TabBarGeometry"/>) and, once the tab is torn off, the windows under the
/// pointer in z order (<see cref="TabDropWindow"/>), and carries out what the controller decides. Distances are given
/// in DIP and converted with the scale of the bar they refer to, so the gesture feels the same at every DPI.
/// <para>Transitions (any other event leaves the state as it is):</para>
/// <code>
/// Idle        --Press------------------------------------------------------------&gt; Pressed
/// Pressed     --moved less than the drag distance--------------------------------&gt; Pressed
/// Pressed     --drag distance, only tab of its window, may leave-----------------&gt; Detached (the window itself moves)
/// Pressed     --drag distance---------------------------------------------------&gt; Reordering
/// Reordering  --DetachDistance above/below the bar or out of the window, may leave--&gt; Detached
/// Reordering  --same, may not leave (loading, saving, printing)------------------&gt; Reordering, DetachBlocked
/// Detached    --pointer in (or MergeEnterMargin around) a bar of the app, on top--&gt; Merging (target window, insertion index)
/// Merging     --pointer more than MergeLeaveMargin outside that bar, or covered--&gt; Detached (or Merging elsewhere)
/// Pressed, Reordering, Detached, Merging --Cancel (Esc)--------------------------&gt; Cancelled
/// every state --Release---------------------------------------------------------&gt; Idle, with a TabDragResult
/// </code>
/// <list type="bullet">
/// <item><b>Reordering:</b> the dragged tab keeps the point where it was grabbed under the pointer, horizontally only and
/// clamped to the bar's tabs (<see cref="DragOffset"/>). Its target is the slot whose center is nearest to the center of
/// the dragged tab: with tabs of equal width, two tabs swap as soon as they overlap by half, in both directions. A
/// change of the target needs <see cref="ReorderHysteresis"/> beyond that point, so a trembling hand at the half-way
/// point does not make the neighbor slide back and forth.</item>
/// <item><b>Tearing off, hysteresis:</b> the tab leaves its bar only <see cref="DetachDistance"/> above or below it
/// (or out of the window sideways) and comes back only when the pointer is inside a bar again: a band of 32 DIP in
/// which nothing flips. A bar takes the tab from <see cref="MergeEnterMargin"/> around it, and the marker stays until
/// the pointer is <see cref="MergeLeaveMargin"/> outside the bar, so it does not flicker at the bar's edge either.</item>
/// <item><b>Return in the same gesture:</b> the source window's bar is a target like any other (insertion marker,
/// release puts the tab there); Esc puts it back at its original index.</item>
/// <item><b>Drop targets:</b> <see cref="TabBarHitTest"/> (shared with docking a whole window, decision 88): the topmost
/// window at the pointer that is not the dragged one decides. A foreign window on top hides a bar below it; a window of
/// the app that does not take tabs now has no bar.</item>
/// </list>
/// UI thread only.
/// </summary>
public sealed class TabDragController
{
    /// <summary>Minimum movement before a press becomes a drag when the app does not pass the system value (DIP).</summary>
    public const double DefaultDragDistance = 4;

    /// <summary>How far above or below the bar the pointer must be pulled to tear the tab off (DIP).</summary>
    public const double DetachDistance = 32;

    /// <summary>How far the dragged tab's center must pass the half-way point before the target changes (DIP).</summary>
    public const double ReorderHysteresis = 4;

    /// <summary>How far outside a target bar the pointer may go before its insertion marker disappears (DIP).</summary>
    public const double MergeLeaveMargin = TabBarHitTest.LeaveTolerance;

    /// <summary>How close to a target bar the pointer must come for its insertion marker to appear (DIP).</summary>
    public const double MergeEnterMargin = TabBarHitTest.EnterTolerance;

    private PointD _press;
    private PointD _grab;
    private double _dragDistance;
    private double _detachDistance;

    public TabDragState State { get; private set; } = TabDragState.Idle;

    /// <summary>Index of the dragged tab when the button went down.</summary>
    public int SourceIndex { get; private set; } = -1;

    /// <summary>Reordering: the index the tab would get if released now; Merging: the insertion index in the target bar.</summary>
    public int TargetIndex { get; private set; } = -1;

    /// <summary>Reordering: horizontal offset (pixels) of the dragged tab from its own slot, clamped to the bar's tabs.</summary>
    public double DragOffset { get; private set; }

    /// <summary>Pointer position relative to the top left of the dragged tab when it was pressed (pixels of the source bar).</summary>
    public PointD GrabOffset => _grab;

    /// <summary>Width of the dragged tab's slot when it was pressed (pixels of the source bar).</summary>
    public double GrabbedTabWidth { get; private set; }

    /// <summary>Scale of the source bar when the tab was pressed (pixels per DIP).</summary>
    public double SourceScale { get; private set; } = 1;

    /// <summary>The window the tab came from.</summary>
    public object? SourceWindow { get; private set; }

    /// <summary>Detached/Merging: the window following the pointer (excluded from the drop targets).</summary>
    public object? DraggedWindow { get; private set; }

    /// <summary>Merging: the window whose bar would take the tab.</summary>
    public object? TargetWindow { get; private set; }

    /// <summary>The tab may leave its window (loaded, nothing being saved or printed).</summary>
    public bool CanDetach { get; private set; }

    /// <summary>The source window has only this tab: it is moved itself instead of a new window.</summary>
    public bool IsWindowMove { get; private set; }

    /// <summary>The pointer went far enough to tear the tab off, but it may not leave its window (the app shows why, once).</summary>
    public bool DetachBlocked { get; private set; }

    /// <summary>The button is down on a tab and the gesture was not canceled.</summary>
    public bool IsActive => State is TabDragState.Pressed or TabDragState.Reordering or TabDragState.Detached or TabDragState.Merging;

    /// <summary>The tab moved beyond the drag distance: the gesture is a drag, not a click.</summary>
    public bool IsDragging => State is TabDragState.Reordering or TabDragState.Detached or TabDragState.Merging;

    /// <summary>The tab is torn off (its window follows the pointer).</summary>
    public bool IsDetached => State is TabDragState.Detached or TabDragState.Merging;

    /// <summary>The button went down on the tab at <paramref name="index"/> of <paramref name="bar"/> (from Idle or after a finished gesture).</summary>
    /// <param name="position">Pointer position (screen pixels).</param>
    /// <param name="index">The pressed tab.</param>
    /// <param name="bar">The bar the tab belongs to.</param>
    /// <param name="dragDistance">Minimum movement before the press becomes a drag (DIP).</param>
    /// <param name="canDetach">The tab may leave its window (see <see cref="TabManager{TSession}.CanDetach"/>).</param>
    /// <param name="sourceWindow">The window of the bar (reported back on cancel, and dragged itself for a single tab).</param>
    public void Press(PointD position, int index, TabBarGeometry bar, double dragDistance = DefaultDragDistance, bool canDetach = false, object? sourceWindow = null)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, bar.Count);
        if (IsActive)
        {
            throw new InvalidOperationException("A tab is already being dragged.");
        }

        var slot = bar.Slots[index];
        _press = position;
        _grab = new PointD(position.X - slot.X, position.Y - slot.Y);
        _dragDistance = Math.Max(0, dragDistance) * bar.Scale;
        _detachDistance = DetachDistance * bar.Scale;
        GrabbedTabWidth = slot.Width;
        SourceScale = bar.Scale;
        SourceIndex = index;
        TargetIndex = index;
        DragOffset = 0;
        SourceWindow = sourceWindow;
        CanDetach = canDetach;
        IsWindowMove = canDetach && bar.Count == 1;
        DraggedWindow = IsWindowMove ? sourceWindow : null;
        TargetWindow = null;
        DetachBlocked = false;
        State = TabDragState.Pressed;
    }

    /// <summary>The app created the window that follows the pointer after the tab was torn off.</summary>
    public void SetDraggedWindow(object window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (IsDetached)
        {
            DraggedWindow = window;
        }
    }

    /// <summary>The pointer moved (also: a bar scrolled under a pointer at rest). Returns the new state.</summary>
    /// <param name="position">Pointer position (screen pixels).</param>
    /// <param name="sourceBar">The source bar as it is now (needed while pressed or reordering; null when it is gone).</param>
    /// <param name="windowsUnderPointer">Once torn off: the windows under the pointer, topmost first (asked only then).</param>
    public TabDragState Move(PointD position, TabBarGeometry? sourceBar, Func<IReadOnlyList<TabDropWindow>>? windowsUnderPointer = null)
    {
        switch (State)
        {
            case TabDragState.Pressed or TabDragState.Reordering:
                if (sourceBar is null || SourceIndex >= sourceBar.Count)
                {
                    Cancel(); // the tab disappeared under the gesture (closed by a shortcut): nothing left to drag
                    return State;
                }

                if (State == TabDragState.Pressed)
                {
                    if (Math.Abs(position.X - _press.X) < _dragDistance && Math.Abs(position.Y - _press.Y) < _dragDistance)
                    {
                        return State;
                    }

                    if (IsWindowMove)
                    {
                        State = TabDragState.Detached; // the window's only tab: the window follows the pointer
                        TargetIndex = -1;
                        return State;
                    }

                    State = TabDragState.Reordering;
                }

                Reorder(position, sourceBar);
                TryDetach(position, sourceBar);
                return State;

            case TabDragState.Detached or TabDragState.Merging:
                FindDropTarget(position, windowsUnderPointer?.Invoke() ?? Array.Empty<TabDropWindow>());
                return State;

            default:
                return State;
        }
    }

    /// <summary>The button went up: what to do with the tab. The controller is idle afterwards.</summary>
    public TabDragResult Release()
    {
        var result = State switch
        {
            TabDragState.Reordering when TargetIndex != SourceIndex => new TabDragResult(TabDragOutcome.Reordered, TargetIndex),
            TabDragState.Detached => new TabDragResult(TabDragOutcome.Detached, -1, DraggedWindow),
            TabDragState.Merging => new TabDragResult(TabDragOutcome.Merged, TargetIndex, TargetWindow),
            _ => TabDragResult.Nothing,
        };
        State = TabDragState.Idle;
        return result;
    }

    /// <summary>
    /// Esc: the gesture is canceled; the app puts the tab back to <see cref="SourceIndex"/> of <see cref="SourceWindow"/>
    /// (or the moved window back to where it was). Further moves are ignored until <see cref="Release"/>.
    /// </summary>
    public TabDragResult Cancel()
    {
        if (!IsActive)
        {
            return TabDragResult.Nothing;
        }

        State = TabDragState.Cancelled;
        TargetIndex = SourceIndex;
        TargetWindow = null;
        DragOffset = 0;
        return new TabDragResult(TabDragOutcome.Cancelled, SourceIndex, SourceWindow);
    }

    private void Reorder(PointD position, TabBarGeometry bar)
    {
        var slots = bar.Slots;
        var own = slots[SourceIndex];
        var minLeft = slots[0].Left;
        var maxLeft = Math.Max(minLeft, slots[^1].Right - own.Width);
        var left = Math.Clamp(position.X - _grab.X, minLeft, maxLeft);
        DragOffset = left - own.Left;

        var center = left + (own.Width / 2);
        var nearest = bar.NearestSlot(center);
        if (nearest != TargetIndex && TargetIndex >= 0 && TargetIndex < bar.Count)
        {
            // Hysteresis: the new slot must be nearer than the current target by more than twice the band (that is, the
            // dragged tab's center lies more than ReorderHysteresis beyond the half-way point between the two).
            var gain = Math.Abs(center - slots[TargetIndex].Center.X) - Math.Abs(center - slots[nearest].Center.X);
            if (gain <= 2 * ReorderHysteresis * bar.Scale)
            {
                nearest = TargetIndex;
            }
        }

        TargetIndex = nearest;
    }

    /// <summary>Pulled far enough above or below the bar, or sideways out of its window: torn off, if the tab may leave.</summary>
    private void TryDetach(PointD position, TabBarGeometry bar)
    {
        var outside = position.Y < bar.Bar.Top - _detachDistance || position.Y > bar.Bar.Bottom + _detachDistance
            || position.X < bar.Window.Left || position.X > bar.Window.Right;
        if (!outside)
        {
            return;
        }

        if (!CanDetach)
        {
            DetachBlocked = true;
            return;
        }

        State = TabDragState.Detached;
        TargetIndex = -1;
        DragOffset = 0;
    }

    /// <summary>
    /// The bar under the pointer (the dragged window excluded) takes the tab: the same hit test as for docking a whole
    /// window (<see cref="TabBarHitTest"/>, decision 88), with the current target keeping its bar up to the leave tolerance.
    /// </summary>
    private void FindDropTarget(PointD position, IReadOnlyList<TabDropWindow> windows)
    {
        var hit = TabBarHitTest.Find(position, windows, DraggedWindow, State == TabDragState.Merging ? TargetWindow : null);
        if (hit is not null)
        {
            State = TabDragState.Merging;
            TargetWindow = hit.Window;
            TargetIndex = hit.Index;
            return;
        }

        State = TabDragState.Detached;
        TargetWindow = null;
        TargetIndex = -1;
    }
}
