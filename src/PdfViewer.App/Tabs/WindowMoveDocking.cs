using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Tabs;

/// <summary>
/// Docking a whole window onto another window's tab bar (phase J5.5, decision 88): hooks the window procedure of one
/// <see cref="MainWindow"/> and follows Windows' own modal move loop (title bar, also a maximized window that Windows
/// restores while it is dragged). The messages go to <see cref="WindowMoveTracker"/> (move or resize, mouse or keyboard),
/// every evaluation to <see cref="WindowDockPolicy"/> with the pointer (<c>GetCursorPos</c>, physical pixels), the
/// windows near it in z order (<see cref="MainWindow.TabDropWindowsAt"/>, the same list a dragged tab uses), Ctrl and
/// whether a document of this window is busy.
/// <para>
/// Feedback while moving: the target bar shows the insertion marker with a placeholder ("3 Tabs" or the tab's name) and
/// this window turns translucent (60 %, so the marker shows through it); a busy document shows a hint instead, on this
/// window's bar right below the pointer, and no marker. Evaluated
/// on every WM_MOVING and by a timer every 25 ms (Ctrl pressed or released while the pointer rests, windows changing
/// below); the target window is never activated before release, and nothing is redrawn unless it changed.
/// </para>
/// <para>
/// Released or canceled: Windows sends WM_EXITSIZEMOVE in both cases and has already put the window back after Esc. The
/// loop ends on button-up when released, so the primary button still being down (or Esc being down) at that moment
/// means canceled. Either way every marker disappears.
/// </para>
/// Real moves read the cursor and the keys; the scripted UI test feeds synthetic values (<see cref="Input"/>) through
/// the same code.
/// </summary>
internal sealed class WindowMoveDocking
{
    /// <summary>How often the decision is renewed while the pointer rests (ms).</summary>
    private const int TimerIntervalMilliseconds = 25;

    private readonly MainWindow _window;
    private readonly WindowMoveTracker _tracker = new();
    private WindowDockState _state = WindowDockState.Initial;
    private DispatcherTimer? _timer;
    private static readonly IReadOnlyDictionary<object, RectD> EmptyCovers = new Dictionary<object, RectD>();

    private IReadOnlyDictionary<object, RectD> _coversAtStart = EmptyCovers;
    private TabStrip? _feedbackStrip;
    private bool _hintShown;
    private bool _translucent;

    public WindowMoveDocking(MainWindow window) => _window = window;

    /// <summary>The pointer and keys of a move: the real ones, or synthetic ones in the UI test.</summary>
    internal MoveInput Input { get; set; } = MoveInput.Native;

    /// <summary>What releasing now would do (while moving).</summary>
    public WindowDockDecision Decision { get; private set; } = WindowDockDecision.Nothing(WindowDockState.Initial);

    /// <summary>What the last loop ended with (UI test, log).</summary>
    public WindowDockDecision LastResult { get; private set; } = WindowDockDecision.Nothing(WindowDockState.Initial);

    /// <summary>A move or resize loop of this window is running.</summary>
    public bool IsMoving => _tracker.IsInLoop;

    /// <summary>The loop is a real move with the mouse (UI test).</summary>
    public bool IsMouseMove => _tracker.IsMouseMove;

    /// <summary>Longest evaluation on the UI thread so far (ms; UI test, README).</summary>
    public double MaxEvaluateMilliseconds { get; private set; }

    /// <summary>Hooks the window procedure (once the window has a handle).</summary>
    public void Attach(HwndSource? source) => source?.AddHook(WndProc);

    /// <summary>One window message (also the UI test's synthetic sequence).</summary>
    internal void OnMessage(int message, long wParam)
    {
        switch (_tracker.OnMessage(message, wParam))
        {
            case WindowMoveEvent.Started:
                Begin();
                break;
            case WindowMoveEvent.Moved:
                Update();
                break;
            case WindowMoveEvent.Ended:
                End();
                break;
        }
    }

    /// <summary>Renews the decision now (the timer's work; the UI test after changing a synthetic key).</summary>
    internal void Refresh()
    {
        if (_tracker.IsMouseMove)
        {
            Update();
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_translucent && NativeWindows.KeepLayeredStyle(msg, wParam, lParam))
        {
            handled = true; // WPF would remove the layered style again (NativeWindows.KeepLayeredStyle)
            return IntPtr.Zero;
        }

        OnMessage(msg, wParam.ToInt64());
        return IntPtr.Zero;
    }

    /// <summary>
    /// WM_ENTERSIZEMOVE: remembers where the pointer started (a click never docks) and which windows the user sees now
    /// (only those cover a bar; the shell's snap bar and previews appear only during the move).
    /// </summary>
    private void Begin()
    {
        var pointer = Input.Position();
        _state = WindowDockPolicy.Begin(pointer);
        _coversAtStart = _tracker.IsMouseMove ? MainWindow.VisibleWindowsSnapshot() : EmptyCovers;
        Decision = WindowDockDecision.Nothing(_state);
        if (_tracker.IsMouseMove && ReferenceEquals(Input, MoveInput.Native))
        {
            _timer ??= CreateTimer();
            _timer.Start();
        }
    }

    /// <summary>WM_MOVING or the timer: what releasing now would do, and show it.</summary>
    private void Update()
    {
        var sw = Stopwatch.StartNew();
        if (CurrentInput() is not { } input)
        {
            return;
        }

        Decision = WindowDockPolicy.Evaluate(input, _state);
        _state = Decision.State;
        Show(Decision, input.Position);
        MaxEvaluateMilliseconds = Math.Max(MaxEvaluateMilliseconds, sw.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// WM_EXITSIZEMOVE: released over a bar without Ctrl and nothing busy → all tabs move there, right after the loop has
    /// returned (not inside the window procedure of the ending loop); Esc or anywhere else → nothing, the window stays
    /// where Windows put it. The marker disappears at once; the window stays translucent until it is gone, or opaque again
    /// when the tabs could not be moved.
    /// </summary>
    private void End()
    {
        _timer?.Stop();
        var released = Input.Released();
        var input = CurrentInput();
        var moved = _state.Moved;
        var result = input is not null ? WindowDockPolicy.Release(input, _state, released) : WindowDockDecision.Nothing(WindowDockState.Initial);
        _state = WindowDockState.Initial;
        Decision = WindowDockDecision.Nothing(_state);
        LastResult = result;
        LastTransfer = null;
        var docking = result.Docks && result.Target is MainWindow;
        HideFeedback(keepTranslucent: docking);
        if (_tracker.Kind == WindowMoveKind.Move)
        {
            AppLog.Info(LogCategory.General, FormattableString.Invariant(
                $"tabs: window move ended ({(released ? "released" : "canceled")}, {(_tracker.ByMouse ? "mouse" : "keyboard")}, moved {moved || result.State.Moved}): {result.Action} at {result.Index}, slowest evaluation {MaxEvaluateMilliseconds:F1} ms"));
            if (_tracker.ByMouse && !docking && input is not null)
            {
                AppLog.Info(LogCategory.Document, "tabs: windows at the release point: " + Describe(input));
            }
        }

        _coversAtStart = EmptyCovers;

        if (docking && result.Target is MainWindow target)
        {
            var synthetic = !ReferenceEquals(Input, MoveInput.Native);
            _window.Dispatcher.BeginInvoke(() =>
            {
                LastTransfer = _window.MoveAllTabsTo(target, result.Index, activate: !synthetic);
                if (LastTransfer.Value.Outcome != TabTransferOutcome.Moved)
                {
                    SetTranslucent(false); // the window stays: fully visible again
                }
            });
        }
    }

    /// <summary>What the dock after the last release did (null until it ran; UI test).</summary>
    public TabTransferResult? LastTransfer { get; private set; }

    /// <summary>
    /// Marker and placeholder on the target bar (dock) and this window translucent; or, while blocked, the hint on this
    /// window's own bar right below the pointer (the target bar lies under this opaque window there).
    /// </summary>
    private void Show(WindowDockDecision decision, PointD pointer)
    {
        var strip = decision.ShowsMarker && decision.Target is MainWindow target ? target.TabBar : null;
        if (!ReferenceEquals(strip, _feedbackStrip))
        {
            _feedbackStrip?.HideDockPlaceholder();
            _feedbackStrip = strip;
        }

        strip?.ShowDockPlaceholder(decision.Index, _window.DockPlaceholderText);
        if (decision.ShowsBlockedHint)
        {
            _window.TabBar.ShowDockHint(_window.DockBlockedText, pointer);
            _hintShown = true;
        }
        else if (_hintShown)
        {
            _window.TabBar.HideDockHint();
            _hintShown = false;
        }

        SetTranslucent(decision.IsTranslucent);
    }

    private void HideFeedback(bool keepTranslucent = false)
    {
        _feedbackStrip?.HideDockPlaceholder();
        _feedbackStrip = null;
        if (_hintShown)
        {
            _window.TabBar.HideDockHint();
            _hintShown = false;
        }

        if (!keepTranslucent)
        {
            SetTranslucent(false);
        }
    }

    /// <summary>Forgets the slowest evaluation so far (UI test: measured without the first, which compiles the code).</summary>
    internal void ResetTimingForTest() => MaxEvaluateMilliseconds = 0;

    private void SetTranslucent(bool translucent)
    {
        if (translucent == _translucent)
        {
            return;
        }

        _translucent = translucent;
        NativeWindows.SetOpacity(NativeWindows.Handle(_window), translucent ? WindowDockPolicy.TranslucentOpacity : 1);
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(TimerIntervalMilliseconds) };
        timer.Tick += (_, _) =>
        {
            if (_tracker.IsMouseMove)
            {
                Update();
            }
            else
            {
                timer.Stop();
            }
        };
        return timer;
    }

    private WindowDockInput? CurrentInput()
    {
        var pointer = Input.Position();
        if (double.IsNaN(pointer.X))
        {
            return null;
        }

        var hwnd = NativeWindows.Handle(_window);
        return new WindowDockInput(
            pointer,
            WindowDockPolicy.StableWindows(MainWindow.TabDropWindowsAt(pointer), _coversAtStart),
            _window,
            _tracker.Kind,
            _tracker.ByMouse,
            Input.ControlDown(),
            _window.IsDockBlocked,
            _window.TabsManager.Count,
            SystemParameters.MinimumHorizontalDragDistance * NativeWindows.DpiScale(hwnd));
    }

    /// <summary>
    /// Diagnostic log line for a mouse move that did not dock: the pointer and the windows at it as the hit test saw them
    /// (and those left out because the shell showed them only during the move), so a report can be explained.
    /// </summary>
    private string Describe(WindowDockInput input)
    {
        var parts = new List<string> { FormattableString.Invariant($"pointer {input.Position.X:F0},{input.Position.Y:F0}") };
        var seen = input.Windows;
        foreach (var w in MainWindow.TabDropWindowsAt(input.Position))
        {
            var name = w.Id switch
            {
                MainWindow m when ReferenceEquals(m, _window) => "this window",
                MainWindow m => $"window \"{m.Title}\"",
                IntPtr h => "[" + NativeWindows.ClassName(h) + "]",
                _ => w.Id.ToString() ?? "?",
            };
            var bar = w.Bar is { } b ? FormattableString.Invariant($" bar {b.Bar.Left:F0},{b.Bar.Top:F0} {b.Bar.Width:F0}x{b.Bar.Height:F0} scale {b.Scale}") : string.Empty;
            var skipped = seen.Any(s => Equals(s.Id, w.Id)) ? string.Empty : " (shown or moved during the move: no cover)";
            parts.Add(FormattableString.Invariant($"{name} {w.Bounds.Left:F0},{w.Bounds.Top:F0} {w.Bounds.Width:F0}x{w.Bounds.Height:F0}{bar}{skipped}"));
        }

        return string.Join("; ", parts);
    }

    /// <summary>Where a move reads the pointer and the keys from.</summary>
    /// <param name="Position">Pointer position (physical screen pixels).</param>
    /// <param name="ControlDown">Ctrl is held.</param>
    /// <param name="Released">At the end of the loop: the button went up (false: still down, or Esc, i.e. canceled).</param>
    internal sealed record MoveInput(Func<PointD> Position, Func<bool> ControlDown, Func<bool> Released)
    {
        public static MoveInput Native { get; } = new(
            NativeWindows.CursorPosition,
            NativeWindows.IsControlDown,
            () => !NativeWindows.IsPrimaryButtonDown() && !NativeWindows.IsEscapeDown());
    }
}
