using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Mouse wheel diagnosis (E1): how many DIPs one notch (delta 120) scrolls in the main view and in the sidebar, and
/// whether one wheel event is processed more than once. Events are raised like WPF's input manager does: the
/// tunneling PreviewMouseWheel first, then the bubbling MouseWheel with the same Handled state.
/// </summary>
internal sealed partial class UiTest
{
    private async Task ScrollSpeedScenarioAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        _window.SetScrollSettingsForTest(100, 100, smooth: true);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(20);
        await WaitIdleAsync();

        Log(string.Create(CultureInfo.InvariantCulture, $"wheel: SystemParameters.WheelScrollLines {SystemParameters.WheelScrollLines}"));
        await MeasureWheelAsync("main view", Canvas, () => Canvas.VerticalOffset, () => Canvas.WheelScrollSteps);
        await MeasureWheelAsync("sidebar", Thumbnails, () => Thumbnails.VerticalOffset, () => Thumbnails.WheelScrollSteps);

        // The main view follows nothing the sidebar does; the sidebar only follows the main view's current page.
        var mainBefore = Canvas.VerticalOffset;
        RaiseWheel(Thumbnails, -120);
        await WaitWheelSettledAsync();
        Log(string.Create(CultureInfo.InvariantCulture, $"wheel: notch over the sidebar moved the main view by {Canvas.VerticalOffset - mainBefore:F1} DIP"));

        // Easing: three quick notches add up to one target; the scroll position is a real offset in every frame.
        var start = Canvas.VerticalOffset;
        RaiseWheel(Canvas, -120);
        RaiseWheel(Canvas, -120);
        RaiseWheel(Canvas, -120);
        var target = Canvas.WheelTargetOffset;
        await RenderFrameAsync();
        var during = Canvas.VerticalOffset;
        await WaitWheelSettledAsync();
        Log(string.Create(CultureInfo.InvariantCulture,
            $"wheel easing: 3 quick notches target {target - start:F1} DIP, after one frame {during - start:F1} DIP, settled {Canvas.VerticalOffset - start:F1} DIP"));

        // Speed limits and fast mode (Shift is simulated through the factor: 3 x 100 %), easing off.
        _window.SetScrollSettingsForTest(25, 25, smooth: false);
        await MeasureNotchAsync("main view 25 %");
        _window.SetScrollSettingsForTest(300, 300, smooth: false);
        await MeasureNotchAsync("main view 300 %");
        _window.SetScrollSettingsForTest(100, 100, smooth: true);

        // Screenshots of the settings window, both categories (off-screen, non-modal; settings are not written in the test).
        var dialog = Settings.SettingsWindow.CreateForTest();
        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = -20000;
        dialog.ShowActivated = false;
        dialog.Show();
        dialog.SelectPageForTest(Core.Settings.SettingsPages.Display);
        await RenderFrameAsync();
        CaptureElement((FrameworkElement)dialog.Content, "70-settings-display");
        dialog.SelectPageForTest(Core.Settings.SettingsPages.General);
        await RenderFrameAsync();
        CaptureElement((FrameworkElement)dialog.Content, "71-settings-general");
        Log($"settings window: page \"{dialog.CurrentPageForTest}\", size {dialog.ActualWidth:F0}x{dialog.ActualHeight:F0}");
        dialog.Close();
    }

    private async Task MeasureNotchAsync(string name)
    {
        var before = Canvas.VerticalOffset;
        RaiseWheel(Canvas, -120);
        await RenderFrameAsync();
        Log(string.Create(CultureInfo.InvariantCulture, $"wheel {name}: one notch {Canvas.VerticalOffset - before:F1} DIP (no easing: immediate)"));
    }

    private async Task MeasureWheelAsync(string name, FrameworkElement target, Func<double> offset, Func<int> steps)
    {
        // One notch down.
        var before = offset();
        var stepsBefore = steps();
        RaiseWheel(target, -120);
        await RenderFrameAsync();
        await WaitWheelSettledAsync(); // the easing is time based; the off-screen test window may get few frames
        var notch = offset() - before;
        var notchSteps = steps() - stepsBefore;

        // A precision touchpad: the same movement as ten small deltas.
        before = offset();
        for (var i = 0; i < 10; i++)
        {
            RaiseWheel(target, -12);
        }

        await RenderFrameAsync();
        await WaitWheelSettledAsync();
        var touchpad = offset() - before;

        Log(string.Create(CultureInfo.InvariantCulture,
            $"wheel {name}: one notch {notch:F1} DIP in {notchSteps} scroll step(s); 10 x delta 12 {touchpad:F1} DIP"));
    }

    /// <summary>Waits until no wheel animation runs (at most one second).</summary>
    private async Task WaitWheelSettledAsync()
    {
        await Task.Delay(150);
        for (var i = 0; i < 20 && (Canvas.IsWheelAnimating || Thumbnails.IsWheelAnimating); i++)
        {
            await Task.Delay(50);
        }

        await RenderFrameAsync();
    }

    /// <summary>Raises a wheel event pair at the center of <paramref name="target"/> like real input does.</summary>
    private static void RaiseWheel(FrameworkElement target, int delta)
    {
        var timestamp = Environment.TickCount;
        var preview = new MouseWheelEventArgs(Mouse.PrimaryDevice, timestamp, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent, Source = target };
        target.RaiseEvent(preview);
        var bubble = new MouseWheelEventArgs(Mouse.PrimaryDevice, timestamp, delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = target, Handled = preview.Handled };
        target.RaiseEvent(bubble);
    }
}
