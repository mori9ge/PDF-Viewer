using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using PdfViewer.Core;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Horizontal scrolling (phase J1): real WM_MOUSEHWHEEL messages sent to the window procedure (tilt wheel notch and
/// touchpad deltas), Shift+wheel, diagonal touchpad gestures (interleaved vertical and horizontal deltas), a gesture
/// over the sidebar, arrow keys and Home/End through the real key routing, the zoom anchor, narrow content, a rotated
/// page in a second tab, the tab switch and a new window. WM_MOUSEWHEEL cannot be sent the same way (WPF routes it to
/// the element under the real mouse pointer), so vertical deltas are raised as WPF wheel event pairs.
/// </summary>
internal sealed partial class UiTest
{
    private const int WmMouseHWheel = 0x020E;

    private async Task HorizontalScrollScenarioAsync()
    {
        // Screen coordinates travel as 16-bit values in the message: keep the off-screen window within their range.
        var savedLeft = _window.Left;
        _window.Left = -10000;
        InputDiagnostics.Reset();
        try
        {
            await _window.OpenFileForTestAsync(_firstPdf!);
            _window.SetScrollSettingsForTest(100, 100, smooth: false);
            Canvas.SetZoom(3.0);
            Canvas.GoToPage(4);
            await WaitIdleAsync();
            var scroller = (ScrollViewer)Canvas.ScrollOwner!;
            Log(Inv($"hscroll 300 %: extent {Canvas.ExtentWidth:F0}, viewport {Canvas.ViewportWidth:F0}, offset {Canvas.HorizontalOffset:F0}, max {Canvas.ExtentWidth - Canvas.ViewportWidth:F0}, horizontal scroll bar {scroller.ComputedHorizontalScrollBarVisibility}"));
            await MeasureHorizontalWheelAsync(_window, "first tab");

            // Shift+wheel: one notch away from the user scrolls to the left.
            Canvas.SetHorizontalOffset(Canvas.ExtentWidth / 2);
            var (x, y) = (Canvas.HorizontalOffset, Canvas.VerticalOffset);
            Canvas.HandleWheel(120, ModifierKeys.Shift);
            await WaitWheelSettledAsync();
            Log(Inv($"hscroll Shift+wheel +120: dx {Canvas.HorizontalOffset - x:F1}, dy {Canvas.VerticalOffset - y:F1}"));

            // Diagonal touchpad gesture: vertical and horizontal deltas interleaved, as Windows sends them.
            (x, y) = (Canvas.HorizontalOffset, Canvas.VerticalOffset);
            var center = new Point(Canvas.ActualWidth / 2, Canvas.ActualHeight / 2);
            for (var i = 0; i < 20; i++)
            {
                RaiseWheel(Canvas, -6);
                SendHorizontalWheel(_window, 6, center);
            }

            await RenderFrameAsync();
            Log(Inv($"hscroll diagonal 20 x (v -6, h +6): dx {Canvas.HorizontalOffset - x:F1}, dy {Canvas.VerticalOffset - y:F1}"));

            // Over the sidebar the main view does not move.
            x = Canvas.HorizontalOffset;
            var overSidebar = Thumbnails.TranslatePoint(new Point(Thumbnails.ActualWidth / 2, 60), Canvas);
            SendHorizontalWheel(_window, 120, overSidebar);
            await RenderFrameAsync();
            Log(Inv($"hscroll over the sidebar: dx {Canvas.HorizontalOffset - x:F1}"));

            // Keys through the real routing (canvas focused): arrows left/right, Home/End.
            x = Canvas.HorizontalOffset;
            RaiseKey(Key.Right);
            var right = Canvas.HorizontalOffset - x;
            x = Canvas.HorizontalOffset;
            RaiseKey(Key.Left);
            var left = Canvas.HorizontalOffset - x;
            x = Canvas.HorizontalOffset;
            RaiseKey(Key.End);
            var endPage = Canvas.CurrentPage + 1;
            var endDx = Canvas.HorizontalOffset - x;
            RaiseKey(Key.Home);
            Log(Inv($"hscroll keys: Right dx {right:F1}, Left dx {left:F1}, End -> page {endPage} (dx {endDx:F1}), Home -> page {Canvas.CurrentPage + 1}, offset x {Canvas.HorizontalOffset:F0}"));

            // Zoom anchored at a point in the right part of the view: that document point stays under the pointer.
            Canvas.GoToPage(4);
            Canvas.SetHorizontalOffset(Canvas.ExtentWidth / 3);
            var anchor = new Point(Canvas.ActualWidth * 0.8, Canvas.ActualHeight * 0.4);
            var page = Canvas.Layout.GetPageIndexAt(anchor.Y + Canvas.VerticalOffset);
            var pagePoint = Canvas.ViewToPagePoint(page, anchor);
            Canvas.ZoomAt(1.25, anchor);
            var after = Canvas.PageToViewPoint(page, pagePoint);
            Log(Inv($"hscroll zoom anchor at 80 % width: moved by ({after.X - anchor.X:F2}, {after.Y - anchor.Y:F2}) DIP, zoom {Canvas.Zoom:P0}"));

            // Narrow content: centered, no horizontal scrolling.
            Canvas.SetZoom(0.5);
            await WaitIdleAsync();
            x = Canvas.HorizontalOffset;
            SendHorizontalWheel(_window, 360, center);
            Canvas.HandleWheel(-120, ModifierKeys.Shift);
            RaiseKey(Key.Right);
            await RenderFrameAsync();
            var pageRect = Canvas.PageViewRectForTest(4);
            Log(Inv($"hscroll 50 % (narrow): offset {x:F1} -> {Canvas.HorizontalOffset:F1}, page margins left {pageRect.Left:F1} / right {Canvas.ActualWidth - pageRect.Right:F1}, horizontal scroll bar {scroller.ComputedHorizontalScrollBarVisibility}"));

            // A rotated page in a second tab, then back to the first tab.
            var rotated = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "rotated.pdf");
            if (File.Exists(rotated))
            {
                await _window.OpenFilesHereAsync(new[] { rotated });
                Canvas.SetZoom(3.0);
                Canvas.GoToPage(1);
                await WaitIdleAsync();
                var size = Session.PageSizes[1];
                Log(Inv($"hscroll rotated tab: page 2 displayed {size.Width:F0}x{size.Height:F0} pt (landscape {size.Width > size.Height}), extent {Canvas.ExtentWidth:F0}"));
                await MeasureHorizontalWheelAsync(_window, "rotated page, second tab");
                _window.HandleTabShortcut(Key.Tab, ModifierKeys.Control);
                await WaitIdleAsync();
                Canvas.SetZoom(3.0);
                await MeasureHorizontalWheelAsync(_window, "after the tab switch");
            }

            // A new window of the same process.
            var second = _window.OpenNewWindow();
            await second.OpenFilesHereAsync(new[] { _firstPdf! });
            await RenderFrameAsync();
            second.Canvas.SetZoom(3.0);
            await WaitIdleAsync();
            await MeasureHorizontalWheelAsync(second, "new window");
            second.DiscardAllTabsForTest();
            second.Close();
            await RenderFrameAsync();

            Log("hscroll messages and events: " + InputDiagnostics.Summary());
        }
        finally
        {
            _window.Left = savedLeft;
            _window.SetScrollSettingsForTest(100, 100, smooth: true);
        }
    }

    /// <summary>One tilt-wheel notch to the right, then a touchpad swipe to the left as ten small deltas.</summary>
    private async Task MeasureHorizontalWheelAsync(MainWindow window, string name)
    {
        var canvas = window.Canvas;
        canvas.SetHorizontalOffset((canvas.ExtentWidth - canvas.ViewportWidth) / 2);
        var center = new Point(canvas.ActualWidth / 2, canvas.ActualHeight / 2);
        var x = canvas.HorizontalOffset;
        SendHorizontalWheel(window, 120, center);
        await WaitWheelSettledAsync();
        var notch = canvas.HorizontalOffset - x;
        x = canvas.HorizontalOffset;
        for (var i = 0; i < 10; i++)
        {
            SendHorizontalWheel(window, -12, center);
        }

        await RenderFrameAsync();
        Log(Inv($"hscroll WM_MOUSEHWHEEL ({name}): notch +120 dx {notch:F1} DIP, 10 x delta -12 dx {canvas.HorizontalOffset - x:F1} DIP"));
    }

    /// <summary>Sends WM_MOUSEHWHEEL to the window like Windows does: delta in the high word, screen position in lParam.</summary>
    private static void SendHorizontalWheel(MainWindow window, int delta, Point canvasPoint)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var screen = window.Canvas.PointToScreen(canvasPoint);
        var wParam = (nint)(uint)((delta & 0xFFFF) << 16);
        var lParam = (nint)((((int)Math.Round(screen.Y) & 0xFFFF) << 16) | ((int)Math.Round(screen.X) & 0xFFFF));
        _ = SendMessage(hwnd, WmMouseHWheel, wParam, lParam);
    }

    /// <summary>Raises PreviewKeyDown and KeyDown on the canvas (route from the window, through the ScrollViewer).</summary>
    private void RaiseKey(Key key)
    {
        var source = PresentationSource.FromVisual(Canvas)!;
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        Canvas.RaiseEvent(preview);
        var bubble = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent, Handled = preview.Handled };
        Canvas.RaiseEvent(bubble);
    }

    private static string Inv(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);
}
