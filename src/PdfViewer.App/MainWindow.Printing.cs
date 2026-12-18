using System.Windows.Input;
using PdfViewer.App.Printing;
using PdfViewer.App.Settings;

namespace PdfViewer.App;

/// <summary>
/// Printing (H3/H4): Ctrl+P, the toolbar button "Drucken" and the context menus open the print dialog, which opens at
/// once (printers load in the background). Disabled without a document and while a save runs.
/// </summary>
public partial class MainWindow
{
    private PrintDialogWindow? _printDialog;

    private void InitializePrinting()
    {
        // ApplicationCommands.Print carries Ctrl+P as its default gesture.
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Print, (_, _) => ShowPrintDialog(), (_, e) => e.CanExecute = CanPrint));
    }

    /// <summary>A document is open and its sources are not being rewritten (save, extract, print assembly).</summary>
    private bool CanPrint => _session is not null && !IsSaving && _printDialog is null && !IsPrinting;

    private void ShowPrintDialog()
    {
        if (_session is not { } session || !CanPrint)
        {
            return;
        }

        var selected = Thumbnails.Selection.Count > 0 ? Thumbnails.Selection.SelectedPages.ToList() : new List<int>();
        var dialog = new PrintDialogWindow(session, _settings, Canvas.CurrentPage, selected) { Owner = this };
        _printDialog = dialog;
        bool? ok;
        try
        {
            ok = dialog.ShowDialog();
        }
        finally
        {
            _printDialog = null;
        }

        if (ok == true && dialog.Result is { } settings && dialog.ResultCapabilities is { } caps)
        {
            if (PersistSettings)
            {
                SettingsService.Save();
            }

            StartPrintJob(session, settings, caps);
        }
    }

    /// <summary>The dialog opened by <see cref="ShowPrintDialog"/>, opened non-modally for the scripted UI test.</summary>
    internal PrintDialogWindow OpenPrintDialogForTest()
    {
        var session = _session ?? throw new InvalidOperationException("Kein Dokument geöffnet.");
        var selected = Thumbnails.Selection.Count > 0 ? Thumbnails.Selection.SelectedPages.ToList() : new List<int>();
        var dialog = new PrintDialogWindow(session, _settings, Canvas.CurrentPage, selected) { Owner = this, ShowActivated = false };
        dialog.Show();
        return dialog;
    }

    private partial void StartPrintJob(Viewing.DocumentSession session, PrintJobSettings settings, PrinterCapabilities caps);
}
