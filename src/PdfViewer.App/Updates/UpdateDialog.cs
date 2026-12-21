using System.Windows;
using System.Windows.Controls;
using PdfViewer.App.Settings;
using PdfViewer.App.Theme;

namespace PdfViewer.App.Updates;

/// <summary>
/// "Update verfügbar" (decision 157): asked once per start by <see cref="UpdateCenter.TryOffer"/>. The question appears
/// unasked, so a key meant for something else must not close the program: "Später erinnern" has the focus and takes Esc and
/// the close button, and there is no default button, only the accent color for the update.
/// </summary>
internal sealed class UpdateDialog : Window
{
    private bool _update;

    private UpdateDialog(string version, bool filesReturn)
    {
        Title = "Update verfügbar";
        SizeToContent = SizeToContent.WidthAndHeight;
        UpdateButton = DialogLayout.Button("_Beenden und jetzt updaten");
        UpdateButton.SetResourceReference(StyleProperty, "AccentButton");
        UpdateButton.Click += (_, _) =>
        {
            _update = true;
            Close();
        };
        LaterButton = DialogLayout.Button("_Später erinnern", isCancel: true);
        LaterButton.Click += (_, _) => Close();

        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        body.Children.Add(DialogLayout.Text($"PDF-Viewer {version} ist heruntergeladen und kann installiert werden."));
        body.Children.Add(DialogLayout.Text(
            "Zum Installieren wird PDF-Viewer beendet und danach neu gestartet. "
            + (filesReturn ? "Die geöffneten Dateien werden wieder geöffnet." : "Geöffnete Dateien werden dabei geschlossen und nicht wieder geöffnet.")));
        body.Children.Add(DialogLayout.Text("Mit „Später erinnern“ bleibt das Update unten rechts in der Statusleiste. Beim nächsten Start erscheint diese Frage wieder."));

        DialogLayout.Apply(this, Title, body, UpdateButton, LaterButton);
        Loaded += (_, _) => LaterButton.Focus();
    }

    internal Button UpdateButton { get; }

    internal Button LaterButton { get; }

    /// <summary>Asks modally over <paramref name="owner"/>; true for "Beenden und jetzt updaten".</summary>
    public static bool Ask(Window owner, string version)
    {
        var dialog = new UpdateDialog(version, SettingsService.Current.RestoreOpenFiles) { Owner = owner };
        dialog.ShowDialog();
        return dialog._update;
    }

    /// <summary>The dialog without showing it modally (UI test screenshot).</summary>
    internal static UpdateDialog CreateForTest(string version, bool filesReturn) => new(version, filesReturn);
}
