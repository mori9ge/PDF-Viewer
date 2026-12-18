namespace PdfViewer.Core.Sessions;

/// <summary>Answer to "Änderungen speichern?" (one document) or "Alle speichern / Nichts speichern / Abbrechen" (several).</summary>
public enum SaveChoice
{
    /// <summary>Save (all) first, then close.</summary>
    Save,

    /// <summary>Close without saving (all).</summary>
    Discard,

    /// <summary>Close nothing (more); the whole operation stops.</summary>
    Cancel,
}

/// <summary>
/// The questions and messages of closing and opening tabs. The app shows dialogs; tests answer with fakes. All calls
/// come on the UI thread and block until answered.
/// </summary>
public interface IDialogService
{
    /// <summary>Unsaved changes in one document: Save / Don't save / Cancel.</summary>
    SaveChoice AskSaveChanges(ITabSession session);

    /// <summary>Closing a window with several changed documents: one question with the list (Save all / Save nothing / Cancel).</summary>
    SaveChoice AskSaveChanges(IReadOnlyList<ITabSession> sessions);

    /// <summary>A save, export or print of the document is running. True: cancel it and close; false: keep the tab open.</summary>
    bool AskCancelRunningWork(ITabSession session);

    /// <summary>Opening failed (damaged, unreadable, not a PDF): the message is shown, no tab remains.</summary>
    void ShowOpenError(string path, string message);
}

/// <summary>Opens and saves documents for a <see cref="TabManager{TSession}"/> (the app: PDFium in the background).</summary>
public interface ITabSessionFactory<TSession>
    where TSession : class, ITabSession
{
    /// <summary>
    /// Opens the document at the (normalized) path, off the UI thread where it is slow. Throws
    /// <see cref="TabOpenException"/> (or any other exception) with a user-facing message when it cannot be opened,
    /// <see cref="OperationCanceledException"/> when the user canceled (e.g. the password dialog) or the tab was closed.
    /// </summary>
    Task<TSession> OpenAsync(string path, CancellationToken cancellationToken);

    /// <summary>Saves the document (asks for a name if it has no file). False when saving failed or was canceled.</summary>
    Task<bool> SaveAsync(TSession session);
}

/// <summary>A document could not be opened; the message is shown to the user.</summary>
public sealed class TabOpenException : Exception
{
    public TabOpenException()
    {
    }

    public TabOpenException(string message)
        : base(message)
    {
    }

    public TabOpenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The active tab or the active session of a window changed.</summary>
public sealed class ActiveChangedEventArgs<T>(T? previous, T? current) : EventArgs
    where T : class
{
    public T? Previous { get; } = previous;

    public T? Current { get; } = current;
}
