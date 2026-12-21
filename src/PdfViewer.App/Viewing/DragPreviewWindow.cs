using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Drag preview that follows the cursor during a page drag, also outside the application (Explorer, desktop):
/// the first thumbnail, for several pages stacked with a count badge. A topmost, non-activating, click-through
/// window placed beside the cursor, so it never becomes the drop target itself.
/// </summary>
internal sealed class DragPreviewWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    private const double CursorOffset = 14;

    public DragPreviewWindow(IReadOnlyList<BitmapSource?> thumbnails, int pageCount)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Opacity = 0.85;

        const double width = 90;
        var canvas = new Canvas();
        var stack = Math.Min(3, Math.Max(1, thumbnails.Count));
        double maxRight = 0, maxBottom = 0;
        for (var i = stack - 1; i >= 0; i--)
        {
            var bmp = i < thumbnails.Count ? thumbnails[i] : null;
            var height = bmp is null ? width * 1.41 : width * bmp.PixelHeight / Math.Max(1, bmp.PixelWidth);
            var element = new Border
            {
                Width = width,
                Height = height,
                Background = Theme.DesignTokens.PaperBrush,
                BorderBrush = Theme.DesignTokens.AccentBrush,
                BorderThickness = new Thickness(1.5),
                Child = bmp is null ? null : new Image { Source = bmp, Stretch = Stretch.Uniform },
            };
            Canvas.SetLeft(element, i * 7);
            Canvas.SetTop(element, i * 7);
            canvas.Children.Add(element);
            maxRight = Math.Max(maxRight, (i * 7) + width);
            maxBottom = Math.Max(maxBottom, (i * 7) + height);
        }

        if (pageCount > 1)
        {
            var badge = new Border
            {
                Background = Theme.DesignTokens.AccentBrush,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2, 7, 2),
                Child = new TextBlock { Text = pageCount.ToString(System.Globalization.CultureInfo.CurrentCulture), FontWeight = FontWeights.Bold },
            };
            ((TextBlock)badge.Child).SetResourceReference(TextBlock.ForegroundProperty, Theme.ThemeKeys.TextOnAccent);
            Canvas.SetLeft(badge, maxRight - 18);
            Canvas.SetTop(badge, -8);
            canvas.Children.Add(badge);
        }

        canvas.Width = maxRight + 14;
        canvas.Height = maxBottom + 4;
        canvas.Margin = new Thickness(0, 10, 0, 0);
        Content = canvas;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate) == 0)
            {
                AppLog.Warning(LogCategory.General, "drag preview: could not make the window click-through");
            }
        };
    }

    /// <summary>Moves the window beside the current cursor position (call from GiveFeedback).</summary>
    public void FollowCursor()
    {
        if (!GetCursorPos(out var p))
        {
            return;
        }

        // Screen pixels to DIPs of this window's monitor.
        var source = PresentationSource.FromVisual(this);
        var m = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var dip = m.Transform(new Point(p.X, p.Y));
        Left = dip.X + CursorOffset;
        Top = dip.Y + CursorOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
