using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
#if PDFVIEWER_DIAGNOSTICS
using PdfViewer.App.Diagnostics;
#endif
using PdfViewer.Core.Scrolling;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Horizontal scrolling (phase J1, decision 66). WPF has no event for the horizontal wheel: WM_MOUSEHWHEEL (tilt wheels,
/// horizontal and diagonal two-finger gestures of precision touchpads) reaches the window procedure and is dropped. The
/// canvas therefore hooks the window procedure of the window it is shown in (re-hooked when it moves to another window;
/// one hook per window, so it works in every window and after every tab switch, because the canvas stays and only its
/// session changes) and scrolls when the pointer is over the main view. Shift+wheel and the arrow keys scroll
/// horizontally as well; content narrower than the viewport stays centered and does not scroll.
/// </summary>
public sealed partial class PdfCanvas
{
    private HwndSource? _hookedSource;

    /// <summary>View point to display points of a page (UI test).</summary>
    internal Core.PointD ViewToPagePoint(int page, Point viewPoint) => _layout.ToPagePoint(page, ViewToLayout(viewPoint));

    /// <summary>Page rectangle in view coordinates (UI test).</summary>
    internal Rect PageViewRectForTest(int page) => PageViewRect(page);

    /// <summary>The document point at the top center of the viewport, in page coordinates (UI test: view state across windows).</summary>
    internal Core.Sessions.ViewAnchor? TopCenterAnchorForTest =>
        Core.Sessions.ViewAnchoring.Capture(_layout, _offset.X, _offset.Y, new Core.SizeD(_viewport.Width, _viewport.Height), Math.Max(0, CurrentPage)).Anchor;

    private void InitializeHorizontalScrolling() =>
        PresentationSource.AddSourceChangedHandler(this, OnPresentationSourceChanged);

    private void OnPresentationSourceChanged(object sender, SourceChangedEventArgs e)
    {
        _hookedSource?.RemoveHook(WndProc);
        _hookedSource = e.NewSource as HwndSource;
        _hookedSource?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WheelMessage.WmMouseHWheel)
        {
            var m = WheelMessage.Decode(wParam.ToInt64(), lParam.ToInt64());
            handled = HandleHorizontalWheelMessage(m);
#if PDFVIEWER_DIAGNOSTICS
            InputDiagnostics.OnMessage("WM_MOUSEHWHEEL", m.Delta, m.KeyState, handled ? "scrolled horizontally" : "not over the main view");
#endif
        }
#if PDFVIEWER_DIAGNOSTICS
        else if (InputDiagnostics.MessageName(msg) is { } name)
        {
            var m = WheelMessage.Decode(wParam.ToInt64(), lParam.ToInt64());
            InputDiagnostics.OnMessage(name, m.Delta, m.KeyState, "to WPF"); // input diagnosis, debug build only (decision 122)
        }
#endif

        return IntPtr.Zero;
    }

    /// <summary>Scrolls for a WM_MOUSEHWHEEL when the pointer is over the main view; false leaves the message alone.</summary>
    private bool HandleHorizontalWheelMessage(WheelMessage m)
    {
        if (_session is null || !IsVisible || !IsPointerOverView(new Point(m.ScreenX, m.ScreenY)))
        {
            return false;
        }

        ScrollHorizontallyByWheel(m.Delta);
        return true;
    }

    /// <summary>
    /// Whether the screen point (device pixels) is over this view or its scroll bars, and not over the sidebar or
    /// anything lying on top of the view (e.g. the search popup).
    /// </summary>
    private bool IsPointerOverView(Point screen)
    {
        if (_hookedSource?.RootVisual is not UIElement root)
        {
            return false;
        }

        var local = PointFromScreen(screen);
        if (local.X < 0 || local.Y < 0 || local.X > ActualWidth + SystemParameters.VerticalScrollBarWidth || local.Y > ActualHeight + SystemParameters.HorizontalScrollBarHeight)
        {
            return false;
        }

        // InputHitTest follows the rules of mouse routing (IsHitTestVisible, visibility), unlike VisualTreeHelper.HitTest,
        // which would report the invisible loading overlay lying above the view.
        var hit = root.InputHitTest(root.PointFromScreen(screen)) as DependencyObject;
        var area = (Visual?)ScrollOwner ?? this;
        return hit is Visual visual && (visual == area || visual.IsDescendantOf(area));
    }

    /// <summary>
    /// Arrow keys and Home/End of the main view (KeyDown, i.e. after the tool, form and text box shortcuts): Left/Right
    /// scroll horizontally when the content is wider than the viewport, Up/Down by a line, Home/End to the top and the end
    /// of the document (with and without Ctrl). Returns whether the key was used.
    /// </summary>
    private bool HandleScrollKey(Key key)
    {
        if (_session is null || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Shift)) != 0)
        {
            return false;
        }

        switch (key)
        {
            case Key.Left:
                LineLeft();
                return true;
            case Key.Right:
                LineRight();
                return true;
            case Key.Up:
                LineUp();
                return true;
            case Key.Down:
                LineDown();
                return true;
            case Key.Home:
                SetVerticalOffset(0);
                return true;
            case Key.End:
                SetVerticalOffset(double.PositiveInfinity);
                return true;
            default:
                return false;
        }
    }
}
