using System.Windows;
using System.Windows.Controls;
using PdfViewer.App.Theme;

namespace PdfViewer.App;

/// <summary>
/// A yes/no question in the dialog layout of the app (M7), for the save questions that used a system message box
/// ("Passwortschutz geht verloren …", "Original überschreiben?"). "Nein" is the default button (Enter), Esc and the
/// close button mean "Nein", as before.
/// </summary>
internal sealed class ConfirmDialog : Window
{
    private bool _yes;

    private ConfirmDialog(string title, string text)
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        var yes = DialogLayout.Button("_Ja");
        yes.Click += (_, _) =>
        {
            _yes = true;
            DialogResult = true;
        };
        var no = DialogLayout.Button("_Nein", isDefault: true, isCancel: true);
        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        foreach (var paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            body.Children.Add(DialogLayout.Text(paragraph.Trim()));
        }

        DialogLayout.Apply(this, title, body, yes, no);
        Loaded += (_, _) => no.Focus();
    }

    /// <summary>Shows the question modally over <paramref name="owner"/>; true for "Ja".</summary>
    public static bool Ask(Window owner, string title, string text)
    {
        var dialog = new ConfirmDialog(title, text) { Owner = owner };
        dialog.ShowDialog();
        return dialog._yes;
    }

    /// <summary>The dialog without showing it modally (UI test screenshot).</summary>
    internal static ConfirmDialog CreateForTest(string title, string text) => new(title, text);
}
