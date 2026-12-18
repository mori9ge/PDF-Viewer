using System.Windows;
using System.Windows.Controls;
using PdfViewer.App.Theme;
using PdfViewer.Core.Security;

namespace PdfViewer.App;

/// <summary>What a password prompt asks for (L4).</summary>
internal enum PasswordPrompt
{
    /// <summary>The password that opens an encrypted file.</summary>
    Open,

    /// <summary>The owner password, needed to remove the protection when the file was opened with the user password.</summary>
    Owner,
}

/// <summary>One password prompt: the file, the kind and whether the previous attempt was wrong.</summary>
internal sealed record PasswordRequest(string FileName, PasswordPrompt Kind, bool Retry);

/// <summary>
/// Modal password prompt (built in code): masked field, "Passwort anzeigen", OK (only with input) and Cancel. After a
/// wrong password the dialog says so and asks again. The fields are cleared when the dialog closes; the entered password
/// is returned to the caller, which uses it once and drops it. Passwords are never logged (L4, decision 93).
/// </summary>
internal sealed class PasswordDialog : Window
{
    private readonly PasswordBox _box = new() { MinWidth = 320 };
    private readonly TextBox _plain = new() { MinWidth = 320, Visibility = Visibility.Collapsed };
    private readonly CheckBox _show = new() { Content = "Passwort _anzeigen", Margin = new Thickness(0, 8, 0, 0) };
    private readonly FieldError _error = DialogLayout.FieldError();
    private readonly TextBlock _hint = DialogLayout.Text(string.Empty, bottom: 0);
    private readonly Button _ok;
    private string? _result;

    internal PasswordDialog(PasswordRequest request)
    {
        Title = request.Kind == PasswordPrompt.Owner ? "Besitzer-Passwort erforderlich" : "Passwort erforderlich";
        SizeToContent = SizeToContent.WidthAndHeight;

        _ok = DialogLayout.Button(request.Kind == PasswordPrompt.Owner ? "OK" : "Öffnen", isDefault: true);
        _ok.IsEnabled = false;
        _ok.Click += (_, _) =>
        {
            _result = Password;
            DialogResult = true;
        };
        var cancel = DialogLayout.Button("Abbrechen", isCancel: true);

        // M7: the dialog layout of all dialogs; a wrong password is said directly at the field (red border and text).
        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        body.Children.Add(DialogLayout.Text(Prompt(request)));
        var fields = new Grid();
        fields.Children.Add(_box);
        fields.Children.Add(_plain);
        body.Children.Add(DialogLayout.FieldLabel(request.Kind == PasswordPrompt.Owner ? "_Besitzer-Passwort" : "_Passwort", _box));
        body.Children.Add(fields);
        body.Children.Add(_error);
        _hint.Visibility = Visibility.Collapsed;
        _hint.Margin = new Thickness(0, DesignTokens.Space1, 0, 0);
        body.Children.Add(_hint);
        body.Children.Add(_show);
        if (request.Retry)
        {
            _error.Message = WrongPassword;
            _error.Mark(_box);
            _error.Mark(_plain);
        }

        DialogLayout.Apply(this, Title, body, _ok, cancel);
        _box.PasswordChanged += (_, _) => OnChanged(fromPlain: false);
        _plain.TextChanged += (_, _) => OnChanged(fromPlain: true);
        _show.Checked += (_, _) => Reveal(true);
        _show.Unchecked += (_, _) => Reveal(false);
        Loaded += (_, _) => _box.Focus();
        Closed += (_, _) => ClearFields();
    }

    /// <summary>Shown at the field after a wrong password.</summary>
    internal const string WrongPassword = "Das Passwort ist falsch. Bitte erneut eingeben.";

    /// <summary>The prompt text (also used by the UI test).</summary>
    internal static string Prompt(PasswordRequest request) => request.Kind == PasswordPrompt.Owner
        ? $"„{request.FileName}“ hat ein Besitzer-Passwort, das sich vom Öffnen-Passwort unterscheidet. Zum Entfernen des Schutzes bitte das Besitzer-Passwort eingeben:"
        : $"„{request.FileName}“ ist passwortgeschützt. Bitte das Passwort zum Öffnen eingeben:";

    private string Password => _show.IsChecked == true ? _plain.Text : _box.Password;

    /// <summary>Shows the dialog; returns the entered password or null when canceled.</summary>
    public static string? Ask(Window owner, PasswordRequest request)
    {
        var dialog = new PasswordDialog(request) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.TakeResult() : null;
    }

    /// <summary>UI test: types into the field (masked or shown) and toggles "Passwort anzeigen".</summary>
    internal void TypeForTest(string text, bool show)
    {
        _show.IsChecked = show;
        if (show)
        {
            _plain.Text = text;
        }
        else
        {
            _box.Password = text;
        }
    }

    /// <summary>UI test: the state of the controls.</summary>
    internal (bool OkEnabled, bool Masked, int Length) StateForTest =>
        (_ok.IsEnabled, _box.Visibility == Visibility.Visible, Password.Length);

    /// <summary>Tests: the note shown under the field (empty when hidden).</summary>
    internal string HintForTest => _hint.Visibility == Visibility.Visible ? _hint.Text : string.Empty;

    /// <summary>
    /// OK with input; a password longer than 127 bytes gets a note (decision 131): it is not refused, readers cut it after
    /// 127 bytes as the PDF standard says, so the user knows before opening.
    /// </summary>
    private void UpdateState()
    {
        var password = Password;
        _ok.IsEnabled = password.Length > 0;
        var hint = PasswordRules.OpenHint(password);
        _hint.Text = hint ?? string.Empty;
        _hint.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private string? TakeResult()
    {
        var result = _result;
        _result = null;
        return result;
    }

    private void OnChanged(bool fromPlain)
    {
        // Keep both fields in sync, so toggling "anzeigen" keeps the input.
        if (fromPlain && _show.IsChecked == true && _box.Password != _plain.Text)
        {
            _box.Password = _plain.Text;
        }

        UpdateState();
    }

    private void Reveal(bool show)
    {
        if (show)
        {
            _plain.Text = _box.Password;
            _plain.Visibility = Visibility.Visible;
            _box.Visibility = Visibility.Collapsed;
            _plain.Focus();
            _plain.CaretIndex = _plain.Text.Length;
        }
        else
        {
            _box.Password = _plain.Text;
            _plain.Text = string.Empty;
            _box.Visibility = Visibility.Visible;
            _plain.Visibility = Visibility.Collapsed;
            _box.Focus();
        }

        UpdateState();
    }

    private void ClearFields()
    {
        _box.Clear();
        _plain.Clear();
    }
}
