using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Core.Security;
using PdfViewer.Core.Sessions;
using PdfViewer.Pdfium;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Saving: Ctrl+S (into the document's file), Ctrl+Shift+S (Save As). The page list is assembled in the background
/// into a temporary file next to the target, which then replaces the target in one step (<see cref="AtomicFileWriter"/>):
/// the original is never damaged, also not on errors or cancellation. Afterwards the saved file is loaded as the new
/// (only) source and the document is clean again. Viewing stays possible while saving; editing that document is
/// blocked (<see cref="DocumentSessionBase.IsSaving"/>), other tabs stay editable. A save belongs to its session: it
/// finishes (and marks only that document as saved) also when another tab is active meanwhile.
/// </summary>
public partial class MainWindow
{
    /// <summary>Running save/extract operations per document (their "Abbrechen" button and progress).</summary>
    private readonly Dictionary<DocumentSession, SaveUiState> _saveUi = new();
    private bool _closeConfirmed;

    private void InitializeSaving()
    {
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) => SaveAsync(saveAs: false).Forget("save"), (_, e) => e.CanExecute = _session is not null && !IsSaving));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.SaveAs, (_, _) => SaveAsync(saveAs: true).Forget("save as"), (_, e) => e.CanExecute = _session is not null && !IsSaving));
        InputBindings.Add(new KeyBinding(ApplicationCommands.SaveAs, Key.S, ModifierKeys.Control | ModifierKeys.Shift));
        Closing += OnWindowClosing;
    }

    /// <summary>Saves the active document. Returns true if it was saved.</summary>
    internal Task<bool> SaveAsync(bool saveAs, string? targetOverride = null) =>
        _session is { } session ? SaveSessionAsync(session, saveAs, targetOverride) : Task.FromResult(false);

    /// <summary>Saves a document (active or not). Returns true if it was saved.</summary>
    /// <param name="security">How to write it, decided by the caller ("Passwortschutz entfernen", "Mit Passwort
    /// schützen"); null = decided here by <see cref="ResolveProtectionAsync"/> (protected documents are saved protected by
    /// default, decision 114).</param>
    internal async Task<bool> SaveSessionAsync(DocumentSession session, bool saveAs, string? targetOverride = null, OutputSecurity? security = null)
    {
        if (session.IsSaving || session.IsDisposed)
        {
            return false;
        }

        if (session == _session)
        {
            Canvas.CommitPendingEdits(); // a value being typed belongs to what is saved
        }

        if (!await MayWriteAsync(session, "Speichern", opensHere: false))
        {
            return false;
        }

        var target = targetOverride ?? session.FilePath;
        var way = targetOverride is null && !saveAs && session.HasFile ? ProtectionOperation.Save : ProtectionOperation.SaveAs;
        if (targetOverride is null && (saveAs || !session.HasFile))
        {
            var dialog = new SaveFileDialog
            {
                Title = "Speichern unter",
                Filter = "PDF-Dokumente (*.pdf)|*.pdf",
                FileName = Path.GetFileName(session.FilePath),
                InitialDirectory = Path.GetDirectoryName(session.FilePath),
                AddExtension = true,
                DefaultExt = ".pdf",
            };
            if (dialog.ShowDialog(this) != true)
            {
                return false;
            }

            target = dialog.FileName;
        }

        if (targetOverride is not null && SamePath(targetOverride, session.FilePath) && session.HasFile)
        {
            way = ProtectionOperation.Save;
        }

        // Decisions 113/114: protected documents are saved protected by default; without protection only with owner
        // rights and a clear question. Canceling here changes nothing (document, dirty flag, undo history).
        security ??= await ResolveProtectionAsync(session, way, target);
        if (security is null)
        {
            return false;
        }

        if (security.IsEncrypted)
        {
            ProtectedDocuments.Shared.Register(target); // its name never reaches the log, nor the last opened files (decision 119)
        }

        await session.WhenFormModelsLoadedAsync(); // the form rules need every field (usually read long ago)
        if (session.IsDisposed || session.IsSaving)
        {
            return false;
        }

        var pages = session.Model.Pages;
        using var operation = session.Tasks.Begin(SessionTaskKind.Save);
        session.IsSaving = true;
        ShowSaveProgress(session, operation, $"Speichern ({pages.Count} Seiten) …");
        var progress = new Progress<double>(p => ReportSaveProgress(session, p));
        var sw = Stopwatch.StartNew();
        try
        {
            var plan = await DocumentSaver.SaveAsync(session, target, _settings.FlattenFormsOnSave, progress, operation.Token, security);
            if (session.IsDisposed)
            {
                return true; // the tab was closed meanwhile (after canceling was no longer possible)
            }

            UpdateTitle();
            if (session == _session)
            {
                RefreshSidebarView(); // the saved file is a new source: its outline is read again (L5)
            }

            SetStatus($"Gespeichert: {Path.GetFileName(target)} ({pages.Count} Seiten, {sw.ElapsedMilliseconds} ms){(security.IsEncrypted ? ", passwortgeschützt (AES-256)" : string.Empty)}{FormPlanNote(plan)}");
            ShowFlattenNotice(session, plan);
            AppLog.Info(LogCategory.Document, $"save {target}: {pages.Count} pages in {sw.ElapsedMilliseconds} ms");
            return true;
        }
        catch (OperationCanceledException)
        {
            SetStatus("Speichern abgebrochen – die Datei ist unverändert");
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfOpenException or InvalidOperationException or ArgumentException)
        {
            AppLog.Error($"save {target} failed", ex);
            SetStatus("Speichern fehlgeschlagen");
            if (PersistSettings)
            {
                MessageDialog.Show(this, "Speichern fehlgeschlagen", $"{Path.GetFileName(target)}\n\n{ex.Message}\n\nDie Datei wurde nicht verändert.", MessageKind.Error);
            }
            return false;
        }
        finally
        {
            session.IsSaving = false;
            HideSaveProgress(session);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>"Abbrechen" in the status bar: cancels the save or extract of the active document.</summary>
    private void OnCancelSave(object sender, RoutedEventArgs e) => CancelSaveForTest();

    /// <summary>Same as the "Abbrechen" button (scripted UI test).</summary>
    internal void CancelSaveForTest()
    {
        if (_session is { } session && _saveUi.TryGetValue(session, out var state))
        {
            state.Operation.Cancel();
        }
    }

    // ---------------------------------------------------------------- progress in the status bar (per document)

    private void ShowSaveProgress(DocumentSession session, SessionTasks.SessionTask operation, string text)
    {
        _saveUi[session] = new SaveUiState(operation, text);
        RefreshSaveProgress();
    }

    private void ReportSaveProgress(DocumentSession session, double value)
    {
        if (_saveUi.TryGetValue(session, out var state))
        {
            state.Value = value;
            if (session == _session)
            {
                SaveProgress.Value = value;
            }
        }
    }

    private void HideSaveProgress(DocumentSession session)
    {
        _saveUi.Remove(session);
        RefreshSaveProgress();
    }

    /// <summary>The status bar shows the save of the active document (another tab's save goes on unseen).</summary>
    private void RefreshSaveProgress()
    {
        var state = _session is { } s && _saveUi.TryGetValue(s, out var st) ? st : null;
        SaveProgressPanel.Visibility = state is null ? Visibility.Collapsed : Visibility.Visible;
        SaveProgressText.Text = state?.Text ?? string.Empty;
        SaveProgress.Value = state?.Value ?? 0;
    }

    private sealed class SaveUiState(SessionTasks.SessionTask operation, string text)
    {
        public SessionTasks.SessionTask Operation { get; } = operation;

        public string Text { get; } = text;

        public double Value { get; set; }
    }
}
