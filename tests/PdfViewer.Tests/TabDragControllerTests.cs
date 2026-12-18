using PdfViewer.Core;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>Phase J5: the drag state machine of tabs with synthetic geometry (screen pixels).</summary>
public class TabDragControllerTests
{
    private const double Width = 200;
    private const double BarTop = 100;
    private const double BarHeight = 34;

    /// <summary>A window at (0, 70) with a bar of <paramref name="count"/> tabs, 200 px each, starting at x = 50.</summary>
    private static TabBarGeometry Bar(int count, double scale = 1, double scroll = 0)
    {
        var slots = Enumerable.Range(0, count).Select(i => new RectD(50 + (i * Width) - scroll, BarTop, Width, BarHeight)).ToArray();
        return new TabBarGeometry(new RectD(0, 70, 2000, 900), new RectD(50, BarTop, 1900, BarHeight), slots, scale);
    }

    private static PointD Center(TabBarGeometry bar, int index) => bar.Slots[index].Center;

    private static TabDragController Pressed(TabBarGeometry bar, int index, PointD? at = null)
    {
        var controller = new TabDragController();
        controller.Press(at ?? Center(bar, index), index, bar);
        return controller;
    }

    // ---------------------------------------------------------------- press, drag distance

    [Fact]
    public void Press_then_release_without_moving_is_a_click()
    {
        var bar = Bar(3);
        var c = Pressed(bar, 1);

        Assert.Equal(TabDragState.Pressed, c.State);
        Assert.Equal(TabDragState.Pressed, c.Move(new PointD(Center(bar, 1).X + 3, Center(bar, 1).Y - 3), bar));
        Assert.Equal(TabDragOutcome.None, c.Release().Outcome);
        Assert.Equal(TabDragState.Idle, c.State);
    }

    [Theory]
    [InlineData(1.0, 4, TabDragState.Reordering)]
    [InlineData(1.5, 4, TabDragState.Pressed)] // 4 px are less than 4 DIP at 150 %
    [InlineData(1.5, 6, TabDragState.Reordering)]
    public void The_drag_distance_is_in_DIP_of_the_bar(double scale, double dx, TabDragState expected)
    {
        var bar = Bar(3, scale);
        var c = Pressed(bar, 1);

        Assert.Equal(expected, c.Move(new PointD(Center(bar, 1).X + dx, Center(bar, 1).Y), bar));
    }

    // ---------------------------------------------------------------- reordering

    [Theory]
    [InlineData(0.4, 1)] // less than half over the neighbor: stays
    [InlineData(0.6, 2)] // more than half: swaps
    [InlineData(1.6, 3)]
    [InlineData(9.0, 3)] // clamped at the last slot
    public void Dragging_right_targets_the_slot_nearest_to_the_dragged_tab(double slots, int expected)
    {
        var bar = Bar(4);
        var c = Pressed(bar, 1);

        c.Move(new PointD(Center(bar, 1).X + (slots * Width), Center(bar, 1).Y), bar);

        Assert.Equal(TabDragState.Reordering, c.State);
        Assert.Equal(expected, c.TargetIndex);
        Assert.Equal(new TabDragResult(expected == 1 ? TabDragOutcome.None : TabDragOutcome.Reordered, expected == 1 ? -1 : expected), c.Release());
    }

    [Theory]
    [InlineData(0.4, 2)]
    [InlineData(0.6, 1)]
    [InlineData(2.0, 0)]
    [InlineData(9.0, 0)] // clamped at the first slot
    public void Dragging_left_targets_the_slot_nearest_to_the_dragged_tab(double slots, int expected)
    {
        var bar = Bar(4);
        var c = Pressed(bar, 2);

        c.Move(new PointD(Center(bar, 2).X - (slots * Width), Center(bar, 2).Y), bar);

        Assert.Equal(expected, c.TargetIndex);
    }

    [Fact]
    public void The_dragged_tab_keeps_its_grab_point_and_stays_inside_the_bar()
    {
        var bar = Bar(3);
        var grab = new PointD(bar.Slots[0].Left + 20, Center(bar, 0).Y); // grabbed near its left edge
        var c = Pressed(bar, 0, grab);

        c.Move(new PointD(grab.X + 150, grab.Y + 10), bar);
        Assert.Equal(150, c.DragOffset, 6);
        Assert.Equal(new PointD(20, BarHeight / 2), c.GrabOffset);

        c.Move(new PointD(grab.X - 500, grab.Y), bar);
        Assert.Equal(0, c.DragOffset, 6); // not left of the first slot

        c.Move(new PointD(grab.X + 5000, grab.Y), bar);
        Assert.Equal(2 * Width, c.DragOffset, 6); // not right of the last slot
        Assert.Equal(2, c.TargetIndex);
    }

    [Fact]
    public void A_scrolled_bar_is_followed_by_the_target()
    {
        var c = Pressed(Bar(6), 2);
        var pointer = new PointD(Center(Bar(6), 2).X + 10, Center(Bar(6), 2).Y);

        c.Move(pointer, Bar(6));
        Assert.Equal(2, c.TargetIndex);

        // The bar scrolled two slots to the left under the resting pointer: the tab now lies over slot 4.
        c.Move(pointer, Bar(6, scroll: 2 * Width));
        Assert.Equal(4, c.TargetIndex);
    }

    [Fact]
    public void A_single_tab_cannot_move()
    {
        var bar = Bar(1);
        var c = Pressed(bar, 0);

        c.Move(new PointD(Center(bar, 0).X + 300, Center(bar, 0).Y), bar);

        Assert.Equal(0, c.DragOffset, 6);
        Assert.Equal(TabDragOutcome.None, c.Release().Outcome);
    }

    // ---------------------------------------------------------------- cancel

    [Fact]
    public void Esc_reports_the_original_index_and_ignores_the_rest_of_the_gesture()
    {
        var bar = Bar(4);
        var c = Pressed(bar, 1);
        c.Move(new PointD(Center(bar, 3).X, Center(bar, 3).Y), bar);

        Assert.Equal(new TabDragResult(TabDragOutcome.Cancelled, 1), c.Cancel());
        Assert.Equal(TabDragState.Cancelled, c.State);
        Assert.Equal(TabDragState.Cancelled, c.Move(Center(bar, 0), bar));
        Assert.Equal(TabDragOutcome.None, c.Release().Outcome); // the button going up after Esc does nothing
        Assert.Equal(TabDragState.Idle, c.State);
        Assert.Equal(TabDragOutcome.None, c.Cancel().Outcome);
    }

    [Fact]
    public void A_tab_that_disappears_during_the_gesture_cancels_it()
    {
        var c = Pressed(Bar(3), 2);

        Assert.Equal(TabDragState.Cancelled, c.Move(new PointD(500, 117), Bar(2)));
    }

    [Fact]
    public void A_second_press_during_a_gesture_is_refused()
    {
        var bar = Bar(3);
        var c = Pressed(bar, 0);

        Assert.Throws<InvalidOperationException>(() => c.Press(Center(bar, 1), 1, bar));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TabDragController().Press(Center(bar, 0), 3, bar));
    }

    // ---------------------------------------------------------------- tearing off (J5.2)

    private static readonly object SourceWindow = new();
    private static readonly object OtherWindow = new();
    private static readonly object NewWindow = new();

    private static TabDragController PressedDetachable(TabBarGeometry bar, int index)
    {
        var controller = new TabDragController();
        controller.Press(Center(bar, index), index, bar, canDetach: true, sourceWindow: SourceWindow);
        return controller;
    }

    /// <summary>Another window whose bar lies at y = 600..634 (screen pixels).</summary>
    private static TabDropWindow Other(int tabs = 2)
    {
        var slots = Enumerable.Range(0, tabs).Select(i => new RectD(1050 + (i * Width), 600, Width, BarHeight)).ToArray();
        var bar = new TabBarGeometry(new RectD(1000, 570, 900, 500), new RectD(1050, 600, 800, BarHeight), slots, 1);
        return new TabDropWindow(OtherWindow, bar.Window, bar);
    }

    [Theory]
    [InlineData(1.0, 31, TabDragState.Reordering)]
    [InlineData(1.0, 33, TabDragState.Detached)]
    [InlineData(1.5, 47, TabDragState.Reordering)] // 32 DIP are 48 px at 150 %
    [InlineData(1.5, 49, TabDragState.Detached)]
    public void Pulling_below_the_bar_beyond_the_threshold_tears_off(double scale, double below, TabDragState expected)
    {
        var bar = Bar(3, scale);
        var c = PressedDetachable(bar, 1);

        Assert.Equal(expected, c.Move(new PointD(Center(bar, 1).X, BarTop + BarHeight + below), bar));
    }

    [Fact]
    public void Pulling_out_of_the_window_sideways_tears_off()
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 0);

        Assert.Equal(TabDragState.Detached, c.Move(new PointD(-5, Center(bar, 0).Y), bar));
    }

    [Fact]
    public void A_tab_that_may_not_leave_keeps_reordering_and_reports_it()
    {
        var bar = Bar(3);
        var c = Pressed(bar, 1); // canDetach: false (being saved)

        c.Move(new PointD(Center(bar, 1).X + 30, BarTop + 200), bar);

        Assert.Equal(TabDragState.Reordering, c.State);
        Assert.True(c.DetachBlocked);
    }

    [Fact]
    public void The_only_tab_of_a_window_moves_the_window_after_the_drag_distance()
    {
        var bar = Bar(1);
        var c = PressedDetachable(bar, 0);

        Assert.True(c.IsWindowMove);
        Assert.Equal(TabDragState.Pressed, c.Move(new PointD(Center(bar, 0).X + 2, Center(bar, 0).Y), bar));
        Assert.Equal(TabDragState.Detached, c.Move(new PointD(Center(bar, 0).X + 6, Center(bar, 0).Y), bar));
        Assert.Same(SourceWindow, c.DraggedWindow);
    }

    [Fact]
    public void Torn_off_over_another_windows_bar_merges_at_the_pointer()
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 1);
        c.Move(new PointD(Center(bar, 1).X, 300), bar);
        c.SetDraggedWindow(NewWindow);
        var dragged = new TabDropWindow(NewWindow, new RectD(800, 500, 900, 600), Bar(1));

        // The dragged window lies under the pointer, on top: it is skipped; the other window's bar takes the tab.
        var state = c.Move(new PointD(1260, 617), null, () => new[] { dragged, Other() });

        Assert.Equal(TabDragState.Merging, state);
        Assert.Same(OtherWindow, c.TargetWindow);
        Assert.Equal(1, c.TargetIndex); // right of the first tab's center (1150)
        Assert.Equal(new TabDragResult(TabDragOutcome.Merged, 1, OtherWindow), c.Release());
    }

    [Fact]
    public void A_foreign_window_above_the_target_bar_hides_it()
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 1);
        c.Move(new PointD(Center(bar, 1).X, 300), bar);
        c.SetDraggedWindow(NewWindow);
        var foreign = new TabDropWindow(IntPtr.Zero, new RectD(1200, 550, 300, 300), null);

        Assert.Equal(TabDragState.Detached, c.Move(new PointD(1260, 617), null, () => new[] { foreign, Other() }));
        Assert.Equal(new TabDragResult(TabDragOutcome.Detached, -1, NewWindow), c.Release());
    }

    [Fact]
    public void Esc_while_torn_off_reports_the_source_window_and_index()
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 2);
        c.Move(new PointD(Center(bar, 2).X, 300), bar);
        c.SetDraggedWindow(NewWindow);
        c.Move(new PointD(1260, 617), null, () => new[] { Other() });

        Assert.Equal(new TabDragResult(TabDragOutcome.Cancelled, 2, SourceWindow), c.Cancel());
        Assert.Null(c.TargetWindow);
    }

    // ---------------------------------------------------------------- hysteresis, return, targets, cancel (J5.3)

    [Fact]
    public void Trembling_at_the_half_way_point_does_not_flip_the_target()
    {
        var bar = Bar(4);
        var c = Pressed(bar, 1);
        var half = Center(bar, 1).X + (Width / 2); // the dragged tab covers half of its right neighbor
        var y = Center(bar, 1).Y;

        c.Move(new PointD(half + 3, y), bar);
        Assert.Equal(1, c.TargetIndex); // inside the 4 DIP band
        c.Move(new PointD(half + 5, y), bar);
        Assert.Equal(2, c.TargetIndex);
        c.Move(new PointD(half - 3, y), bar);
        Assert.Equal(2, c.TargetIndex); // back into the band: no flip
        c.Move(new PointD(half - 5, y), bar);
        Assert.Equal(1, c.TargetIndex);
    }

    [Fact]
    public void The_reorder_band_is_in_DIP_of_the_bar()
    {
        var bar = Bar(4, scale: 2);
        var c = Pressed(bar, 1);
        var half = Center(bar, 1).X + (Width / 2);

        c.Move(new PointD(half + 7, Center(bar, 1).Y), bar);
        Assert.Equal(1, c.TargetIndex); // 7 px are 3.5 DIP at 200 %
        c.Move(new PointD(half + 9, Center(bar, 1).Y), bar);
        Assert.Equal(2, c.TargetIndex);
    }

    [Fact]
    public void A_torn_off_tab_comes_back_only_when_the_pointer_is_inside_a_bar_again()
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 1);
        var x = Center(bar, 1).X;
        c.Move(new PointD(x, BarTop + BarHeight + 40), bar);
        Assert.Equal(TabDragState.Detached, c.State);
        c.SetDraggedWindow(NewWindow);
        var dragged = new TabDropWindow(NewWindow, new RectD(x - 300, BarTop - 20, 900, 600), Bar(1));
        var source = new TabDropWindow(SourceWindow, bar.Window, Bar(2)); // the source bar without the torn tab
        IReadOnlyList<TabDropWindow> Under() => new[] { dragged, source };

        // Back up to 10 px below the bar: inside the 32 DIP band, nothing flips back.
        Assert.Equal(TabDragState.Detached, c.Move(new PointD(x, BarTop + BarHeight + 10), null, Under));

        // Inside the source bar: the marker shows where it goes back (right of the first tab's center).
        Assert.Equal(TabDragState.Merging, c.Move(new PointD(x, BarTop + 10), null, Under));
        Assert.Same(SourceWindow, c.TargetWindow);
        Assert.Equal(1, c.TargetIndex);
        Assert.Equal(new TabDragResult(TabDragOutcome.Merged, 1, SourceWindow), c.Release());
    }

    [Fact]
    public void The_insertion_marker_stays_close_to_the_bar_and_goes_beyond_the_margin()
    {
        var c = DetachedOver(Other());
        IReadOnlyList<TabDropWindow> Under() => new[] { Other() };

        Assert.Equal(TabDragState.Merging, c.Move(new PointD(1260, 634 + 10), null, Under)); // 10 px below the bar: stays
        Assert.Equal(TabDragState.Detached, c.Move(new PointD(1260, 634 + 14), null, Under)); // beyond 12 DIP: gone
        Assert.Equal(TabDragState.Detached, c.Move(new PointD(1260, 634 + 10), null, Under)); // entering needs the bar or 8 DIP around it
        Assert.Equal(TabDragState.Merging, c.Move(new PointD(1260, 634 + 7), null, Under));
        Assert.Equal(TabDragState.Merging, c.Move(new PointD(1260, 630), null, Under));
    }

    [Fact]
    public void Moving_from_one_bar_to_another_switches_the_target_and_its_index()
    {
        var c = DetachedOver(Other());
        var third = new object();
        var slots = new[] { new RectD(100, 800, Width, BarHeight) };
        var thirdBar = new TabBarGeometry(new RectD(50, 770, 600, 300), new RectD(100, 800, 500, BarHeight), slots, 1);

        c.Move(new PointD(120, 810), null, () => new[] { new TabDropWindow(third, thirdBar.Window, thirdBar) });

        Assert.Equal(TabDragState.Merging, c.State);
        Assert.Same(third, c.TargetWindow);
        Assert.Equal(0, c.TargetIndex); // left of the only tab's center
    }

    [Fact]
    public void A_window_of_the_app_that_takes_no_tabs_now_is_no_target()
    {
        var c = DetachedOver(Other());
        var disabled = new TabDropWindow(OtherWindow, Other().Bounds, null); // e.g. a modal dialog is open

        Assert.Equal(TabDragState.Detached, c.Move(new PointD(1260, 617), null, () => new[] { disabled }));
        Assert.Null(c.TargetWindow);
    }

    [Fact]
    public void A_window_moved_by_its_only_tab_is_never_its_own_target()
    {
        var bar = Bar(1);
        var c = PressedDetachable(bar, 0);
        c.Move(new PointD(Center(bar, 0).X + 10, Center(bar, 0).Y), bar);
        var self = new TabDropWindow(SourceWindow, bar.Window, bar); // the moved window: its bar is always under the pointer

        Assert.Equal(TabDragState.Detached, c.Move(new PointD(Center(bar, 0).X + 20, Center(bar, 0).Y), null, () => new[] { self }));
        Assert.Equal(TabDragState.Merging, c.Move(new PointD(1260, 617), null, () => new[] { self with { Bounds = new RectD(1000, 500, 900, 600) }, Other() }));
        Assert.Same(OtherWindow, c.Release().TargetWindow);
    }

    [Theory]
    [InlineData(TabDragState.Pressed)]
    [InlineData(TabDragState.Reordering)]
    [InlineData(TabDragState.Detached)]
    [InlineData(TabDragState.Merging)]
    public void Esc_in_every_state_reports_the_original_place(TabDragState state)
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 2);
        if (state != TabDragState.Pressed)
        {
            c.Move(new PointD(Center(bar, 2).X - 150, Center(bar, 2).Y), bar);
        }

        if (state is TabDragState.Detached or TabDragState.Merging)
        {
            c.Move(new PointD(Center(bar, 2).X, 300), bar);
            c.SetDraggedWindow(NewWindow);
        }

        if (state == TabDragState.Merging)
        {
            c.Move(new PointD(1260, 617), null, () => new[] { Other() });
        }

        Assert.Equal(state, c.State);
        Assert.Equal(new TabDragResult(TabDragOutcome.Cancelled, 2, SourceWindow), c.Cancel());
        Assert.Equal(TabDragState.Cancelled, c.State);
        Assert.Equal(TabDragState.Cancelled, c.Move(new PointD(1260, 617), bar, () => new[] { Other() }));
        Assert.Equal(TabDragResult.Nothing, c.Release());
        Assert.Equal(TabDragState.Idle, c.State);
    }

    [Fact]
    public void A_new_gesture_starts_clean_after_the_last_one()
    {
        var bar = Bar(3);
        var c = Pressed(bar, 0);
        c.Move(new PointD(Center(bar, 0).X, 400), bar);
        Assert.True(c.DetachBlocked);
        c.Release();

        c.Press(Center(bar, 2), 2, bar, canDetach: true, sourceWindow: SourceWindow);

        Assert.False(c.DetachBlocked);
        Assert.Equal(2, c.SourceIndex);
        Assert.Null(c.DraggedWindow);
        Assert.Null(c.TargetWindow);
    }

    [Theory]
    [InlineData(1051, 0)] // at the bar's start: first place
    [InlineData(1149, 0)]
    [InlineData(1151, 1)]
    [InlineData(1351, 2)] // right of the last tab's center: last place
    [InlineData(1849, 2)] // empty part of the bar
    public void The_insertion_index_covers_both_ends_of_a_target_bar(double x, int expected)
    {
        var c = DetachedOver(Other());

        c.Move(new PointD(x, 617), null, () => new[] { Other() });

        Assert.Equal(TabDragState.Merging, c.State);
        Assert.Equal(expected, c.TargetIndex);
    }

    [Fact]
    public void An_empty_window_takes_the_tab_at_the_first_place()
    {
        var c = DetachedOver(Other());
        var empty = new TabBarGeometry(new RectD(1000, 570, 900, 500), new RectD(1050, 600, 800, BarHeight), Array.Empty<RectD>(), 1);

        c.Move(new PointD(1500, 610), null, () => new[] { new TabDropWindow(OtherWindow, empty.Window, empty) });

        Assert.Equal(TabDragState.Merging, c.State);
        Assert.Equal(0, c.TargetIndex);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(30)]
    public void Reordering_reaches_every_place_in_bars_of_2_to_30_tabs(int count)
    {
        var bar = Bar(count);
        for (var target = 0; target < count; target++)
        {
            var c = Pressed(bar, 0);
            c.Move(new PointD(Center(bar, target).X + 5, Center(bar, 0).Y), bar);
            c.Move(Center(bar, target), bar);
            var result = c.Release();
            Assert.Equal(target == 0 ? TabDragOutcome.None : TabDragOutcome.Reordered, result.Outcome);
            Assert.Equal(target == 0 ? -1 : target, result.Index);
        }
    }

    /// <summary>A tab torn off from a bar of three and moved over the bar of <paramref name="target"/> (Merging).</summary>
    private static TabDragController DetachedOver(TabDropWindow target)
    {
        var bar = Bar(3);
        var c = PressedDetachable(bar, 1);
        c.Move(new PointD(Center(bar, 1).X, 300), bar);
        c.SetDraggedWindow(NewWindow);
        c.Move(new PointD(1260, 617), null, () => new[] { target });
        Assert.Equal(TabDragState.Merging, c.State);
        return c;
    }

    // ---------------------------------------------------------------- geometry helpers

    [Theory]
    [InlineData(40, 0)]
    [InlineData(149, 0)]
    [InlineData(151, 1)]
    [InlineData(549, 2)]
    [InlineData(551, 3)]
    [InlineData(5000, 3)]
    public void Insertion_index_counts_the_tab_centers_left_of_the_pointer(double x, int expected) =>
        Assert.Equal(expected, Bar(3).InsertionIndexAt(x));
}
