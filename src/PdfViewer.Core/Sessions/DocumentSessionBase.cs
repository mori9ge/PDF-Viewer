using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Sessions;

/// <summary>
/// Everything that belongs to ONE open document and is independent of WPF and PDFium (decision 58): file path and
/// name, the page list (<see cref="PageListModel"/> with the annotation store, the form values, the undo stack and the
/// dirty flag), the view state the tab is left with (scroll position, zoom, current page, text selection, search,
/// sidebar selection and scroll position) and the running operations (<see cref="Tasks"/>, each with its own
/// <see cref="CancellationTokenSource"/>). The app's <c>DocumentSession</c> derives from it and adds the source
/// documents and the render pipeline.
/// <para>
/// <see cref="Dispose"/> runs exactly once: it cancels the session's lifetime token (and with it every operation and
/// background load), then calls <see cref="DisposeCore"/>, where the derived class stops its jobs, releases native
/// handles and removes its entries from the shared caches.
/// </para>
/// </summary>
public abstract class DocumentSessionBase : ITabSession
{
    private readonly CancellationTokenSource _lifetime = new();
    private string _filePath;
    private bool _hasFile;
    private bool _isSaving;
    private int _disposed;

    protected DocumentSessionBase(string filePath, bool hasFile)
    {
        _filePath = filePath;
        _hasFile = hasFile;
        Tasks = new SessionTasks(_lifetime.Token);
        Tasks.Changed += (_, _) => RaiseStateChanged();
        Model.DirtyChanged += (_, _) => RaiseStateChanged();
    }

    /// <summary>Raised (UI thread) when the dirty flag, the busy state, the file or the name changed.</summary>
    public event EventHandler? StateChanged;

    /// <summary>The file the document belongs to (target of Save).</summary>
    public string FilePath
    {
        get => _filePath;
        set
        {
            if (!string.Equals(_filePath, value, StringComparison.Ordinal))
            {
                _filePath = value;
                RaiseStateChanged();
            }
        }
    }

    /// <summary>False while the document exists only in memory (e.g. an image opened as a new PDF): Save asks for a name.</summary>
    public bool HasFile
    {
        get => _hasFile;
        set
        {
            if (_hasFile != value)
            {
                _hasFile = value;
                RaiseStateChanged();
            }
        }
    }

    /// <summary>Normalized path for duplicate detection; null for documents without a file.</summary>
    public string? NormalizedPath => HasFile ? SessionPath.Normalize(FilePath) : null;

    public string DisplayName => Path.GetFileName(FilePath) is { Length: > 0 } name ? name : FilePath;

    /// <summary>The displayed pages with annotations, form values, undo history and dirty flag.</summary>
    public PageListModel Model { get; } = new();

    public bool IsDirty => Model.IsDirty;

    /// <summary>
    /// The document's sources are being rewritten (save, extract, assembling a print job): editing and starting another
    /// save are blocked, viewing is not. Per document, so another tab stays editable meanwhile.
    /// </summary>
    public bool IsSaving
    {
        get => _isSaving;
        set
        {
            if (_isSaving != value)
            {
                _isSaving = value;
                RaiseStateChanged();
            }
        }
    }

    /// <summary>Running operations (save, export, print).</summary>
    public SessionTasks Tasks { get; }

    public bool IsBusy => IsSaving || Tasks.IsBusy;

    /// <summary>Canceled when the session is disposed (background loads end with it).</summary>
    public CancellationToken Lifetime => _lifetime.Token;

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    // ---------------------------------------------------------------- view state of the tab (UI thread)

    /// <summary>Main view as it was left (restored on activation).</summary>
    public ViewState View { get; set; } = ViewState.Initial;

    /// <summary>Sidebar selection and scroll position as left.</summary>
    public SidebarState Sidebar { get; set; } = SidebarState.Initial;

    /// <summary>Search query, hits and current hit as left.</summary>
    public SearchState Search { get; set; } = SearchState.Empty;

    /// <summary>Text selection as left.</summary>
    public SelectionSnapshot TextSelection { get; set; } = SelectionSnapshot.Empty;

    /// <summary>Places left by internal link jumps (Alt+Left / Alt+Right, J4.7).</summary>
    public Links.NavigationHistory Navigation { get; } = new();

    public Task CancelBusyWorkAsync() => Tasks.CancelAllAsync();

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();
        try
        {
            DisposeCore();
        }
        finally
        {
            // The lifetime source is not disposed: late operations may still link to its (canceled) token.
            StateChanged = null;
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>Stops jobs, releases native handles, removes shared cache entries and temp files of this document.</summary>
    protected abstract void DisposeCore();

    protected void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
}
