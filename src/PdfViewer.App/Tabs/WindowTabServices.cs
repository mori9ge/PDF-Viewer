using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Limits;
using PdfViewer.Core.Sessions;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Tabs;

/// <summary>
/// Opens documents for a window's <see cref="TabManager{TSession}"/>: reading and parsing the file and building the
/// session happen in the background (the tab shows a loading indicator meanwhile); only the password dialog runs on
/// the UI thread. Errors become <see cref="TabOpenException"/> with the message the user sees.
/// </summary>
internal sealed class SessionFactory(MainWindow owner) : ITabSessionFactory<DocumentSession>
{
    public async Task<DocumentSession> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(path);
        string? password = null;
        var retry = false;

        // One consent for the whole opening: a question answered before the password prompt is not asked again on retry.
        var consent = owner.CreateConsent(fileName);
        while (true)
        {
            DocumentSession? session;
            PdfOpenException? error;
            try
            {
                var sw = Stopwatch.StartNew();
                (session, error) = await Task.Run(() => Create(path, password, consent), cancellationToken).ConfigureAwait(true);
                if (session is not null)
                {
                    AppLog.Info(LogCategory.Document, string.Create(CultureInfo.InvariantCulture, $"perf: open {fileName}: {sw.Elapsed.TotalMilliseconds:F0} ms in the background"));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw new TabOpenException(ex.Message, ex);
            }

            if (session is not null)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    session.Dispose();
                    cancellationToken.ThrowIfCancellationRequested();
                }

                return session;
            }

            if (error is null)
            {
                throw new TabOpenException("Das Dokument konnte nicht geöffnet werden.");
            }

            if (error.Error == PdfOpenError.Declined)
            {
                // "Nein" to the question about a large file (decision 110): like canceling the password prompt.
                owner.ShowStatus("Öffnen abgebrochen");
                throw new OperationCanceledException("large file declined");
            }

            if (!error.IsPasswordProblem)
            {
                throw new TabOpenException(error.Message, error);
            }

            // A protected file (or a wrong password): the normal way, not an exception (decision 96).
            ProtectedDocuments.Shared.Register(path); // before anything is logged about it (decision 119)
            password = owner.AskPassword(new PasswordRequest(fileName, PasswordPrompt.Open, retry));
            if (password is null)
            {
                owner.ShowStatus("Öffnen abgebrochen");
                throw new OperationCanceledException("password dialog canceled");
            }

            retry = true;
        }
    }

    public Task<bool> SaveAsync(DocumentSession session) => owner.SaveSessionAsync(session, saveAs: false);

    /// <summary>
    /// Worker thread: reads the file into memory (no file lock), has it parsed in the PDF worker (decision 167) and builds the session. A file that cannot be
    /// opened (password needed or wrong, damaged, unreadable, beyond the limits, declined) comes back as the error, not
    /// thrown (decision 96). <paramref name="consent"/> checks the limits and asks (decision 110).
    /// </summary>
    internal static (DocumentSession? Session, PdfOpenException? Error) Create(string path, string? password, ResourceConsent consent)
    {
        var opened = SandboxedDocument.TryOpen(path, password, consent);
        if (opened.Document is { IsEncrypted: true })
        {
            ProtectedDocuments.Shared.Register(path); // also a file whose user password is empty (decision 119)
        }

        if (opened.Document is not { } document)
        {
            return (null, opened.Error);
        }

        try
        {
            var sources = new PdfiumSources();
            var source = sources.Add(document, Path.GetFileName(path), Path.GetFullPath(path));
            return (new DocumentSession(sources, source), null);
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }
}

/// <summary>The questions of closing tabs and windows as WPF dialogs owned by the window.</summary>
internal sealed class TabDialogService(Window owner) : IDialogService
{
    public SaveChoice AskSaveChanges(ITabSession session) => Map((owner as MainWindow)?.AskUnsaved?.Invoke(session.DisplayName) ?? UnsavedChangesDialog.Ask(owner, session.DisplayName));

    public SaveChoice AskSaveChanges(IReadOnlyList<ITabSession> sessions) =>
        Map(UnsavedChangesDialog.Ask(owner, sessions.Select(s => s.DisplayName).ToList()));

    public bool AskCancelRunningWork(ITabSession session)
    {
        var kinds = session is DocumentSessionBase s ? s.Tasks.RunningKinds : Array.Empty<SessionTaskKind>();
        var what = kinds.Contains(SessionTaskKind.Print) ? "wird gerade gedruckt"
            : kinds.Contains(SessionTaskKind.Export) ? "wird gerade exportiert"
            : "wird gerade gespeichert";
        return ConfirmDialog.Ask(owner, "Vorgang läuft", $"„{session.DisplayName}“ {what}.\n\nVorgang abbrechen und schließen?");
    }

    public void ShowOpenError(string path, string message)
    {
        if (owner is MainWindow window)
        {
            window.ShowStatus($"Fehler: {message}");
            if (!window.PersistSettings)
            {
                window.LastOpenError = message; // scripted UI test: no message box
                return;
            }
        }

        MessageDialog.Show(owner, "PDF kann nicht geöffnet werden", $"{Path.GetFileName(path)}\n\n{message}", MessageKind.Warning);
    }

    private static SaveChoice Map(UnsavedChangesChoice choice) => choice switch
    {
        UnsavedChangesChoice.Save => SaveChoice.Save,
        UnsavedChangesChoice.Discard => SaveChoice.Discard,
        _ => SaveChoice.Cancel,
    };
}
