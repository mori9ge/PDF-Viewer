using System.Windows;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.App;

/// <summary>
/// A document whose PDF worker is gone (decision 168): the view shows why, with "Neu laden". Other tabs go on, nothing the user
/// changed is lost. Before such a document is printed the user is asked, because printing still opens its pages in this process.
/// </summary>
public partial class MainWindow
{
    private bool _reloading;

    private void AttachAvailability(DocumentSession? previous, DocumentSession? current)
    {
        if (previous is not null)
        {
            previous.AvailabilityChanged -= OnAvailabilityChanged;
        }

        if (current is not null)
        {
            current.AvailabilityChanged += OnAvailabilityChanged;
        }
    }

    /// <summary>Any thread.</summary>
    private void OnAvailabilityChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
    {
        if (_session is { } session && ReferenceEquals(sender, session))
        {
            if (session.Unavailable is { } failure)
            {
                Canvas.CommitPendingEdits(); // a value being typed is kept
                SetStatus(WorkerFailureText.Title(failure));
            }

            ShowAvailability();
        }
    });

    /// <summary>The error state follows the active document.</summary>
    private void ShowAvailability()
    {
        var failure = _session?.Unavailable;
        var hadFocus = Canvas.IsKeyboardFocusWithin;
        FailedState.Visibility = failure is null ? Visibility.Collapsed : Visibility.Visible;
        if (failure is { } reason)
        {
            FailedTitle.Text = WorkerFailureText.Title(reason);
            FailedDetail.Text = WorkerFailureText.Detail(reason);
            if (hadFocus)
            {
                FailedReloadButton.Focus();
            }
        }

        FailedReloadButton.IsEnabled = !_reloading;
    }

    private void OnReloadClick(object sender, RoutedEventArgs e) => ReloadDocumentAsync().Forget("reload document");

    /// <summary>"Neu laden". True if the document can be read again.</summary>
    internal async Task<bool> ReloadDocumentAsync()
    {
        if (_session is not { } session || _reloading)
        {
            return false;
        }

        _reloading = true;
        SetStatus("Dokument wird neu geladen …");
        try
        {
            var reloaded = await session.ReloadAsync();
            if (reloaded && ReferenceEquals(session, _session))
            {
                SetStatus("Dokument neu geladen, Ihre Änderungen sind erhalten");
                RefreshSidebarView(); // an outline that could not be read
                Canvas.Focus();
            }

            return reloaded;
        }
        finally
        {
            _reloading = false;
            ShowAvailability();
        }
    }

    /// <summary>
    /// Whether the document can be written now for <paramref name="what"/> (save, extract, print). Refuses while its form fields are
    /// unknown, because they would be lost. Writing itself runs in a worker of its own (decision 171) and needs no question; what
    /// <paramref name="opensHere"/> (printing, until its rendering moves to a worker as well) asks if the document has ended a worker before.
    /// </summary>
    private async Task<bool> MayWriteAsync(DocumentSession session, string what, bool opensHere)
    {
        if (!session.HasLostWorker && session.Unavailable is null)
        {
            return true;
        }

        await session.WhenFormModelsLoadedAsync();
        if (session.IsFormMissing)
        {
            ShowWarning(what, "Die Formularfelder des Dokuments konnten noch nicht gelesen werden und gingen sonst verloren.\n\nBitte zuerst „Neu laden“ wählen.");
            return false;
        }

        if (!opensHere || Confirm($"{what} trotzdem versuchen?", "Dieses Dokument hat den abgeschotteten Leseprozess schon einmal beendet. Zum Drucken öffnet es das Programm selbst: Stürzt es dabei ab, gehen ungespeicherte Änderungen in allen Tabs verloren.\n\n"
            + "Speichern Sie andere Dokumente am besten vorher.\n\nTrotzdem fortfahren?"))
        {
            return true;
        }

        SetStatus($"{what} abgebrochen");
        return false;
    }

    // ---------------------------------------------------------------- UI test access

    internal bool FailedStateVisibleForTest => FailedState.IsVisible;

    internal string FailedTitleForTest => FailedTitle.Text;
}
