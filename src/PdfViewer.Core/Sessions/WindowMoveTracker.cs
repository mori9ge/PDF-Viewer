namespace PdfViewer.Core.Sessions;

/// <summary>What Windows' modal size/move loop of a window does.</summary>
public enum WindowMoveKind
{
    /// <summary>Not known (yet), or no loop.</summary>
    None,

    /// <summary>The window is moved (title bar, Alt+Space → Verschieben).</summary>
    Move,

    /// <summary>The window is resized at an edge or corner.</summary>
    Size,
}

/// <summary>What a window message meant for the move loop.</summary>
public enum WindowMoveEvent
{
    /// <summary>Nothing for the loop.</summary>
    None,

    /// <summary>The loop began (WM_ENTERSIZEMOVE).</summary>
    Started,

    /// <summary>The window is being moved (WM_MOVING of a move loop).</summary>
    Moved,

    /// <summary>The loop ended (WM_EXITSIZEMOVE): released, or canceled with Esc.</summary>
    Ended,
}

/// <summary>
/// Follows Windows' modal size/move loop of one window from its messages (decision 88), without Win32 calls: the app
/// passes every message id and wParam its window procedure sees. Distinguishes a real move (WM_SYSCOMMAND SC_MOVE, or
/// the first WM_MOVING) from resizing at the edges (SC_SIZE, WM_SIZING), and a move with the mouse (SC_MOVE plus a
/// hit-test code, as the title bar and <c>Window.DragMove</c> send it, 0xF012) from one with the keyboard (Alt+Space →
/// Verschieben, plain SC_MOVE 0xF010). A maximized window dragged at its title bar is a mouse move: Windows restores it
/// during the loop and moves it on, so the same rule applies afterwards.
/// </summary>
public sealed class WindowMoveTracker
{
    public const int WmSysCommand = 0x0112;
    public const int WmSizing = 0x0214;
    public const int WmMoving = 0x0216;
    public const int WmEnterSizeMove = 0x0231;
    public const int WmExitSizeMove = 0x0232;

    /// <summary>SC_SIZE; the low four bits carry the edge (WMSZ_*) when it was started with the mouse.</summary>
    public const int ScSize = 0xF000;

    /// <summary>SC_MOVE; the low four bits carry the hit-test code (HTCAPTION = 2) when it was started with the mouse.</summary>
    public const int ScMove = 0xF010;

    private WindowMoveKind _pendingKind;
    private bool _pendingByMouse;

    /// <summary>Between WM_ENTERSIZEMOVE and WM_EXITSIZEMOVE.</summary>
    public bool IsInLoop { get; private set; }

    /// <summary>Move or resize of the current (or last) loop.</summary>
    public WindowMoveKind Kind { get; private set; }

    /// <summary>The current (or last) loop was started with the mouse.</summary>
    public bool ByMouse { get; private set; }

    /// <summary>A loop is running and it is a real move with the mouse: the only kind that may dock a window.</summary>
    public bool IsMouseMove => IsInLoop && Kind == WindowMoveKind.Move && ByMouse;

    /// <summary>Feeds one window message; returns what it meant for the loop.</summary>
    public WindowMoveEvent OnMessage(int message, long wParam)
    {
        switch (message)
        {
            case WmSysCommand:
                var command = (int)(wParam & 0xFFF0);
                var byMouse = (wParam & 0x000F) != 0;
                (_pendingKind, _pendingByMouse) = command switch
                {
                    ScMove => (WindowMoveKind.Move, byMouse),
                    ScSize => (WindowMoveKind.Size, byMouse),
                    _ => (WindowMoveKind.None, false),
                };
                return WindowMoveEvent.None;

            case WmEnterSizeMove:
                IsInLoop = true;
                Kind = _pendingKind;
                ByMouse = _pendingByMouse;
                _pendingKind = WindowMoveKind.None;
                _pendingByMouse = false;
                return WindowMoveEvent.Started;

            case WmMoving when IsInLoop:
                if (Kind == WindowMoveKind.None)
                {
                    Kind = WindowMoveKind.Move; // no system command seen: a move, but not known to be by mouse
                }

                return Kind == WindowMoveKind.Move ? WindowMoveEvent.Moved : WindowMoveEvent.None;

            case WmSizing when IsInLoop:
                if (Kind == WindowMoveKind.None)
                {
                    Kind = WindowMoveKind.Size;
                }

                return WindowMoveEvent.None;

            case WmExitSizeMove when IsInLoop:
                IsInLoop = false;
                return WindowMoveEvent.Ended;

            default:
                return WindowMoveEvent.None;
        }
    }
}
