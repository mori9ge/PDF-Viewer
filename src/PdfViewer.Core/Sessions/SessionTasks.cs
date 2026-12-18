namespace PdfViewer.Core.Sessions;

/// <summary>Kinds of long-running work that keep a document busy (it cannot be closed silently meanwhile).</summary>
public enum SessionTaskKind
{
    /// <summary>Save or Save As (the document file is being replaced).</summary>
    Save,

    /// <summary>Pages are written into another file (extract).</summary>
    Export,

    /// <summary>A print job of this document is being assembled or spooled.</summary>
    Print,
}

/// <summary>
/// The running operations of one document (save, export, print), each with its own <see cref="CancellationTokenSource"/>
/// linked to the session's lifetime. Closing a document asks while any of them runs, can cancel them all and waits until
/// they have finished (<see cref="CancelAllAsync"/>). Rendering and text loading are not listed here: their schedulers are
/// canceled directly when the session is deactivated or disposed. UI thread for <see cref="Begin"/>; the handles may be
/// completed from any thread.
/// </summary>
public sealed class SessionTasks
{
    private readonly object _gate = new();
    private readonly List<Entry> _running = new();
    private readonly CancellationToken _lifetime;

    public SessionTasks(CancellationToken lifetime) => _lifetime = lifetime;

    /// <summary>Raised (on the thread that started or finished an operation) when <see cref="IsBusy"/> or the kinds changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Any operation is running.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_gate)
            {
                return _running.Count > 0;
            }
        }
    }

    /// <summary>Whether an operation of this kind is running.</summary>
    public bool IsRunning(SessionTaskKind kind)
    {
        lock (_gate)
        {
            return _running.Exists(e => e.Kind == kind);
        }
    }

    /// <summary>Kinds of the running operations (for messages: "Speichern läuft").</summary>
    public IReadOnlyList<SessionTaskKind> RunningKinds
    {
        get
        {
            lock (_gate)
            {
                return _running.Select(e => e.Kind).Distinct().ToList();
            }
        }
    }

    /// <summary>
    /// Registers an operation. Dispose the returned handle when the operation has ended (also after errors and cancel);
    /// its <see cref="SessionTask.Token"/> is canceled by <see cref="CancelAll"/> and when the session is disposed.
    /// </summary>
    public SessionTask Begin(SessionTaskKind kind)
    {
        var entry = new Entry(kind, CancellationTokenSource.CreateLinkedTokenSource(_lifetime));
        lock (_gate)
        {
            _running.Add(entry);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return new SessionTask(this, entry);
    }

    /// <summary>Requests cancellation of every running operation (does not wait).</summary>
    public void CancelAll()
    {
        List<Entry> running;
        lock (_gate)
        {
            running = _running.ToList();
        }

        foreach (var e in running)
        {
            e.TryCancel();
        }
    }

    /// <summary>Cancels every running operation and completes when all of them have ended (their handles disposed).</summary>
    public Task CancelAllAsync()
    {
        List<Entry> running;
        lock (_gate)
        {
            running = _running.ToList();
        }

        foreach (var e in running)
        {
            e.TryCancel();
        }

        return Task.WhenAll(running.Select(e => e.Ended.Task));
    }

    /// <summary>Completes when no operation is running any more (without canceling them).</summary>
    public Task WhenIdleAsync()
    {
        lock (_gate)
        {
            return Task.WhenAll(_running.Select(e => e.Ended.Task).ToList());
        }
    }

    private void End(Entry entry)
    {
        bool removed;
        lock (_gate)
        {
            removed = _running.Remove(entry);
        }

        if (!removed)
        {
            return;
        }

        entry.Cts.Dispose();
        entry.Ended.TrySetResult();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal sealed class Entry(SessionTaskKind kind, CancellationTokenSource cts)
    {
        private readonly object _gate = new();
        private bool _ended;

        public SessionTaskKind Kind { get; } = kind;

        public CancellationTokenSource Cts { get; } = cts;

        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void TryCancel()
        {
            lock (_gate)
            {
                if (!_ended)
                {
                    Cts.Cancel();
                }
            }
        }

        public bool MarkEnded()
        {
            lock (_gate)
            {
                if (_ended)
                {
                    return false;
                }

                _ended = true;
                return true;
            }
        }
    }

    /// <summary>Handle of a running operation; dispose it when the operation has ended.</summary>
    public sealed class SessionTask : IDisposable
    {
        private readonly SessionTasks _owner;
        private readonly Entry _entry;

        internal SessionTask(SessionTasks owner, Entry entry)
        {
            _owner = owner;
            _entry = entry;
            Token = entry.Cts.Token;
        }

        public SessionTaskKind Kind => _entry.Kind;

        /// <summary>Canceled by <see cref="CancelAll"/>, <see cref="CancelAllAsync"/> and when the session is disposed.</summary>
        public CancellationToken Token { get; }

        /// <summary>Cancels this operation (e.g. its "Abbrechen" button).</summary>
        public void Cancel() => _entry.TryCancel();

        public void Dispose()
        {
            if (_entry.MarkEnded())
            {
                _owner.End(_entry);
            }
        }
    }
}
