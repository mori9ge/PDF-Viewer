namespace PdfViewer.Core.Sessions;

/// <summary>
/// What the tab manager of a window needs from an open document: identity (file path), the name shown on its
/// tab, whether it has unsaved changes or running operations, and disposal. Implemented by
/// <see cref="DocumentSessionBase"/> (the app's sessions) and by fakes in tests.
/// </summary>
public interface ITabSession : IDisposable
{
    /// <summary>The document's file (target of Save); for a document that exists only in memory, the proposed name.</summary>
    string FilePath { get; }

    /// <summary>False while the document exists only in memory (an image opened as a new PDF): never a duplicate of a file.</summary>
    bool HasFile { get; }

    /// <summary>Name on the tab (file name).</summary>
    string DisplayName { get; }

    /// <summary>Unsaved changes.</summary>
    bool IsDirty { get; }

    /// <summary>Save, export or print running: the document cannot be closed silently.</summary>
    bool IsBusy { get; }

    /// <summary>Cancels running operations (save, export, print) and completes when they have ended.</summary>
    Task CancelBusyWorkAsync();

    /// <summary>Raised when <see cref="IsDirty"/>, <see cref="IsBusy"/>, <see cref="FilePath"/> or the name changed (UI thread).</summary>
    event EventHandler? StateChanged;
}
