using System.Windows;
using PdfViewer.App.Updates;
using PdfViewer.Core.Updates;

namespace PdfViewer.App;

/// <summary>
/// The update hint in the status bar (decision 151): "Update wird heruntergeladen", "Update bereit, wird beim Beenden
/// installiert" and, only while <see cref="UpdatePolicy"/> sees no work in danger in any window, "Jetzt neu starten". It
/// never takes the focus. The question at the start is <see cref="UpdateDialog"/> (decision 157); after "Später erinnern" the
/// hint stays, without the promise to install at the end.
/// </summary>
public partial class MainWindow
{
    private void InitializeUpdates()
    {
        UpdateCenter.Register(this);
        UpdateCenter.Refresh += OnUpdateRefresh;
        _tabs.TabsChanged += OnWorkChanged;
        _tabs.TabStateChanged += (_, _) => UpdateCenter.NotifyWorkChanged();
        Closed += (_, _) =>
        {
            UpdateCenter.Refresh -= OnUpdateRefresh;
            UpdateCenter.Unregister(this);
        };
        RefreshUpdateHint();
    }

    private static void OnWorkChanged(object? sender, EventArgs e) => UpdateCenter.NotifyWorkChanged();

    private void OnUpdateRefresh(object? sender, EventArgs e) => RefreshUpdateHint();

    private void RefreshUpdateHint()
    {
        var status = UpdateCenter.Service.Status;
        var text = status.StatusBarText;
        if (text.Length == 0)
        {
            UpdatePanel.Visibility = Visibility.Collapsed;
            return;
        }

        UpdateStatusText.Text = text;
        UpdateStatusText.ToolTip = status.Version is { } version ? $"PDF-Viewer {version}" : null;
        var restart = status.Phase == UpdatePhase.Ready && UpdateCenter.Service.Decide(UpdateCenter.CurrentWork()).Action == UpdateAction.ApplyNow;
        UpdateRestartButton.ToolTip = _settings.RestoreOpenFiles
            ? "Schließt PDF-Viewer, installiert das Update und öffnet die Dateien wieder"
            : "Schließt PDF-Viewer, installiert das Update und startet neu. Die geöffneten Dateien werden nicht wieder geöffnet (Einstellungen → Allgemein → Start)";
        UpdateRestartButton.Visibility = restart ? Visibility.Visible : Visibility.Collapsed;
        UpdatePanel.Visibility = Visibility.Visible;
    }

    private void OnUpdateRestartClick(object sender, RoutedEventArgs e) => UpdateCenter.TryRestart();

    /// <summary>A form value or text box being written belongs to the document before the policy decides.</summary>
    internal void CommitPendingEditsBeforeRestart()
    {
        if (_session is not null)
        {
            Canvas.CommitPendingEdits();
        }
    }

    /// <summary>Update hint as shown: text (empty if hidden) and whether "Jetzt neu starten" is offered (tests).</summary>
    internal (string Text, bool Restart) UpdateHintForTest => UpdatePanel.Visibility == Visibility.Visible
        ? (UpdateStatusText.Text, UpdateRestartButton.Visibility == Visibility.Visible)
        : (string.Empty, false);
}
