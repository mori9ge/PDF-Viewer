using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App.Theme;

/// <summary>
/// One structure for all small dialogs (M7): a white body with 24 DIP padding (title, text, fields), and a footer on the
/// layer color with the buttons at the right; the primary button is the default button and has the accent color
/// (implicit button style). Errors stand directly at their field (<see cref="FieldError"/>), not in an extra message box.
/// </summary>
internal static class DialogLayout
{
    /// <summary>Width of the body text of small dialogs.</summary>
    public const double BodyWidth = 400;

    /// <summary>Gives a dialog window the common frame: title in the body, <paramref name="body"/> below, buttons in the footer.</summary>
    public static void Apply(Window window, string? heading, UIElement body, params Button[] buttons)
    {
        ArgumentNullException.ThrowIfNull(window);
        ThemeResources.ApplyWindow(window);
        window.ResizeMode = ResizeMode.NoResize;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.ShowInTaskbar = false;

        var content = new StackPanel { Margin = new Thickness(T.Space6, T.Space6, T.Space6, T.Space4) };
        if (heading is not null)
        {
            content.Children.Add(Heading(heading));
        }

        content.Children.Add(body);

        var footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(T.Space6, T.Space4, T.Space6, T.Space4) };
        footer.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Layer);
        footer.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);
        footer.Child = ButtonRow(buttons);

        var root = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(content);
        window.Content = root;
    }

    /// <summary>The dialog's title inside the body (20 pt, semibold).</summary>
    public static TextBlock Heading(string text)
    {
        var heading = new TextBlock { Text = text, Margin = new Thickness(0, 0, 0, T.Space3) };
        heading.SetResourceReference(FrameworkElement.StyleProperty, "TitleText");
        return heading;
    }

    /// <summary>Body text, wrapped.</summary>
    public static TextBlock Text(string text, double bottom = T.Space3) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = BodyWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, bottom) };

    /// <summary>A label above a field (access key with "_").</summary>
    public static Label FieldLabel(string text, UIElement target) =>
        new() { Content = text, Target = target, Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, T.Space1) };

    /// <summary>The message under a field (red, with an icon); hidden while empty.</summary>
    public static FieldError FieldError() => new();

    /// <summary>A dialog button; the default one is the primary (accent) button.</summary>
    public static Button Button(string text, bool isDefault = false, bool isCancel = false) => new()
    {
        Content = text,
        IsDefault = isDefault,
        IsCancel = isCancel,
        MinWidth = 96,
    };

    private static StackPanel ButtonRow(Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < buttons.Length; i++)
        {
            buttons[i].Margin = new Thickness(i == 0 ? 0 : T.Space2, 0, 0, 0);
            row.Children.Add(buttons[i]);
        }

        return row;
    }
}

/// <summary>An error message directly at a field: icon and text in the critical color; collapsed while there is none.</summary>
internal sealed class FieldError : DockPanel
{
    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

    public FieldError()
    {
        Margin = new Thickness(0, T.Space1, 0, 0);
        MaxWidth = DialogLayout.BodyWidth;
        HorizontalAlignment = HorizontalAlignment.Left;
        Visibility = Visibility.Collapsed;
        var icon = new TextBlock { Text = "\uE783", FontSize = 14, Margin = new Thickness(0, 1, T.Space2, 0), VerticalAlignment = VerticalAlignment.Top }; // ErrorBadge
        icon.SetResourceReference(TextBlock.FontFamilyProperty, ThemeKeys.IconFont);
        icon.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Critical);
        _text.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Critical);
        SetDock(icon, Dock.Left);
        Children.Add(icon);
        Children.Add(_text);
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Assertive);
    }

    /// <summary>The message (empty: hidden).</summary>
    public string Message
    {
        get => _text.Text;
        set
        {
            _text.Text = value ?? string.Empty;
            Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(this, _text.Text);
        }
    }

    /// <summary>Marks <paramref name="field"/> as faulty (red border) while there is a message.</summary>
    public void Mark(Control field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (string.IsNullOrEmpty(Message))
        {
            field.ClearValue(Control.BorderBrushProperty);
        }
        else
        {
            field.SetResourceReference(Control.BorderBrushProperty, ThemeKeys.Critical);
        }
    }
}
