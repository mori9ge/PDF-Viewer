using System.Windows;
using System.Windows.Controls;
using PdfViewer.App.Theme;
using PdfViewer.Core.Security;

namespace PdfViewer.App;

/// <summary>A new password for <paramref name="FileName"/>; <paramref name="Intro"/> replaces the default text.</summary>
internal sealed record NewPasswordRequest(string FileName, string? Intro = null);

/// <summary>
/// "Mit Passwort schützen" (L4c): password and confirmation (masked, "Passwort anzeigen"), checked with
/// <see cref="PasswordRules"/> (not empty, both equal, at most 127 bytes); OK only for a usable password. "Passwort
/// anzeigen" only switches between masked and readable: both fields stay where they are and keep their input (decision
/// 135). The fields are cleared when the dialog closes.
/// </summary>
internal sealed class NewPasswordDialog : Window
{
    private readonly PasswordBox _password = new() { MinWidth = 320 };
    private readonly PasswordBox _confirm = new() { MinWidth = 320 };
    private readonly TextBox _plain = new() { MinWidth = 320, Visibility = Visibility.Collapsed };
    private readonly TextBox _confirmPlain = new() { MinWidth = 320, Visibility = Visibility.Collapsed };
    private readonly CheckBox _show = new() { Content = "Passwort _anzeigen", Margin = new Thickness(0, 8, 0, 0) };
    private readonly FieldError _message = DialogLayout.FieldError();
    private readonly Label _passwordLabel;
    private readonly Label _confirmLabel;
    private readonly Button _ok;
    private string? _result;

    internal NewPasswordDialog(string fileName, string? intro = null)
    {
        Title = "Mit Passwort schützen";
        SizeToContent = SizeToContent.WidthAndHeight;

        _ok = DialogLayout.Button("Schützen", isDefault: true);
        _ok.IsEnabled = false;
        _ok.Click += (_, _) =>
        {
            _result = Password;
            DialogResult = true;
        };
        var cancel = DialogLayout.Button("Abbrechen", isCancel: true);

        // M7: the dialog layout of all dialogs; why the password cannot be used is said at the confirmation field.
        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        body.Children.Add(DialogLayout.Text(intro ?? $"„{fileName}“ wird als neue Datei mit Passwort gespeichert (AES-256). Ohne das Passwort lässt sie sich nicht mehr öffnen; es kann nicht wiederhergestellt werden.", 16));
        _passwordLabel = DialogLayout.FieldLabel("_Passwort", _password);
        body.Children.Add(_passwordLabel);
        var first = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        first.Children.Add(_password);
        first.Children.Add(_plain);
        body.Children.Add(first);
        _confirmLabel = DialogLayout.FieldLabel("Passwort _bestätigen", _confirm);
        body.Children.Add(_confirmLabel);
        var second = new Grid();
        second.Children.Add(_confirm);
        second.Children.Add(_confirmPlain);
        body.Children.Add(second);
        body.Children.Add(_message);
        body.Children.Add(_show);
        DialogLayout.Apply(this, Title, body, _ok, cancel);

        _password.PasswordChanged += (_, _) => Validate();
        _confirm.PasswordChanged += (_, _) => Validate();
        _plain.TextChanged += (_, _) => Validate();
        _confirmPlain.TextChanged += (_, _) => Validate();
        _show.Checked += (_, _) => Reveal(true);
        _show.Unchecked += (_, _) => Reveal(false);
        Loaded += (_, _) => _password.Focus();
        Closed += (_, _) =>
        {
            _password.Clear();
            _confirm.Clear();
            _plain.Clear();
            _confirmPlain.Clear();
        };
    }

    private bool Shown => _show.IsChecked == true;

    private string Password => Shown ? _plain.Text : _password.Password;

    private string Confirmation => Shown ? _confirmPlain.Text : _confirm.Password;

    /// <summary>Shows the dialog; returns the new password or null when canceled.</summary>
    public static string? Ask(Window owner, NewPasswordRequest request)
    {
        var dialog = new NewPasswordDialog(request.FileName, request.Intro) { Owner = owner };
        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        var result = dialog._result;
        dialog._result = null;
        return result;
    }

    /// <summary>Tests: types into the two visible fields and returns OK's state and the message.</summary>
    internal (bool OkEnabled, string Message) TypeForTest(string password, string confirmation)
    {
        if (Shown)
        {
            _plain.Text = password;
            _confirmPlain.Text = confirmation;
        }
        else
        {
            _password.Password = password;
            _confirm.Password = confirmation;
        }

        return (_ok.IsEnabled, _message.Message);
    }

    /// <summary>Tests: toggles "Passwort anzeigen".</summary>
    internal void ShowPasswordForTest(bool show) => _show.IsChecked = show;

    /// <summary>
    /// Tests: which fields are on screen (exactly one per row), whether both inputs equal the expected ones and OK's state.
    /// </summary>
    internal (bool Masked, bool Readable, bool KeepsInput, bool OkEnabled) StateForTest(string password, string confirmation) => (
        _password.IsVisible && _confirm.IsVisible && !_plain.IsVisible && !_confirmPlain.IsVisible,
        !_password.IsVisible && !_confirm.IsVisible && _plain.IsVisible && _confirmPlain.IsVisible,
        Password == password && Confirmation == confirmation,
        _ok.IsEnabled);

    private void Validate()
    {
        var problem = PasswordRules.Validate(Password, Confirmation);
        _ok.IsEnabled = problem is null;

        // Not while the confirmation is still being typed: only once something is in it (or the password is unusable as such).
        _message.Message = problem is null || (Confirmation.Length == 0 && Password.Length > 0 && PasswordRules.Validate(Password, Password) is null)
            ? string.Empty
            : problem;
        _message.Mark(_confirm);
        _message.Mark(_confirmPlain);
    }

    /// <summary>Switches both rows between masked and readable; the input moves along, the hidden readable fields are emptied.</summary>
    private void Reveal(bool show)
    {
        if (show)
        {
            _plain.Text = _password.Password;
            _confirmPlain.Text = _confirm.Password;
        }
        else
        {
            _password.Password = _plain.Text;
            _confirm.Password = _confirmPlain.Text;
            _plain.Clear();
            _confirmPlain.Clear();
        }

        _password.Visibility = _confirm.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        _plain.Visibility = _confirmPlain.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _passwordLabel.Target = show ? _plain : _password;
        _confirmLabel.Target = show ? _confirmPlain : _confirm;
        if (show)
        {
            _plain.Focus();
            _plain.CaretIndex = _plain.Text.Length;
        }
        else
        {
            _password.Focus();
        }

        Validate();
    }
}
