namespace PdfViewer.Core.Sessions;

/// <summary>What releasing a moved window right now would do, and what the screen shows meanwhile.</summary>
public enum WindowDockAction
{
    /// <summary>Nothing: no bar under the pointer, no real move with the mouse, an empty window, or Esc.</summary>
    None,

    /// <summary>Over the bar of another window: releasing moves all tabs there (insertion marker, placeholder, translucent window).</summary>
    Dock,

    /// <summary>Over a bar, but a document of the moved window is being saved, exported, printed or opened: no marker, a hint.</summary>
    Blocked,

    /// <summary>Over a bar with Ctrl held: releasing will not dock (no marker, the window stays opaque).</summary>
    Suppressed,
}

/// <summary>
/// What one move remembers between two evaluations.
/// </summary>
/// <param name="Target">The window whose bar was under the pointer last (it keeps it up to <see cref="TabBarHitTest.LeaveTolerance"/>).</param>
/// <param name="Start">Pointer position when the move began (NaN: not known, counts as moved).</param>
/// <param name="Moved">
/// The pointer has moved at least <see cref="WindowDockInput.MinimumMove"/> since the move began: a click on the title
/// bar (also one that lies over another window's bar) never docks.
/// </param>
public sealed record WindowDockState(object? Target, PointD Start, bool Moved)
{
    public static WindowDockState Initial { get; } = new(null, new PointD(double.NaN, double.NaN), Moved: true);
}

/// <summary>Everything the policy looks at for one evaluation.</summary>
/// <param name="Position">Pointer position (physical screen pixels, <c>GetCursorPos</c>).</param>
/// <param name="Windows">The windows at or near the pointer, topmost first, with their tab bars (<see cref="TabBarHitTest"/>).</param>
/// <param name="MovedWindow">The window being moved (never its own target).</param>
/// <param name="Kind">Move or resize (<see cref="WindowMoveTracker"/>).</param>
/// <param name="ByMouse">The move was started with the mouse (title bar), not with Alt+Space.</param>
/// <param name="ControlPressed">Ctrl is held: releasing does not dock.</param>
/// <param name="Busy">A document of the moved window is being saved, exported, printed or still opened.</param>
/// <param name="TabCount">Tabs of the moved window (an empty window never docks).</param>
/// <param name="MinimumMove">How far (physical pixels) the pointer must move from where the move began before it can dock (the system drag distance).</param>
public sealed record WindowDockInput(
    PointD Position,
    IReadOnlyList<TabDropWindow> Windows,
    object MovedWindow,
    WindowMoveKind Kind,
    bool ByMouse,
    bool ControlPressed,
    bool Busy,
    int TabCount,
    double MinimumMove = 0);

/// <summary>Result of one evaluation.</summary>
/// <param name="Action">What releasing now would do.</param>
/// <param name="Target">The window whose bar is under the pointer (also for <see cref="WindowDockAction.Blocked"/> and <see cref="WindowDockAction.Suppressed"/>), or null.</param>
/// <param name="Index">Insertion position in the target bar (0..Count), or -1.</param>
/// <param name="State">Hysteresis for the next evaluation.</param>
public readonly record struct WindowDockDecision(WindowDockAction Action, object? Target, int Index, WindowDockState State)
{
    /// <summary>Releasing now moves the tabs into <see cref="Target"/> at <see cref="Index"/>.</summary>
    public bool Docks => Action == WindowDockAction.Dock;

    /// <summary>The target bar shows the insertion marker with the placeholder.</summary>
    public bool ShowsMarker => Action == WindowDockAction.Dock;

    /// <summary>The moved window is drawn translucent (about 60 %), so the marker shows through it.</summary>
    public bool IsTranslucent => Action == WindowDockAction.Dock;

    /// <summary>The hint "Speichern läuft, Andocken derzeit nicht möglich" is shown at the target bar.</summary>
    public bool ShowsBlockedHint => Action == WindowDockAction.Blocked;

    public static WindowDockDecision Nothing(WindowDockState state) => new(WindowDockAction.None, null, -1, state);
}

/// <summary>
/// Docking a whole window onto the tab bar of another window of the app (phase J5.5, decision 88): moved by its title
/// bar and released with the pointer over that bar, all its tabs go there and the window disappears. Pure logic without
/// WPF and Win32; the app feeds the pointer, the windows near it in z order (<see cref="TabDropWindow"/>), the kind of
/// the move loop and the keys, and shows or carries out the decision.
/// <list type="bullet">
/// <item><b>Trigger:</b> only a real move with the mouse (<see cref="WindowMoveKind.Move"/>, <c>ByMouse</c>); resizing at
/// the edges and moving with the keyboard never dock. A window without tabs never docks.</item>
/// <item><b>Target:</b> <see cref="TabBarHitTest"/>, the same hit test as for a torn-off tab: the pointer position
/// decides (inside the bar or 8 DIP around it, z order, the moved window excluded), not the overlap of the windows.</item>
/// <item><b>Hysteresis:</b> the bar hit last stays the target up to 12 DIP around it. A click on the title bar never
/// docks: the pointer must first move the system drag distance (<see cref="WindowDockState.Moved"/>); after that a bar
/// counts wherever it lies, also one that was under the title bar when it was grabbed (the marker shows it, Ctrl
/// prevents it).</item>
/// <item><b>Covers:</b> while Windows moves a window, the shell shows windows of its own (the snap bar at the top of
/// the screen, snap previews). Only windows that were already there when the move began cover a bar
/// (<see cref="StableWindows"/>); bars of the app always count.</item>
/// <item><b>Ctrl</b> (held while moving or when releasing) prevents docking; a <b>busy</b> document of the moved window
/// blocks it (hint instead of the marker); <b>Esc</b> ends the loop without docking.</item>
/// </list>
/// </summary>
public static class WindowDockPolicy
{
    /// <summary>Opacity of the moved window while releasing would dock it (0..1).</summary>
    public const double TranslucentOpacity = 0.6;

    /// <summary>The move loop began at <paramref name="position"/>: nothing docks before the pointer has moved.</summary>
    public static WindowDockState Begin(PointD position) => new(null, position, Moved: double.IsNaN(position.X));

    /// <summary>The pointer moved, or a key or the windows changed: what releasing now would do.</summary>
    public static WindowDockDecision Evaluate(WindowDockInput input, WindowDockState state)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(state);
        if (input.Kind != WindowMoveKind.Move || !input.ByMouse || input.TabCount <= 0)
        {
            return WindowDockDecision.Nothing(state with { Target = null });
        }

        var moved = state.Moved || HasMoved(state.Start, input.Position, input.MinimumMove);
        var hit = moved ? TabBarHitTest.Find(input.Position, input.Windows, input.MovedWindow, state.Target) : null;
        if (hit is null)
        {
            return WindowDockDecision.Nothing(state with { Target = null, Moved = moved });
        }

        var next = state with { Target = hit.Window, Moved = true };
        var action = input.Busy ? WindowDockAction.Blocked
            : input.ControlPressed ? WindowDockAction.Suppressed
            : WindowDockAction.Dock;
        return new WindowDockDecision(action, hit.Window, hit.Index, next);
    }

    /// <summary>
    /// The windows that may cover a bar while a window is moved: every window with a bar (the app's), and any other
    /// window only if it was there with the same frame when the move began (<paramref name="atStart"/>). Windows the
    /// shell shows only during the move (snap bar, snap previews) and windows that moved meanwhile are left out.
    /// </summary>
    public static IReadOnlyList<TabDropWindow> StableWindows(IReadOnlyList<TabDropWindow> windows, IReadOnlyDictionary<object, RectD> atStart)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(atStart);
        return windows.Where(w => w.Bar is not null || (atStart.TryGetValue(w.Id, out var bounds) && bounds == w.Bounds)).ToList();
    }

    private static bool HasMoved(PointD start, PointD position, double minimum) =>
        double.IsNaN(start.X) || Math.Max(Math.Abs(position.X - start.X), Math.Abs(position.Y - start.Y)) >= minimum;

    /// <summary>
    /// The loop ended (WM_EXITSIZEMOVE): <paramref name="released"/> is false when it was canceled (Esc). Docks only when
    /// released over a bar without Ctrl and nothing is busy.
    /// </summary>
    public static WindowDockDecision Release(WindowDockInput input, WindowDockState state, bool released) =>
        released ? Evaluate(input, state) : WindowDockDecision.Nothing(WindowDockState.Initial);

    /// <summary>The placeholder in the target bar: the tab's name for one tab, else the number ("3 Tabs").</summary>
    public static string PlaceholderText(IReadOnlyList<string> tabNames)
    {
        ArgumentNullException.ThrowIfNull(tabNames);
        return tabNames.Count == 1 ? tabNames[0] : $"{tabNames.Count} Tabs";
    }

    /// <summary>
    /// The hint over a target bar while a document of the moved window is busy: the first running kind decides
    /// (save before print before export), a document still opening otherwise.
    /// </summary>
    public static string BlockedText(IReadOnlyCollection<SessionTaskKind> running, bool loading)
    {
        ArgumentNullException.ThrowIfNull(running);
        var what = running.Contains(SessionTaskKind.Save) ? "Speichern läuft"
            : running.Contains(SessionTaskKind.Print) ? "Drucken läuft"
            : running.Contains(SessionTaskKind.Export) ? "Export läuft"
            : loading ? "Dokument wird geöffnet"
            : "Speichern läuft";
        return what + ", Andocken derzeit nicht möglich";
    }
}
