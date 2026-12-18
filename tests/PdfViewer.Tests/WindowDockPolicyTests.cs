using PdfViewer.Core;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>
/// Phase J5.5: docking a whole window onto another window's tab bar — the move loop (<see cref="WindowMoveTracker"/>),
/// the shared bar hit test (<see cref="TabBarHitTest"/>) and the decision (<see cref="WindowDockPolicy"/>) with synthetic
/// geometry in physical screen pixels.
/// </summary>
public class WindowDockPolicyTests
{
    private const double TabWidth = 200;
    private const double BarHeight = 34;

    private static readonly object Moved = new();
    private static readonly object Target = new();
    private static readonly object Third = new();

    /// <summary>A window of the app at (1000, 570), 900 x 500 px, with a bar at y = 600..634 and <paramref name="tabs"/> tabs from x = 1050.</summary>
    private static TabDropWindow Window(object id, int tabs = 2, double scale = 1, double x = 1000, double y = 570)
    {
        var barTop = y + (30 * scale);
        var slots = Enumerable.Range(0, tabs).Select(i => new RectD(x + 50 + (i * TabWidth * scale), barTop, TabWidth * scale, BarHeight * scale)).ToArray();
        var bar = new TabBarGeometry(new RectD(x, y, 900 * scale, 500 * scale), new RectD(x + 50, barTop, 800 * scale, BarHeight * scale), slots, scale);
        return new TabDropWindow(id, bar.Window, bar);
    }

    /// <summary>The moved window, its title bar under the pointer (it always lies on top).</summary>
    private static TabDropWindow MovedWindow(PointD pointer) => new(Moved, new RectD(pointer.X - 300, pointer.Y - 15, 900, 600), null);

    private static WindowDockInput Input(PointD position, IReadOnlyList<TabDropWindow> below, WindowMoveKind kind = WindowMoveKind.Move, bool byMouse = true, bool ctrl = false, bool busy = false, int tabs = 3) =>
        new(position, new[] { MovedWindow(position) }.Concat(below).ToList(), Moved, kind, byMouse, ctrl, busy, tabs);

    private static WindowDockDecision Evaluate(PointD position, params TabDropWindow[] below) =>
        WindowDockPolicy.Evaluate(Input(position, below), WindowDockState.Initial);

    // ---------------------------------------------------------------- the move loop: move versus resize (J5.5.1)

    [Fact]
    public void A_title_bar_drag_is_a_mouse_move()
    {
        var t = new WindowMoveTracker();

        Assert.Equal(WindowMoveEvent.None, t.OnMessage(WindowMoveTracker.WmSysCommand, 0xF012)); // SC_MOVE | HTCAPTION
        Assert.Equal(WindowMoveEvent.Started, t.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0));
        Assert.True(t.IsMouseMove);
        Assert.Equal(WindowMoveEvent.Moved, t.OnMessage(WindowMoveTracker.WmMoving, 0));
        Assert.Equal(WindowMoveEvent.Ended, t.OnMessage(WindowMoveTracker.WmExitSizeMove, 0));
        Assert.False(t.IsInLoop);
        Assert.Equal(WindowMoveKind.Move, t.Kind); // still readable after the end
    }

    [Theory]
    [InlineData(0xF001)] // left edge
    [InlineData(0xF008)] // bottom right corner
    [InlineData(0xF000)] // Alt+Space → Größe ändern
    public void Resizing_is_never_a_move(long command)
    {
        var t = new WindowMoveTracker();
        t.OnMessage(WindowMoveTracker.WmSysCommand, command);
        t.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);

        Assert.Equal(WindowMoveKind.Size, t.Kind);
        Assert.Equal(WindowMoveEvent.None, t.OnMessage(WindowMoveTracker.WmSizing, 0));
        Assert.Equal(WindowMoveEvent.None, t.OnMessage(WindowMoveTracker.WmMoving, 0)); // the left edge also moves the window
        Assert.False(t.IsMouseMove);
    }

    [Fact]
    public void A_keyboard_move_is_a_move_but_not_by_mouse()
    {
        var t = new WindowMoveTracker();
        t.OnMessage(WindowMoveTracker.WmSysCommand, 0xF010); // Alt+Space → Verschieben
        t.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);

        Assert.Equal(WindowMoveKind.Move, t.Kind);
        Assert.False(t.ByMouse);
        Assert.False(t.IsMouseMove);
    }

    [Fact]
    public void Without_a_system_command_the_first_message_decides()
    {
        var sizing = new WindowMoveTracker();
        sizing.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
        sizing.OnMessage(WindowMoveTracker.WmSizing, 0);
        Assert.Equal(WindowMoveKind.Size, sizing.Kind);

        var moving = new WindowMoveTracker();
        moving.OnMessage(WindowMoveTracker.WmSysCommand, 0xF100); // SC_KEYMENU: no loop of its own
        moving.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
        Assert.Equal(WindowMoveEvent.Moved, moving.OnMessage(WindowMoveTracker.WmMoving, 0));
        Assert.Equal(WindowMoveKind.Move, moving.Kind);
        Assert.False(moving.IsMouseMove); // not known to be the mouse: never docks
    }

    [Fact]
    public void A_maximized_window_restored_while_dragged_stays_a_mouse_move()
    {
        var t = new WindowMoveTracker();
        t.OnMessage(WindowMoveTracker.WmSysCommand, 0xF012);
        t.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
        t.OnMessage(WindowMoveTracker.WmSizing, 0); // restoring changes the size inside the loop

        Assert.Equal(WindowMoveEvent.Moved, t.OnMessage(WindowMoveTracker.WmMoving, 0));
        Assert.True(t.IsMouseMove);
    }

    [Fact]
    public void Messages_outside_a_loop_mean_nothing_and_each_loop_starts_clean()
    {
        var t = new WindowMoveTracker();
        Assert.Equal(WindowMoveEvent.None, t.OnMessage(WindowMoveTracker.WmMoving, 0));
        Assert.Equal(WindowMoveEvent.None, t.OnMessage(WindowMoveTracker.WmExitSizeMove, 0));

        t.OnMessage(WindowMoveTracker.WmSysCommand, 0xF012);
        t.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);
        t.OnMessage(WindowMoveTracker.WmExitSizeMove, 0);
        t.OnMessage(WindowMoveTracker.WmSysCommand, 0xF004); // then a resize at the bottom edge
        t.OnMessage(WindowMoveTracker.WmEnterSizeMove, 0);

        Assert.Equal(WindowMoveKind.Size, t.Kind);
    }

    [Theory]
    [InlineData(WindowMoveKind.Move, true, WindowDockAction.Dock)]
    [InlineData(WindowMoveKind.Size, true, WindowDockAction.None)]
    [InlineData(WindowMoveKind.Move, false, WindowDockAction.None)] // keyboard
    [InlineData(WindowMoveKind.None, true, WindowDockAction.None)]
    public void Only_a_real_move_with_the_mouse_docks(WindowMoveKind kind, bool byMouse, WindowDockAction expected)
    {
        var over = new PointD(1260, 617);

        var decision = WindowDockPolicy.Evaluate(Input(over, new[] { Window(Target) }, kind, byMouse), WindowDockState.Initial);

        Assert.Equal(expected, decision.Action);
    }

    // ---------------------------------------------------------------- hit test: pointer, z order, tolerance (J5.5.1)

    [Fact]
    public void The_pointer_over_the_bar_docks_at_its_insertion_position()
    {
        var decision = Evaluate(new PointD(1260, 617), Window(Target));

        Assert.Equal(WindowDockAction.Dock, decision.Action);
        Assert.Same(Target, decision.Target);
        Assert.Equal(1, decision.Index); // right of the first tab's center (1150)
        Assert.True(decision.Docks && decision.ShowsMarker && decision.IsTranslucent);
    }

    [Fact]
    public void The_pointer_decides_not_the_overlap_of_the_windows()
    {
        // The moved window covers almost the whole target, but the pointer is in the target's content: no dock.
        var target = Window(Target);
        var inContent = new PointD(1400, 900);
        var covering = new TabDropWindow(Moved, new RectD(990, 560, 920, 520), null);
        var input = Input(inContent, new[] { target }) with { Windows = new[] { covering, target } };

        Assert.Equal(WindowDockAction.None, WindowDockPolicy.Evaluate(input, WindowDockState.Initial).Action);

        // Hardly any overlap (the moved window hangs below the target's bar), but the pointer is on the bar: dock.
        var onBar = new PointD(1800, 610);
        var barely = new TabDropWindow(Moved, new RectD(1500, 595, 900, 600), null);
        Assert.Equal(WindowDockAction.Dock, WindowDockPolicy.Evaluate(Input(onBar, new[] { target }) with { Windows = new[] { barely, target } }, WindowDockState.Initial).Action);
    }

    [Fact]
    public void The_moved_window_is_never_its_own_target()
    {
        var self = Window(Moved);
        var pointer = self.Bar!.Slots[0].Center; // its own bar under the pointer, on top

        Assert.Equal(WindowDockAction.None, WindowDockPolicy.Evaluate(Input(pointer, Array.Empty<TabDropWindow>()) with { Windows = new[] { self } }, WindowDockState.Initial).Action);
        Assert.Null(TabBarHitTest.Find(pointer, new[] { self }, Moved));
    }

    [Fact]
    public void A_window_on_top_covers_a_bar_below_it_in_z_order()
    {
        var foreign = new TabDropWindow(IntPtr.Zero, new RectD(1200, 550, 300, 300), null);
        var other = Window(Third, x: 1100, y: 500); // another window of the app above the target, without its bar at the pointer
        var pointer = new PointD(1260, 617);

        Assert.Equal(WindowDockAction.None, Evaluate(pointer, foreign, Window(Target)).Action);
        Assert.Equal(WindowDockAction.None, Evaluate(pointer, other with { Bar = null }, Window(Target)).Action);

        // The topmost bar wins where two bars of the app lie on top of each other.
        var upper = Window(Third, tabs: 3, x: 1100, y: 587);
        var decision = Evaluate(pointer, upper, Window(Target));
        Assert.Same(Third, decision.Target);
        Assert.Equal(1, decision.Index); // upper's first tab center: 1250
    }

    [Fact]
    public void A_window_that_takes_no_tabs_now_is_no_target()
    {
        // Minimized, closing or disabled by a modal dialog: the app passes no bar (minimized windows are not even listed).
        Assert.Equal(WindowDockAction.None, Evaluate(new PointD(1260, 617), Window(Target) with { Bar = null }).Action);
    }

    [Theory]
    [InlineData(1.0, 634 + 7, true)]
    [InlineData(1.0, 634 + 9, false)]
    [InlineData(1.0, 600 - 8, true)] // above the bar: the target's title bar
    [InlineData(1.5, 666 + 11, true)] // 150 %: bar 615..666, 8 DIP are 12 px
    [InlineData(1.5, 666 + 13, false)]
    [InlineData(2.0, 698 + 15, true)] // 200 %: bar 630..698, 8 DIP are 16 px
    [InlineData(2.0, 698 + 17, false)]
    public void The_tolerance_around_the_bar_is_8_DIP_of_its_monitor(double scale, double y, bool docks)
    {
        var target = Window(Target, scale: scale);
        var x = target.Bar!.Slots[0].Center.X;

        Assert.Equal(docks, Evaluate(new PointD(x, y), target).Docks);
    }

    [Fact]
    public void The_tolerance_reaches_past_the_frame_of_the_target_window()
    {
        // Pointer 6 px left of the target's frame, nothing else there: a bar that starts 50 px inside the frame is too far
        // away, a bar flush with the frame is within the 8 DIP.
        var flush = Window(Target);
        flush = flush with { Bar = flush.Bar! with { Bar = new RectD(1000, 600, 900, BarHeight) } };

        Assert.True(Evaluate(new PointD(994, 617), flush).Docks);
        Assert.False(Evaluate(new PointD(994, 617), Window(Target)).Docks);
    }

    [Fact]
    public void Monitors_left_of_and_above_the_primary_one_have_negative_coordinates()
    {
        var left = Window(Target, scale: 1.25, x: -1900, y: -300);
        var pointer = left.Bar!.Slots[1].Center;

        var decision = Evaluate(pointer, left);

        Assert.True(decision.Docks);
        Assert.Equal(1, decision.Index);
    }

    // ---------------------------------------------------------------- Ctrl and Esc on release (J5.5.1)

    [Fact]
    public void Ctrl_held_on_release_prevents_docking()
    {
        var over = new PointD(1260, 617);
        var below = new[] { Window(Target) };

        var withCtrl = WindowDockPolicy.Release(Input(over, below, ctrl: true), WindowDockState.Initial, released: true);
        var without = WindowDockPolicy.Release(Input(over, below), WindowDockState.Initial, released: true);

        Assert.Equal(WindowDockAction.Suppressed, withCtrl.Action);
        Assert.False(withCtrl.Docks || withCtrl.ShowsMarker || withCtrl.IsTranslucent);
        Assert.True(without.Docks);
    }

    [Fact]
    public void Esc_ends_the_loop_without_docking()
    {
        var over = new PointD(1260, 617);
        var state = WindowDockPolicy.Evaluate(Input(over, new[] { Window(Target) }), WindowDockState.Initial).State;

        var canceled = WindowDockPolicy.Release(Input(over, new[] { Window(Target) }), state, released: false);

        Assert.Equal(WindowDockAction.None, canceled.Action);
        Assert.Null(canceled.Target);
        Assert.Equal(WindowDockState.Initial, canceled.State);
    }

    [Fact]
    public void Released_anywhere_else_does_nothing()
    {
        var decision = WindowDockPolicy.Release(Input(new PointD(1400, 900), new[] { Window(Target) }), WindowDockState.Initial, released: true);

        Assert.Equal(WindowDockAction.None, decision.Action);
    }

    // ---------------------------------------------------------------- feedback, hysteresis, busy (J5.5.2, J5.5.4)

    /// <summary>Evaluates a sequence of pointer positions like WM_MOVING does, carrying the hysteresis state.</summary>
    private static List<WindowDockDecision> Moves(WindowDockState start, IReadOnlyList<TabDropWindow> below, params PointD[] positions)
    {
        var state = start;
        var result = new List<WindowDockDecision>();
        foreach (var p in positions)
        {
            var d = WindowDockPolicy.Evaluate(Input(p, below), state);
            state = d.State;
            result.Add(d);
        }

        return result;
    }

    [Fact]
    public void Entering_needs_8_DIP_leaving_12_DIP_no_flicker_at_the_edge()
    {
        var below = new[] { Window(Target) };
        const double X = 1260;

        var d = Moves(WindowDockState.Initial, below,
            new PointD(X, 634 + 10), // 10 below: not yet
            new PointD(X, 634 + 8), // 8 below: in
            new PointD(X, 634 + 11), // 11 below: stays (trembling at the edge)
            new PointD(X, 634 + 9),
            new PointD(X, 634 + 13), // 13 below: out
            new PointD(X, 634 + 10)); // 10 below again: stays out

        Assert.Equal(new[] { false, true, true, true, false, false }, d.Select(x => x.Docks));
    }

    [Fact]
    public void A_click_on_the_title_bar_never_docks_even_over_another_bar()
    {
        // Overlapping windows: the title bar grabbed lies right over the target's bar.
        var below = new[] { Window(Target) };
        var start = new PointD(1260, 617);
        var state = WindowDockPolicy.Begin(start);

        var click = WindowDockPolicy.Release(Input(start, below) with { MinimumMove = 4 }, state, released: true);
        var trembling = WindowDockPolicy.Evaluate(Input(new PointD(1263, 619), below) with { MinimumMove = 4 }, state);

        Assert.False(state.Moved);
        Assert.Equal(WindowDockAction.None, click.Action);
        Assert.Equal(WindowDockAction.None, trembling.Action);
        Assert.False(trembling.State.Moved);
    }

    [Fact]
    public void A_bar_under_the_title_bar_when_grabbed_counts_as_soon_as_the_window_moved()
    {
        // A window torn off just below its source lies with its title bar over the source's bar: moving it docks there
        // (the marker shows it, Ctrl prevents it), it must not first leave the bar.
        var below = new[] { Window(Target) };
        var start = new PointD(1260, 617);
        var state = WindowDockPolicy.Begin(start);

        var moved = WindowDockPolicy.Evaluate(Input(new PointD(1265, 617), below) with { MinimumMove = 4 }, state);
        var back = WindowDockPolicy.Release(Input(start, below) with { MinimumMove = 4 }, moved.State, released: true);

        Assert.True(moved.Docks);
        Assert.True(moved.State.Moved);
        Assert.True(back.Docks); // once moved, also back at the start point
        Assert.Equal(1, back.Index);
    }

    [Fact]
    public void Windows_the_shell_shows_only_during_the_move_do_not_cover_a_bar()
    {
        var target = Window(Target);
        var pointer = new PointD(1260, 617);
        var snapBar = new TabDropWindow(new IntPtr(42), new RectD(1100, 560, 600, 120), null); // appears while dragging
        var editor = new TabDropWindow(new IntPtr(7), new RectD(1200, 550, 300, 300), null); // was there before
        var movedEditor = editor with { Bounds = new RectD(1150, 560, 300, 300) }; // moved meanwhile (by another program)
        var atStart = new Dictionary<object, RectD> { [Target] = target.Bounds, [editor.Id] = editor.Bounds };

        var withOverlay = WindowDockPolicy.StableWindows(new[] { MovedWindow(pointer), snapBar, target }, atStart);
        var withEditor = WindowDockPolicy.StableWindows(new[] { MovedWindow(pointer), editor, target }, atStart);
        var withMovedEditor = WindowDockPolicy.StableWindows(new[] { movedEditor, target }, atStart);

        Assert.True(WindowDockPolicy.Evaluate(Input(pointer, Array.Empty<TabDropWindow>()) with { Windows = withOverlay }, WindowDockState.Initial).Docks);
        Assert.False(WindowDockPolicy.Evaluate(Input(pointer, Array.Empty<TabDropWindow>()) with { Windows = withEditor }, WindowDockState.Initial).Docks);
        Assert.Equal(new[] { target }, withMovedEditor);
        Assert.DoesNotContain(withOverlay, w => Equals(w.Id, snapBar.Id));
    }

    [Fact]
    public void Bars_of_the_app_count_whether_or_not_they_were_there_when_the_move_began()
    {
        var late = Window(Third, x: 1000, y: 1200); // e.g. a window opened by a second start during the move

        var kept = WindowDockPolicy.StableWindows(new[] { late }, new Dictionary<object, RectD>());

        Assert.Equal(new[] { late }, kept);
    }

    [Fact]
    public void A_busy_document_blocks_docking_with_a_hint_instead_of_the_marker()
    {
        var over = new PointD(1260, 617);
        var below = new[] { Window(Target) };

        var moving = WindowDockPolicy.Evaluate(Input(over, below, busy: true), WindowDockState.Initial);
        var released = WindowDockPolicy.Release(Input(over, below, busy: true), moving.State, released: true);
        var elsewhere = WindowDockPolicy.Evaluate(Input(new PointD(1400, 900), below, busy: true), moving.State);

        Assert.Equal(WindowDockAction.Blocked, moving.Action);
        Assert.True(moving.ShowsBlockedHint);
        Assert.False(moving.ShowsMarker || moving.IsTranslucent || moving.Docks);
        Assert.False(released.Docks);
        Assert.False(elsewhere.ShowsBlockedHint); // the hint only over a bar
    }

    [Fact]
    public void Ctrl_held_while_moving_hides_the_marker_and_keeps_the_window_opaque()
    {
        var over = new PointD(1260, 617);
        var below = new[] { Window(Target) };
        var docking = WindowDockPolicy.Evaluate(Input(over, below), WindowDockState.Initial);

        var withCtrl = WindowDockPolicy.Evaluate(Input(over, below, ctrl: true), docking.State);
        var releasedCtrl = WindowDockPolicy.Evaluate(Input(over, below), withCtrl.State);

        Assert.True(docking.ShowsMarker && docking.IsTranslucent);
        Assert.Equal(WindowDockAction.Suppressed, withCtrl.Action);
        Assert.False(withCtrl.ShowsMarker || withCtrl.IsTranslucent || withCtrl.ShowsBlockedHint);
        Assert.Same(Target, withCtrl.State.Target); // the bar stays the target: no flicker when Ctrl is released
        Assert.True(releasedCtrl.Docks);
    }

    [Fact]
    public void A_window_without_tabs_never_docks()
    {
        var decision = WindowDockPolicy.Evaluate(Input(new PointD(1260, 617), new[] { Window(Target) }, tabs: 0), WindowDockState.Initial);

        Assert.Equal(WindowDockAction.None, decision.Action);
    }

    [Fact]
    public void Moving_from_one_bar_to_another_switches_the_target()
    {
        var below = new[] { Window(Target), Window(Third, tabs: 1, x: 1000, y: 1200) };

        var d = Moves(WindowDockState.Initial, below, new PointD(1260, 617), new PointD(1100, 1247));

        Assert.Same(Target, d[0].Target);
        Assert.Same(Third, d[1].Target);
        Assert.Equal(0, d[1].Index); // left of the only tab's center
    }

    [Theory]
    [InlineData(2)]
    [InlineData(30)]
    public void Every_insertion_place_of_bars_with_2_to_30_tabs_is_reachable(int count)
    {
        var target = Window(Target, tabs: count);
        target = target with { Bar = target.Bar! with { Bar = new RectD(1050, 600, count * TabWidth, BarHeight) } };
        for (var index = 0; index <= count; index++)
        {
            var x = index == 0 ? target.Bar!.Slots[0].Left + 5 : target.Bar!.Slots[index - 1].Right - 5;
            var decision = Evaluate(new PointD(x, 617), target);
            Assert.True(decision.Docks);
            Assert.Equal(index, decision.Index);
        }
    }

    [Fact]
    public void The_placeholder_shows_the_name_of_one_tab_and_the_number_of_several()
    {
        Assert.Equal("Bericht.pdf", WindowDockPolicy.PlaceholderText(new[] { "Bericht.pdf" }));
        Assert.Equal("2 Tabs", WindowDockPolicy.PlaceholderText(new[] { "a.pdf", "b.pdf" }));
        Assert.Equal("30 Tabs", WindowDockPolicy.PlaceholderText(Enumerable.Range(0, 30).Select(i => $"{i}.pdf").ToList()));
    }

    [Theory]
    [InlineData(new[] { SessionTaskKind.Save }, false, "Speichern läuft, Andocken derzeit nicht möglich")]
    [InlineData(new[] { SessionTaskKind.Print, SessionTaskKind.Save }, false, "Speichern läuft, Andocken derzeit nicht möglich")]
    [InlineData(new[] { SessionTaskKind.Print }, false, "Drucken läuft, Andocken derzeit nicht möglich")]
    [InlineData(new[] { SessionTaskKind.Export }, false, "Export läuft, Andocken derzeit nicht möglich")]
    [InlineData(new SessionTaskKind[0], true, "Dokument wird geöffnet, Andocken derzeit nicht möglich")]
    public void The_hint_names_what_blocks_docking(SessionTaskKind[] running, bool loading, string expected) =>
        Assert.Equal(expected, WindowDockPolicy.BlockedText(running, loading));

    // ---------------------------------------------------------------- covers (decision 98)

    /// <summary>Extended styles as Windows reports them for the windows seen in the bug report.</summary>
    private const int NormalWindow = 0x40100; // WS_EX_APPWINDOW | WS_EX_WINDOWEDGE: a main window of the app
    private const int DiagnosticsOverlay = 0x8080000; // WS_EX_NOACTIVATE | WS_EX_LAYERED: Visual Studio's XAML diagnostics layer
    private const int DragPreview = 0x80800A0; // also WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW

    [Theory]
    [InlineData(NormalWindow, true, true)]
    [InlineData(NormalWindow, false, true)]
    [InlineData(NormalWindow | WindowCovers.ExLayered, true, true)] // a main window made translucent while it is moved
    [InlineData(DiagnosticsOverlay, true, false)]
    [InlineData(DiagnosticsOverlay, false, true)] // non-activating windows of other processes (on-screen keyboard) cover
    [InlineData(WindowCovers.ExNoActivate, true, true)] // not layered: an ordinary popup of the app
    [InlineData(DragPreview, true, false)]
    [InlineData(DragPreview, false, false)]
    public void Only_windows_the_user_sees_and_clicks_cover_a_bar(int extendedStyle, bool ownProcess, bool covers) =>
        Assert.Equal(covers, WindowCovers.IsCover(extendedStyle, ownProcess));

    [Fact]
    public void An_overlay_exactly_over_the_target_hides_its_bar_unless_it_is_left_out()
    {
        // The bug of decision 98: the diagnostics layer has the target's frame and lies right above it in z order.
        var target = Window(Target);
        var overlay = new TabDropWindow(new IntPtr(0x2BE0D90), target.Bounds, null);
        var pointer = new PointD(1260, 617);
        var windows = new[] { (overlay, DiagnosticsOverlay), (target, NormalWindow) };

        Assert.Null(TabBarHitTest.Find(pointer, windows.Select(w => w.Item1).ToList(), Moved));
        var seen = windows.Where(w => WindowCovers.IsCover(w.Item2, ownProcess: true)).Select(w => w.Item1).ToList();
        Assert.Same(Target, TabBarHitTest.Find(pointer, seen, Moved)?.Window);
    }
}
