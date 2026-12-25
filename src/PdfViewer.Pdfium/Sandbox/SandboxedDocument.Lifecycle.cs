using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>The worker behind the document (decision 168): losing it, replacing it, "Neu laden", closing.</summary>
public sealed partial class SandboxedDocument
{
    /// <summary>Raised on any thread when <see cref="Unavailable"/> changed.</summary>
    public event Action<SandboxedDocument>? AvailabilityChanged;

    /// <summary>Why the document cannot be read at the moment; null: it can (or a new worker is just starting).</summary>
    public WorkerFailure? Unavailable
    {
        get
        {
            lock (_gate)
            {
                return _unavailable;
            }
        }
    }

    /// <summary>Workers this document has lost so far.</summary>
    public int FailureCount
    {
        get
        {
            lock (_gate)
            {
                return _policy.Failures;
            }
        }
    }

    /// <summary>Process id of the current worker, or null while there is none (tests end it from outside).</summary>
    internal int? WorkerProcessId
    {
        get
        {
            lock (_gate)
            {
                return _connection is { IsCompletedSuccessfully: true } c && c.Result.IsAlive ? c.Result.Process.Id : null;
            }
        }
    }

    /// <summary>"Neu laden": a new worker opens the file as it was read. True if the document can be read again.</summary>
    public async Task<bool> ReloadAsync()
    {
        Task<WorkerConnection> starting;
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            if (_unavailable is null)
            {
                return true;
            }

            _policy.OnReload();
            _unavailable = null;
            _connection = starting = Task.Run(Reopen);
        }

        AvailabilityChanged?.Invoke(this);
        try
        {
            await starting.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DocumentUnavailableException or ObjectDisposedException)
        {
            return false;
        }

        // Background work that waited for this goes on.
        TaskCompletionSource waiting;
        lock (_gate)
        {
            waiting = _availableAgain;
            _availableAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        waiting.TrySetResult();
        return true;
    }

    private void Attach(WorkerConnection connection)
    {
        connection.AnnotationsRead = TakeAnnotations;
        connection.Lost += OnLost;
    }

    /// <summary>
    /// A worker is gone: replace it or say so (<see cref="WorkerRestartPolicy"/>). Called by the connection (any thread, before the
    /// waiting requests are released) and by requests that found it gone; only the first call for the current one counts.
    /// </summary>
    private void OnLost(WorkerConnection connection, WorkerFailure failure)
    {
        bool showError;
        lock (_gate)
        {
            if (_disposed || _unavailable is not null || !(_connection.IsCompletedSuccessfully && ReferenceEquals(_connection.Result, connection)))
            {
                return;
            }

            showError = _policy.OnFailure(failure) == WorkerRecovery.ShowError;
            if (showError)
            {
                _unavailable = failure;
            }
            else
            {
                _connection = Task.Run(Reopen);
            }
        }

        BackgroundTasks.Run(connection.Dispose, "end lost PDF worker"); // not here: this may be its own thread
        if (showError)
        {
            AvailabilityChanged?.Invoke(this);
        }
    }

    /// <summary>Starts another worker for the same file. If that fails too, the document becomes unavailable.</summary>
    private WorkerConnection Reopen()
    {
        WorkerConnection? connection = null;
        var ready = false;
        WorkerFailure failure;
        using var file = Reference(); // the document may be closed while this runs
        try
        {
            connection = WorkerPool.Take();
            Attach(connection);
            var (info, _) = SendOpen(connection, file, _password);
            if (info == _info)
            {
                connection.Request(new PageSizesRequest(), p => WorkerResponse.ReadPageSizes(p, PageCount), CancellationToken.None);
                ready = true;
                return connection;
            }

            failure = WorkerFailure.InvalidResponse; // the same bytes, but another document
        }
        catch (SandboxStartException ex)
        {
            LogStartFailure(ex);
            failure = WorkerFailure.StartFailed;
        }
        catch (WorkerLostException ex)
        {
            failure = ex.Failure;
        }
        catch (WorkerRequestException)
        {
            failure = WorkerFailure.Crashed;
        }
        finally
        {
            if (!ready)
            {
                connection?.Dispose();
            }
        }

        lock (_gate)
        {
            _policy.OnFailure(failure);
            _unavailable = failure;
        }

        AvailabilityChanged?.Invoke(this);
        throw new DocumentUnavailableException(failure);
    }

    internal static void LogStartFailure(SandboxStartException ex) =>
        AppLog.Error(LogCategory.General, $"sandbox: worker not started: {ex.Step}, 0x{ex.Code:X8}");

    /// <summary>A request whose priority decides how it behaves while the document is unavailable (<see cref="Run{T}"/>).</summary>
    private T Ask<T>(WorkerRequest request, AnswerReader<T> read, CancellationToken cancellationToken) =>
        Run(c => c.Request(request, read, cancellationToken), request.Priority, cancellationToken);

    /// <summary>
    /// Runs a request on the current worker, or on its successor if it is lost meanwhile. While the document is unavailable,
    /// background work (the search index) waits for "Neu laden"; everything else fails at once.
    /// </summary>
    /// <exception cref="DocumentUnavailableException">The document cannot be read at the moment.</exception>
    private T Run<T>(Func<WorkerConnection, T> request, WorkPriority priority, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task<WorkerConnection> current;
            WorkerFailure? unavailable;
            Task again;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                (current, unavailable, again) = (_connection, _unavailable, _availableAgain.Task);
            }

            if (unavailable is { } failure)
            {
                if (priority != WorkPriority.Background)
                {
                    throw new DocumentUnavailableException(failure);
                }

                Task.WaitAny(new[] { again }, cancellationToken); // canceled when the document is closed: seen above
                continue;
            }

            Task.WaitAny(new Task[] { current }, cancellationToken);
            if (!current.IsCompletedSuccessfully)
            {
                _ = current.Exception; // the restart failed: the state says so now (or the document was closed)
                continue;
            }

            var connection = current.Result;
            try
            {
                return request(connection);
            }
            catch (WorkerLostException ex)
            {
                OnLost(connection, ex.Failure);
            }
            catch (ObjectDisposedException) when (!connection.IsAlive)
            {
                // A lost worker was cleaned up while this request was on its way, or the document was closed.
            }
            catch (WorkerRequestException ex)
            {
                throw new InvalidOperationException(ex.Error switch
                {
                    WorkerError.TooLarge => "Die Seite ist für diesen Maßstab zu groß.",
                    WorkerError.PageUnreadable => "Die Seite kann nicht geladen werden.",
                    _ => "Die Seite konnte nicht gelesen werden.",
                });
            }
        }
    }

    /// <summary>A worker that nobody needs any more ends as soon as it has started.</summary>
    private static void Abandon(Task<WorkerConnection> starting) => starting.ContinueWith(
        static t =>
        {
            if (t.IsCompletedSuccessfully)
            {
                t.Result.Dispose();
            }
            else
            {
                _ = t.Exception; // it did not start: nothing to end, and nobody waits for it
            }
        },
        CancellationToken.None,
        TaskContinuationOptions.None,
        TaskScheduler.Default).Forget("end PDF worker");

    /// <summary>Ends the worker at once and frees the file. Safe on any thread; a request still waiting ends with <see cref="ObjectDisposedException"/>.</summary>
    public void Dispose()
    {
        Task<WorkerConnection> current;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            current = _connection;
        }

        Abandon(current);
        _availableAgain.TrySetCanceled();
        _file.Dispose();
        Interlocked.Decrement(ref _liveCount);
    }
}
