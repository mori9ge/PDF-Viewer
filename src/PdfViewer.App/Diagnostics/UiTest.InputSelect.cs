using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PdfViewer.Core.Layout;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// L6: the zoom and page fields select their whole value on the first click (and on Tab), a second click into the
/// focused field places the caret, typing a number replaces the value, Enter applies it, Esc restores the old value,
/// invalid input changes nothing, "%" and a decimal comma are read. The click goes through the same routed events as the
/// mouse (<c>PreviewMouseLeftButtonDown</c>); the window is activated for this scenario, because keyboard focus needs an
/// active window.
/// </summary>
internal sealed partial class UiTest
{
    private async Task InputSelectScenarioAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        _window.Activate();
        await RenderFrameAsync();

        var zoomBox = _window.ZoomBoxForTest;
        var pageBox = _window.PageBoxForTest;

        // Zoom: first click selects the number without " %" (decision 97), typing replaces it, Enter applies.
        var (handled, all) = ClickField(zoomBox);
        Log($"inputselect zoom first click: handled {handled}, focus {zoomBox.IsKeyboardFocusWithin}, selected \"{zoomBox.SelectedText}\" of \"{zoomBox.Text}\", all {all}, number only {zoomBox.SelectedText.Length > 0 && !zoomBox.SelectedText.Contains('%', StringComparison.Ordinal)}");
        var (handledAgain, _) = ClickField(zoomBox);
        Log($"inputselect zoom second click: handled {handledAgain} (false = caret placed by the TextBox, no new select-all)");
        zoomBox.Select(ToolbarInput.ZoomNumberRange(zoomBox.Text).Start, ToolbarInput.ZoomNumberRange(zoomBox.Text).Length);
        zoomBox.SelectedText = "200";
        Log($"inputselect zoom typed \"200\" over the selection: field \"{zoomBox.Text}\"");
        RaiseKeyOn(zoomBox, Key.Enter);
        await RenderFrameAsync();
        Log(Inv($"inputselect zoom \"200\" + Enter: zoom {Canvas.Zoom:P0}, field \"{zoomBox.Text}\", focus left the field {!zoomBox.IsKeyboardFocusWithin}"));

        // German decimal comma; the " %" of the field stays.
        ClickField(zoomBox);
        zoomBox.SelectedText = "87,5";
        RaiseKeyOn(zoomBox, Key.Enter);
        await RenderFrameAsync();
        Log(Inv($"inputselect zoom \"87,5\" + Enter: zoom {Canvas.Zoom * 100:F1} %, field \"{zoomBox.Text}\""));

        // Esc restores the previous value and applies nothing; invalid text changes nothing.
        ClickField(zoomBox);
        zoomBox.SelectedText = "300";
        RaiseKeyOn(zoomBox, Key.Escape);
        await RenderFrameAsync();
        Log(Inv($"inputselect zoom \"300\" + Esc: zoom {Canvas.Zoom * 100:F1} %, field \"{zoomBox.Text}\""));
        ClickField(zoomBox);
        zoomBox.SelectedText = "abc";
        RaiseKeyOn(zoomBox, Key.Enter);
        await RenderFrameAsync();
        Log(Inv($"inputselect zoom \"abc\" + Enter: zoom {Canvas.Zoom * 100:F1} %, field \"{zoomBox.Text}\""));

        // Page field: the same.
        (handled, all) = ClickField(pageBox);
        Log($"inputselect page first click: handled {handled}, selected \"{pageBox.SelectedText}\" of \"{pageBox.Text}\", all {all}");
        pageBox.SelectedText = "42";
        RaiseKeyOn(pageBox, Key.Enter);
        await WaitIdleAsync();
        Log($"inputselect page \"42\" + Enter: current page {Canvas.CurrentPage + 1}, field \"{pageBox.Text}\"");
        ClickField(pageBox);
        pageBox.SelectedText = "7";
        RaiseKeyOn(pageBox, Key.Escape);
        await WaitIdleAsync();
        Log($"inputselect page \"7\" + Esc: current page {Canvas.CurrentPage + 1}, field \"{pageBox.Text}\"");
        ClickField(pageBox);
        pageBox.SelectedText = "99999";
        RaiseKeyOn(pageBox, Key.Enter);
        await WaitIdleAsync();
        Log($"inputselect page \"99999\" + Enter: current page {Canvas.CurrentPage + 1} of {Canvas.PageCount}");

        // Tab focus selects all as well.
        Canvas.Focus();
        pageBox.Focus();
        await RenderFrameAsync();
        Log($"inputselect page by keyboard focus: selected \"{pageBox.SelectedText}\" of \"{pageBox.Text}\"");
        Canvas.Focus();
        zoomBox.Focus();
        await RenderFrameAsync();
        Log($"inputselect zoom by keyboard focus: selected \"{zoomBox.SelectedText}\" of \"{zoomBox.Text}\"");
        Canvas.Focus();
        Canvas.SetZoom(1.0);
    }

    /// <summary>A left click into a field through the routed events of a real click; returns whether the field took it over and whether everything is selected afterwards.</summary>
    private static (bool Handled, bool AllSelected) ClickField(TextBox box)
    {
        var down = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent };
        box.RaiseEvent(down);
        if (!down.Handled)
        {
            box.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }

        box.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
        box.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        return (down.Handled, box.SelectionLength == box.Text.Length && box.Text.Length > 0);
    }
}
