using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Security;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App;

/// <summary>
/// "Als PDF/A speichern …" (decisions 190–192): writes a new file with the current state of the document, unsaved changes included. The document
/// itself stays as it is, also its unsaved changes. In this order: protected documents ask whether an unprotected file is wanted, the
/// document is converted in memory, the user sees what is lost (or why it can only become pictures) and chooses the target, the file is checked
/// and only then put there. Whoever cancels at any step gets no file.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand SaveAsArchiveCommand = new("Als PDF/A speichern …", nameof(SaveAsArchiveCommand), typeof(MainWindow));

    private const string ArchiveTitle = "Als PDF/A speichern";
    private const string ArchiveCanceled = "Als PDF/A speichern abgebrochen – es wurde keine Datei geschrieben";
    private const string OriginalIsTarget = "Das geöffnete Dokument bleibt unverändert und kann deshalb nicht das Ziel sein. Bitte einen anderen Namen wählen.";

    /// <summary>Shows what a conversion loses; true if the user agrees. The UI test replaces it.</summary>
    internal Func<ArchivePrompt, bool> AskArchive { get; set; } = null!;

    private void InitializeArchive()
    {
        AskArchive = prompt => ArchiveDialog.Ask(this, prompt);
        CommandBindings.Add(new CommandBinding(SaveAsArchiveCommand, (_, _) => SaveAsArchiveAsync().Forget("save as PDF/A"), (_, e) => e.CanExecute = _session is not null && !IsSaving));
    }

    /// <summary>True if a file was written.</summary>
    internal async Task<bool> SaveAsArchiveAsync(string? targetOverride = null)
    {
        if (_session is not { } session || session.IsSaving || session.IsDisposed)
        {
            return false;
        }

        Canvas.CommitPendingEdits(); // a value being typed belongs to what is saved
        if (!await MayWriteAsync(session, ArchiveTitle) || await ResolveProtectionAsync(session, ProtectionOperation.Archive) is not { } security)
        {
            return false;
        }

        if (await PrepareArchiveAsync(session, asPictures: false, security) is not { } draft)
        {
            return false;
        }

        var name = Path.GetFileName(session.FilePath);
        if (draft.Verdict == ArchiveVerdict.Impossible)
        {
            SetStatus("Keine Umwandlung in PDF/A möglich");
            ShowWarning(ArchiveTitle, $"„{name}“ lässt sich nicht in PDF/A umwandeln.\n\n{string.Join("\n\n", ArchivePolicy.Of(draft.Findings, ArchiveEffect.Blocked).Select(ArchivePolicy.Describe))}");
            return false;
        }

        if (draft.Verdict != ArchiveVerdict.Faithful && !AskArchive(new ArchivePrompt(name, draft.Findings)))
        {
            SetStatus(ArchiveCanceled);
            return false;
        }

        var asPictures = draft.Verdict == ArchiveVerdict.OnlyAsPictures;
        if ((targetOverride ?? AskArchiveTarget(session)) is not { } target)
        {
            SetStatus(ArchiveCanceled);
            return false;
        }

        if (SamePath(target, session.FilePath))
        {
            ShowWarning(ArchiveTitle, OriginalIsTarget);
            return false;
        }

        if (asPictures && await PrepareArchiveAsync(session, asPictures: true, security) is var pictures)
        {
            if (pictures is null)
            {
                return false;
            }

            draft = pictures;
        }

        return await WriteArchiveAsync(session, draft, target, asPictures);
    }

    private Task<ArchiveDraft?> PrepareArchiveAsync(DocumentSession session, bool asPictures, OutputSecurity security) =>
        RunArchiveStepAsync(session, asPictures ? "Seiten als Bilder zeichnen …" : "In PDF/A umwandeln …", async (progress, token) =>
        {
            await session.WhenFormModelsLoadedAsync(); // the fields are burnt in with their current values
            return await ArchiveWriter.PrepareAsync(session, asPictures, security, progress, token);
        });

    private async Task<bool> WriteArchiveAsync(DocumentSession session, ArchiveDraft draft, string target, bool asPictures)
    {
        var sw = Stopwatch.StartNew();
        return await RunArchiveStepAsync(session, "PDF/A schreiben und prüfen …", async (progress, token) =>
        {
            await ArchiveWriter.WriteAsync(draft, target, progress, token);
            SetStatus($"Als PDF/A-2b gespeichert: {Path.GetFileName(target)} ({draft.Pages} Seiten{(asPictures ? " als Bilder" : string.Empty)})");
            AppLog.Info(LogCategory.Document, $"archive {target}: written and checked in {sw.ElapsedMilliseconds} ms");
            return target;
        }) is not null;
    }

    /// <summary>One step in the background, with progress and "Abbrechen" in the status bar. Null: canceled or failed (the user was told).</summary>
    private async Task<TResult?> RunArchiveStepAsync<TResult>(DocumentSession session, string text, Func<IProgress<double>, CancellationToken, Task<TResult>> step)
        where TResult : class
    {
        if (session.IsSaving || session.IsDisposed)
        {
            return null;
        }

        using var operation = session.Tasks.Begin(SessionTaskKind.Export);
        session.IsSaving = true; // the sources must stay as they are
        ShowSaveProgress(session, operation, text);
        try
        {
            return await step(new Progress<double>(p => ReportSaveProgress(session, p)), operation.Token);
        }
        catch (OperationCanceledException)
        {
            SetStatus(ArchiveCanceled);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            AppLog.Error("save as PDF/A failed", ex);
            SetStatus("Als PDF/A speichern fehlgeschlagen");
            ShowWarning(ArchiveTitle, $"Es wurde keine Datei geschrieben.\n\n{ex.Message}");
        }
        finally
        {
            session.IsSaving = false;
            HideSaveProgress(session);
            CommandManager.InvalidateRequerySuggested();
        }

        return null;
    }

    /// <summary>The target, never the document's own file; null = canceled.</summary>
    private string? AskArchiveTarget(DocumentSession session)
    {
        while (AskTarget(session, ArchiveTitle, "_PDF-A") is { } target)
        {
            if (!SamePath(target, session.FilePath))
            {
                return target;
            }

            ShowWarning(ArchiveTitle, OriginalIsTarget);
        }

        return null;
    }
}
