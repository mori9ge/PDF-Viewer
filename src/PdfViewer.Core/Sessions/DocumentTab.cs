namespace PdfViewer.Core.Sessions;

/// <summary>
/// One tab of a window: a document while it is being opened (<see cref="IsLoading"/>, only the path is known) and
/// afterwards its session. The tab bar shows name, full path, loading indicator and dirty marker from here.
/// </summary>
public sealed class DocumentTab<TSession>
    where TSession : class, ITabSession
{
    private readonly string _pendingPath;

    internal DocumentTab(string pendingPath, TSession? session)
    {
        _pendingPath = pendingPath;
        Session = session;
        if (session is not null)
        {
            session.StateChanged += OnSessionStateChanged;
        }
    }

    /// <summary>Raised when the session finished loading or its name, dirty or busy state changed (UI thread).</summary>
    public event EventHandler? Changed;

    /// <summary>The document; null while it is still being opened.</summary>
    public TSession? Session { get; private set; }

    public bool IsLoading => Session is null;

    /// <summary>Full path (tooltip, "Pfad kopieren").</summary>
    public string FilePath => Session?.FilePath ?? _pendingPath;

    /// <summary>Name on the tab.</summary>
    public string DisplayName => Session?.DisplayName ?? (Path.GetFileName(_pendingPath) is { Length: > 0 } name ? name : _pendingPath);

    public bool IsDirty => Session?.IsDirty == true;

    public bool IsBusy => Session?.IsBusy == true;

    /// <summary>Normalized path for duplicate detection; null for a document without a file (never a duplicate).</summary>
    public string? Key => Session is { } s
        ? (s.HasFile ? SessionPath.Normalize(s.FilePath) : null)
        : SessionPath.Normalize(_pendingPath);

    /// <summary>Cancels the open while loading (the tab was closed before the document arrived).</summary>
    internal CancellationTokenSource? LoadCancellation { get; set; }

    /// <summary>Tab that was active when this one was opened (activated again if opening fails).</summary>
    internal DocumentTab<TSession>? OpenedFrom { get; set; }

    /// <summary>Close is in progress (dialogs open, saving): a second close request is ignored.</summary>
    internal bool IsClosing { get; set; }

    internal void SetSession(TSession session)
    {
        Session = session;
        session.StateChanged += OnSessionStateChanged;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Unhooks the session (closed or detached): the tab no longer follows it.</summary>
    internal TSession? Release()
    {
        var session = Session;
        if (session is not null)
        {
            session.StateChanged -= OnSessionStateChanged;
        }

        Changed = null;
        return session;
    }

    public override string ToString() => DisplayName;

    private void OnSessionStateChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
