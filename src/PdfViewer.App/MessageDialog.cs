using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using PdfViewer.App.Theme;

namespace PdfViewer.App;

/// <summary>What a <see cref="MessageDialog"/> tells: decides icon, color and sound.</summary>
internal enum MessageKind
{
    Information,
    Warning,
    Error,
}

/// <summary>
/// A message with "OK" in the dialog layout of the app (decision 162), in place of the message box of Windows, which knows no dark
/// theme. Enter, Esc and the close button all mean "OK". Only the message about an unexpected error at the very end of the
/// error handling stays a message box of Windows: it must also work when the surface does not. Questions are asked by
/// <see cref="ConfirmDialog"/>.
/// </summary>
internal sealed class MessageDialog : Window
{
    private MessageDialog(string title, string text, MessageKind kind)
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        var ok = DialogLayout.Button("OK", isDefault: true, isCancel: true);
        ok.Click += (_, _) => Close();

        var (glyph, color, name) = kind switch
        {
            MessageKind.Error => ("\uE783", ThemeKeys.Critical, "Fehler"), // ErrorBadge
            MessageKind.Warning => ("\uE7BA", ThemeKeys.Caution, "Warnung"), // Warning
            _ => ("\uE946", ThemeKeys.Accent, "Hinweis"), // Info
        };
        var icon = new TextBlock { Text = glyph, FontSize = 20, Margin = new Thickness(0, 0, DesignTokens.Space3, 0), VerticalAlignment = VerticalAlignment.Top };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, ThemeKeys.IconFont);
        icon.SetResourceReference(TextBlock.ForegroundProperty, color);
        AutomationProperties.SetName(icon, name);

        var paragraphs = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        foreach (var paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            paragraphs.Children.Add(DialogLayout.Text(paragraph.Trim()));
        }

        var body = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        body.Children.Add(icon);
        body.Children.Add(paragraphs);
        DialogLayout.Apply(this, title, body, ok);
        Loaded += (_, _) => ok.Focus();
    }

    /// <summary>Shows the message modally over <paramref name="owner"/> and returns when it is closed.</summary>
    public static void Show(Window owner, string title, string text, MessageKind kind)
    {
        var dialog = new MessageDialog(title, text, kind);
        if (new WindowInteropHelper(owner).Handle != IntPtr.Zero)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen; // the window is not shown yet
        }

        // The sounds the message box of Windows makes.
        (kind switch { MessageKind.Error => SystemSounds.Hand, MessageKind.Warning => SystemSounds.Exclamation, _ => SystemSounds.Asterisk }).Play();
        dialog.ShowDialog();
    }

    /// <summary>The dialog without showing it modally (UI test screenshot).</summary>
    internal static MessageDialog CreateForTest(string title, string text, MessageKind kind) => new(title, text, kind);
}
