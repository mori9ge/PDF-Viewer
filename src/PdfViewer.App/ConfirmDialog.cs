using System.Windows;
using System.Windows.Controls;
using PdfViewer.App.Theme;

namespace PdfViewer.App;

/// <summary>
/// A yes/no question in the dialog layout of the app (M7; decision 162: all of them). "Nein" is the default button (Enter) unless the
/// caller says otherwise; Esc and the close button always mean "Nein". Messages without a choice: <see cref="MessageDialog"/>.
/// </summary>
internal sealed class ConfirmDialog : Window
{
    private bool _yes;

    private ConfirmDialog(string title, string text, bool yesIsDefault)
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        var yes = DialogLayout.Button("_Ja", isDefault: yesIsDefault);
        yes.Click += (_, _) =>
        {
            _yes = true;
            DialogResult = true;
        };
        var no = DialogLayout.Button("_Nein", isDefault: !yesIsDefault, isCancel: true);
        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        foreach (var paragraph in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            body.Children.Add(DialogLayout.Text(paragraph.Trim()));
        }

        DialogLayout.Apply(this, title, body, yes, no);
        Loaded += (_, _) => (yesIsDefault ? yes : no).Focus();
    }

    /// <summary>Shows the question modally over <paramref name="owner"/>; true for "Ja".</summary>
    public static bool Ask(Window owner, string title, string text, bool yesIsDefault = false)
    {
        var dialog = new ConfirmDialog(title, text, yesIsDefault) { Owner = owner };
        dialog.ShowDialog();
        return dialog._yes;
    }

    /// <summary>The dialog without showing it modally (UI test screenshot).</summary>
    internal static ConfirmDialog CreateForTest(string title, string text) => new(title, text, yesIsDefault: false);
}
