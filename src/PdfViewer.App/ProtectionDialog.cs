using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PdfViewer.App.Theme;
using PdfViewer.Core.Security;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App;

/// <summary>What the save dialog of a protected document needs to know (decision 114).</summary>
/// <param name="FileName">Name of the document (title of the tab).</param>
/// <param name="Operation">Save, save as or extract.</param>
/// <param name="State">Protection of the document's sources.</param>
/// <param name="OverwritesOriginal">The target is the protected file itself.</param>
internal sealed record ProtectionPrompt(string FileName, ProtectionOperation Operation, ProtectionState State, bool OverwritesOriginal);

/// <summary>
/// "Geschütztes Dokument speichern" (decision 114): the choice between saving with password protection (selected, the
/// default button saves so) and without it. Each choice says what follows: protected with the open password or a new one,
/// the loss of the original's restrictions without owner rights; without protection anyone can open the file, and without
/// owner rights the owner password is asked for next. Keyboard: the protected choice has the focus, arrow keys switch,
/// Enter saves, Esc cancels.
/// </summary>
internal sealed class ProtectionDialog : Window
{
    private readonly RadioButton _protected;
    private readonly RadioButton _unprotected;
    private OutputProtection? _result;

    internal ProtectionDialog(ProtectionPrompt prompt)
    {
        var state = prompt.State;
        var extract = prompt.Operation == ProtectionOperation.Extract;
        Title = extract ? "Seiten aus geschütztem Dokument extrahieren" : "Geschütztes Dokument speichern";
        SizeToContent = SizeToContent.WidthAndHeight;
        _protected = Choice("Mit _Passwort geschützt speichern (empfohlen)");
        _unprotected = Choice("_Ohne Passwortschutz speichern");

        var save = DialogLayout.Button("_Speichern", isDefault: true);
        save.Click += (_, _) =>
        {
            _result = _unprotected.IsChecked == true ? OutputProtection.Unprotected : OutputProtection.Protected;
            DialogResult = true;
        };
        var cancel = DialogLayout.Button("Abbrechen", isCancel: true);

        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        body.Children.Add(DialogLayout.Text($"„{prompt.FileName}“ ist passwortgeschützt. Wie {(extract ? "sollen die Seiten" : "soll das Dokument")} gespeichert werden?", T.Space4));

        _protected.IsChecked = true;
        body.Children.Add(_protected);
        body.Children.Add(Note(state.PasswordKnown
            ? "Die Datei verlangt das Passwort, mit dem dieses Dokument geöffnet wurde (AES-256)."
            : "Im nächsten Schritt legen Sie ein Passwort fest (AES-256)."));
        if (!state.HasOwnerRights)
        {
            body.Children.Add(Note("Das Dokument wurde ohne Besitzer-Rechte geöffnet: Einschränkungen der Originaldatei (z. B. Drucken, Kopieren, Ändern) gehen verloren. Wer das Passwort kennt, hat in der neuen Datei alle Rechte.", caution: true));
        }

        _unprotected.Margin = new Thickness(0, T.Space3, 0, 0);
        body.Children.Add(_unprotected);
        body.Children.Add(Note(state.HasOwnerRights
            ? $"Jeder kann die Datei ohne Passwort öffnen.{(prompt.OverwritesOriginal ? " Die geschützte Originaldatei wird dabei überschrieben." : string.Empty)}"
            : "Nur mit dem Besitzer-Passwort möglich; es wird danach abgefragt."));

        DialogLayout.Apply(this, Title, body, save, cancel);
        Loaded += (_, _) => _protected.Focus();
    }

    /// <summary>Shows the dialog modally over <paramref name="owner"/>; null when canceled.</summary>
    public static OutputProtection? Ask(Window owner, ProtectionPrompt prompt)
    {
        var dialog = new ProtectionDialog(prompt) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog._result : null;
    }

    /// <summary>UI test: which choice is selected and has the keyboard focus, without showing the dialog modally.</summary>
    internal (bool ProtectedSelected, bool ProtectedFocused) StateForTest => (_protected.IsChecked == true, _protected.IsKeyboardFocused);

    private static RadioButton Choice(string text)
    {
        var choice = new RadioButton { Content = text, GroupName = "protection" };
        AutomationProperties.SetName(choice, text.Replace("_", string.Empty, StringComparison.Ordinal));
        return choice;
    }

    /// <summary>The explanation under a choice, indented to the text of the radio button.</summary>
    private static TextBlock Note(string text, bool caution = false)
    {
        var note = DialogLayout.Text(text, T.Space1);
        note.Margin = new Thickness(T.Space6, T.Space1, 0, 0);
        note.SetResourceReference(TextBlock.ForegroundProperty, caution ? ThemeKeys.Caution : ThemeKeys.TextSecondary);
        note.MaxWidth = DialogLayout.BodyWidth - T.Space6;
        return note;
    }
}
