using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using PdfViewer.App.Links;
using PdfViewer.App.Settings;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Links;

namespace PdfViewer.App;

/// <summary>
/// Links (J4): what happens when the user follows a link in the main view. The view decides what was hit (select mode,
/// priority, click versus drag); the window checks, asks and opens.
/// </summary>
public partial class MainWindow
{
    /// <summary>How long the short status message for a refused link stays.</summary>
    private static readonly TimeSpan TransientStatusDuration = TimeSpan.FromSeconds(4);

    private DispatcherTimer? _transientStatusTimer;
    private string? _transientStatus;

    /// <summary>Opens checked addresses; the scripted UI test replaces it (no browser is ever started there).</summary>
    internal ILinkLauncher LinkLauncher { get; set; } = new ShellLinkLauncher();

    /// <summary>Answers the confirmation instead of the modal <see cref="LinkOpenDialog"/> (null: the real dialog; set by the scripted UI test).</summary>
    internal Func<LinkCheck, bool, LinkDialogAnswer>? AskLink { get; set; }

    private void InitializeLinks()
    {
        Canvas.LinkActivated += (_, e) => OnLinkActivated(e);
        Canvas.LinkRefused += (_, _) => ShowTransientStatus(LinkText.NotOpened);

        // Back and forward through internal link jumps (J4.7): Alt+Left/Alt+Right (bubbling, so an editor that uses the
        // keys keeps them) and the back/forward buttons of the mouse over the view.
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.System && Keyboard.Modifiers == ModifierKeys.Alt && HandleLinkNavigationKey(e.SystemKey))
            {
                e.Handled = true;
            }
        };
        Canvas.MouseDown += (_, e) =>
        {
            if ((e.ChangedButton == MouseButton.XButton1 && Canvas.NavigateBack()) || (e.ChangedButton == MouseButton.XButton2 && Canvas.NavigateForward()))
            {
                e.Handled = true;
            }
        };
    }

    /// <summary>Alt+Left: back to the place before the last link jump; Alt+Right: forward again. True if the key was used.</summary>
    internal bool HandleLinkNavigationKey(Key key) => key switch
    {
        Key.Left => Canvas.NavigateBack(),
        Key.Right => Canvas.NavigateForward(),
        _ => false,
    };

    /// <summary>
    /// A link that may be opened was clicked or chosen in the context menu (J4.4): the policy decides (always), the setting
    /// "Vor dem Öffnen von Links nachfragen" whether the dialog comes first. "Nicht mehr fragen" is stored only when the
    /// dialog was confirmed with "Öffnen". Opened is the checked address, never the raw string.
    /// </summary>
    internal void OnLinkActivated(LinkActivatedEventArgs e)
    {
        var check = e.Link.Check;
        var settings = SettingsService.Current;
        switch (LinkConfirmation.Decide(check, settings.ConfirmBeforeOpeningLinks))
        {
            case LinkOpenStep.Refuse:
                ShowTransientStatus(LinkText.NotOpened);
                return;
            case LinkOpenStep.Ask:
                var offerDontAsk = LinkConfirmation.OffersDontAskAgain(settings.ConfirmBeforeOpeningLinks);
                var answer = AskLink is { } ask ? ask(check!, offerDontAsk) : LinkOpenDialog.Ask(this, check!, offerDontAsk);
                var outcome = LinkConfirmation.Resolve(answer.Confirmed, answer.DontAskAgain, settings.ConfirmBeforeOpeningLinks);
                if (outcome.SettingChanged)
                {
                    settings.ConfirmBeforeOpeningLinks = outcome.AskBeforeOpening;
                    SettingsService.Save();
                    SettingsService.NotifyChanged();
                }

                if (outcome.Open)
                {
                    OpenLink(check!);
                }

                return;
            case LinkOpenStep.Open:
                OpenLink(check!);
                return;
        }
    }

    /// <summary>Starts the default browser; errors (no browser, Win32Exception) end in a short message.</summary>
    private void OpenLink(LinkCheck check)
    {
        if (LinkLauncher.Open(check) is { } error)
        {
            MessageBox.Show(this, $"Der Link konnte nicht geöffnet werden.\n\n{error}", "Link öffnen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetStatus("Link geöffnet: " + LinkText.Shorten(check.Address!));
    }

    /// <summary>
    /// A status message that disappears after a few seconds unless something else was shown meanwhile. Shown once per
    /// click: clicking the same refused link again restarts the time instead of stacking messages.
    /// </summary>
    private void ShowTransientStatus(string text)
    {
        SetStatus(text);
        _transientStatus = text;
        if (_transientStatusTimer is null)
        {
            _transientStatusTimer = new DispatcherTimer { Interval = TransientStatusDuration };
            _transientStatusTimer.Tick += (_, _) =>
            {
                _transientStatusTimer.Stop();
                if (StatusText.Text == _transientStatus)
                {
                    SetStatus(string.Empty);
                }

                _transientStatus = null;
            };
        }

        _transientStatusTimer.Stop();
        _transientStatusTimer.Start();
    }
}
