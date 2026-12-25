using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using PdfViewer.App.Printing;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Print execution (H4): the dialog closes, a non-modal progress dialog shows the job. First the print PDF is assembled
/// from a snapshot (decision 56: during these milliseconds editing and saving are blocked, as while saving, so the
/// sources stay unchanged), then the sides are rendered and sent to the spooler on the print thread while the document
/// can be edited, saved or closed again. Cancel aborts the job in the spooler and deletes the temp files.
/// </summary>
public partial class MainWindow
{
    private CancellationTokenSource? _printCts;
    private Task? _printTask;

    /// <summary>A print job is running (one at a time; the print command is disabled meanwhile).</summary>
    internal bool IsPrinting => _printTask is { IsCompleted: false };

    private partial void StartPrintJob(DocumentSession session, PrintJobSettings settings, PrinterCapabilities caps) =>
        _printTask = RunPrintJobAsync(session, settings, caps, Canvas.CurrentPage, Thumbnails.Selection.Count > 0 ? Thumbnails.Selection.SelectedPages.ToList() : new List<int>());

    private async Task RunPrintJobAsync(DocumentSession session, PrintJobSettings settings, PrinterCapabilities caps, int currentPage, IReadOnlyList<int> selected)
    {
        // The job is an operation of its document: closing that tab asks first and cancels it (decision 60).
        using var operation = session.Tasks.Begin(SessionTaskKind.Print);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
        _printCts = cts;
        PrintJob? job = null;
        PrintProgressWindow? progressWindow = null;
        var sw = Stopwatch.StartNew();
        try
        {
            if (!await MayWriteAsync(session, "Drucken", opensHere: true))
            {
                return;
            }

            await session.WhenFormModelsLoadedAsync(); // flattening needs to know every field
            job = PrintJob.Create(session, settings, caps, currentPage, selected);
            progressWindow = new PrintProgressWindow(job.Name) { Owner = this, ShowActivated = PersistSettings };
            progressWindow.CancelRequested += (_, _) => cts.Cancel();
            progressWindow.Show();
            var progress = new Progress<PrintProgress>(p => progressWindow.Report(p));
            ((IProgress<PrintProgress>)progress).Report(new PrintProgress($"{job.Pages.Count} {(job.Pages.Count == 1 ? "Seite wird" : "Seiten werden")} zusammengesetzt …", 0));

            // 1. Assemble from the snapshot (sources unchanged meanwhile).
            session.IsSaving = true;
            CommandManager.InvalidateRequerySuggested();
            try
            {
                var assembleProgress = new Progress<double>(f => progressWindow.Report(new PrintProgress($"{job.Pages.Count} {(job.Pages.Count == 1 ? "Seite wird" : "Seiten werden")} zusammengesetzt …", f * 0.1)));
                var assembling = job;
                await Task.Run(() => assembling.Assemble(assembleProgress, cts.Token), cts.Token);
            }
            finally
            {
                session.IsSaving = false;
                CommandManager.InvalidateRequerySuggested();
            }

            // 2. Render and spool (independent of the document from here on).
            SetStatus($"Druck läuft: {job.Name}");
            await PrintJobRunner.RunAsync(job, progress, cts.Token);
            SetStatus($"Gedruckt: {job.Name} – {job.Plan?.Summary} an „{settings.PrinterName}“ übergeben ({sw.Elapsed.TotalSeconds:F1} s)");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Druck abgebrochen – der Auftrag wurde aus der Warteschlange entfernt");
        }
#pragma warning disable CA1031 // every print failure is shown as a message; the application stays stable
        catch (Exception ex)
#pragma warning restore CA1031
        {
            AppLog.Error($"print to {settings.PrinterName} failed", ex);
            SetStatus("Drucken fehlgeschlagen");
            if (PersistSettings)
            {
                MessageDialog.Show(this, "Drucken fehlgeschlagen", PrintErrors.Describe(ex, settings.PrinterName), MessageKind.Error);
            }
            else
            {
                LastPrintError = PrintErrors.Describe(ex, settings.PrinterName);
            }
        }
        finally
        {
            job?.Dispose(); // print PDF closed, temp folder deleted (also after cancel and errors)
            LastPrintTempFolder = job?.TempFolder;
            progressWindow?.Finish();
            _printCts = null;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Cancels a running print job (closing the window).</summary>
    private void CancelPrint() => _printCts?.Cancel();

    // ---------------------------------------------------------------- UI test access

    /// <summary>Temp folder of the last job (must be gone afterwards).</summary>
    internal string? LastPrintTempFolder { get; private set; }

    /// <summary>Error message of the last job (UI test: no message box).</summary>
    internal string? LastPrintError { get; private set; }

    /// <summary>Starts a job without the dialog and returns its task (UI test).</summary>
    internal Task PrintForTest(PrintJobSettings settings, PrinterCapabilities caps)
    {
        LastPrintError = null;
        StartPrintJob(_session ?? throw new InvalidOperationException("Kein Dokument geöffnet."), settings, caps);
        return _printTask!;
    }

    internal void CancelPrintForTest() => CancelPrint();

    /// <summary>Text of the status bar (UI test).</summary>
    internal string StatusTextForTest => StatusText.Text;
}
