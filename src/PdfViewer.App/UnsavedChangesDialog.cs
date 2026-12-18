using System.Windows;
using System.Windows.Controls;
using PdfViewer.App.Theme;

namespace PdfViewer.App;

/// <summary>Answer of <see cref="UnsavedChangesDialog"/>.</summary>
internal enum UnsavedChangesChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>
/// "Speichern / Nicht speichern / Abbrechen" before a changed document is closed, and for closing a window with several
/// changed documents one question with their list: "Alle speichern / Nichts speichern / Abbrechen" (built in code, no
/// XAML). Esc and the window's close button mean Cancel.
/// </summary>
internal sealed class UnsavedChangesDialog : Window
{
    private UnsavedChangesChoice _choice = UnsavedChangesChoice.Cancel;

    private UnsavedChangesDialog(IReadOnlyList<string> fileNames)
    {
        Title = "Ungespeicherte Änderungen";
        SizeToContent = SizeToContent.WidthAndHeight;
        var several = fileNames.Count > 1;

        Button Make(string text, UnsavedChangesChoice choice, bool isDefault = false, bool isCancel = false)
        {
            var b = DialogLayout.Button(text, isDefault, isCancel);
            b.Click += (_, _) =>
            {
                _choice = choice;
                DialogResult = choice != UnsavedChangesChoice.Cancel;
            };
            return b;
        }

        // M7: the dialog layout of all dialogs (heading, text, footer with "Speichern" as the primary button).
        var panel = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        panel.Children.Add(DialogLayout.Text(
            several
                ? $"{fileNames.Count} Dokumente wurden geändert. Sollen die Änderungen gespeichert werden?"
                : $"„{fileNames[0]}“ wurde geändert. Sollen die Änderungen gespeichert werden?",
            several ? 8 : 0));
        if (several)
        {
            var list = new ListBox
            {
                ItemsSource = fileNames,
                MaxHeight = 180,
                MinWidth = 260,
                Focusable = false,
            };
            System.Windows.Automation.AutomationProperties.SetName(list, "Geänderte Dokumente");
            panel.Children.Add(list);
        }

        DialogLayout.Apply(
            this,
            "Änderungen speichern?",
            panel,
            Make(several ? "Alle _speichern" : "_Speichern", UnsavedChangesChoice.Save, isDefault: true),
            Make(several ? "_Nichts speichern" : "_Nicht speichern", UnsavedChangesChoice.Discard),
            Make("Abbrechen", UnsavedChangesChoice.Cancel, isCancel: true));
    }

    /// <summary>The dialog without showing it modally (UI test screenshot).</summary>
    internal static UnsavedChangesDialog CreateForTest(IReadOnlyList<string> fileNames) => new(fileNames);

    /// <summary>One changed document: Save / Don't save / Cancel.</summary>
    public static UnsavedChangesChoice Ask(Window owner, string fileName) => Ask(owner, new[] { fileName });

    /// <summary>Several changed documents (closing a window): one question with their names.</summary>
    public static UnsavedChangesChoice Ask(Window owner, IReadOnlyList<string> fileNames)
    {
        var dialog = new UnsavedChangesDialog(fileNames) { Owner = owner };
        dialog.ShowDialog();
        return dialog._choice;
    }
}
