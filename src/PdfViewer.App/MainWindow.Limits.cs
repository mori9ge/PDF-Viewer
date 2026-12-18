using System.Windows;
using System.Windows.Threading;
using PdfViewer.Core.Limits;

namespace PdfViewer.App;

/// <summary>
/// Oversized files (phase P, decisions 107–110): the question before an unusually large file is opened, and the warning
/// after files could not be opened or inserted. Both go through replaceable delegates, so the UI test records them
/// instead of showing modal dialogs.
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Asks whether an unusually large file (file name, verdict with the reason) should be opened anyway; true for "Ja".
    /// Called on the UI thread; default "Nein". The UI test replaces it with recorded answers.
    /// </summary>
    internal Func<string, ResourceVerdict, bool> AskOversized { get; set; } = null!;

    /// <summary>Shows a warning (title, text) after files could not be opened or inserted. The UI test replaces it.</summary>
    internal Action<string, string> ShowWarning { get; set; } = null!;

    private void InitializeLimits()
    {
        AskOversized = (fileName, verdict) => ConfirmDialog.Ask(this, "Große Datei öffnen?", $"„{fileName}“\n\n{verdict.Reason}\n\nTrotzdem öffnen?");
        ShowWarning = (title, text) => MessageBox.Show(this, text, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>One question at a time per window: files opened together (several dropped PDFs) ask one after another.</summary>
    private readonly SemaphoreSlim _oversizedQuestion = new(1, 1);

    /// <summary>
    /// The consent for opening one file: allowed files open, rejected ones fail with the reason, and a question is shown
    /// on this window's UI thread (<see cref="AskOversized"/>) while the worker that checks waits for the answer (never
    /// under the PDFium lock). A window that is closing answers "Nein".
    /// </summary>
    internal ResourceConsent CreateConsent(string fileName) => new(verdict =>
    {
        if (Dispatcher.CheckAccess())
        {
            return AskOversized(fileName, verdict);
        }

        _oversizedQuestion.Wait();
        try
        {
            return Dispatcher.Invoke(() => IsLoaded && AskOversized(fileName, verdict), DispatcherPriority.Normal);
        }
        catch (Exception ex) when (ex is TaskCanceledException or OperationCanceledException or InvalidOperationException)
        {
            return false; // the dispatcher is shutting down
        }
        finally
        {
            _oversizedQuestion.Release();
        }
    });
}
