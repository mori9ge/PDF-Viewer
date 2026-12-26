using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>Reads the payload of an answer; throws <see cref="WireFormatException"/> if it does not fit the request.</summary>
internal delegate T AnswerReader<out T>(ReadOnlySpan<byte> payload);

/// <summary>
/// One running worker and the conversation with it (decision 165). Requests may come from several threads; each blocks until its
/// answer is there, its token is canceled or the worker is lost. A reader thread takes the answers; a timer watches the time
/// limits. The worker counts as taken over: an answer that breaks the protocol ends it (<see cref="WorkerFailure.InvalidResponse"/>).
/// </summary>
internal sealed class WorkerConnection : IDisposable
{
    private const string StepWorkerEnded = "worker ended";

    private readonly SandboxedProcess _process;
    private readonly object _writeGate = new();
    private readonly object _gate = new();
    private readonly Dictionary<int, PendingRequest> _pending = new();
    private readonly WorkerWatchdog _watchdog = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Timer _timer;
    private int _nextId;
    private bool _disposed;
    private bool _receiving;
    private WorkerFailure? _failure;

    private WorkerConnection(SandboxedProcess process)
    {
        _process = process;
        Buffers = new BitmapBuffers(this);
        _watchdog.OnSent(0, WorkerMessage.Hello, _clock.Elapsed);
        _timer = new Timer(_ => CheckTime(), null, 1000, 1000);
        new Thread(ReadAnswers) { IsBackground = true, Name = "PDF worker answers", Priority = ThreadPriority.AboveNormal }.Start();
    }

    /// <summary>Time limits for all workers (tests); null: the limits of <see cref="WorkerWatchdog"/>.</summary>
    internal static TimeSpan? TimeLimitForTests { get; set; }

    /// <summary>Raised once, on any thread, when the worker is lost (not when <see cref="Dispose"/> ends it).</summary>
    public event Action<WorkerConnection, WorkerFailure>? Lost;

    /// <summary>Annotations of a page, in the order the worker loads pages; on the reader thread, before the answer they belong to.</summary>
    public AnswerReader<bool>? AnnotationsRead { get; set; }

    /// <summary>
    /// Parts and progress of a file a writing worker puts together (decision 171), on the reader thread, before the answer. What it
    /// returns becomes the error of the request. Null: the worker may not send any.
    /// </summary>
    public Func<WireFrame, Exception?>? OutputReceived { get; set; }

    /// <summary>What the worker was told last (form model and values); guarded by the write lock, see <see cref="Request{T}"/>.</summary>
    public object? SentState { get; set; }

    public BitmapBuffers Buffers { get; }

    public SandboxedProcess Process => _process;

    public bool IsAlive
    {
        get
        {
            lock (_gate)
            {
                return _failure is null && !_disposed;
            }
        }
    }

    /// <summary>Starts a worker; returns once it runs with PDFium loaded.</summary>
    /// <exception cref="SandboxStartException">It could not be started with its restrictions.</exception>
    /// <param name="memoryLimit">See <see cref="WorkerLauncher.Start"/>.</param>
    /// <param name="printing">See <see cref="WorkerLauncher.Start"/>.</param>
    public static WorkerConnection Start(long? memoryLimit = null, bool printing = false)
    {
        var lessPrivileged = WorkerLauncher.IsLessPrivileged;
        try
        {
            return Start(lessPrivileged, memoryLimit, printing);
        }
        catch (SandboxStartException ex) when (lessPrivileged && ex.Step == StepWorkerEnded && ex.Code is not (WorkerExit.NoPdfium or WorkerExit.BadRequest))
        {
            // This Windows does not run it as LPAC: the ordinary app container, also without network and files of the user
            // (decision 166). No document was involved yet, so no file can cause this.
            var connection = Start(lessPrivileged: false, memoryLimit, printing);
            WorkerLauncher.UseAppContainer();
            return connection;
        }
    }

    private static WorkerConnection Start(bool lessPrivileged, long? memoryLimit, bool printing)
    {
        var connection = new WorkerConnection(WorkerLauncher.Start(lessPrivileged, memoryLimit, printing));
        try
        {
            connection._ready.Task.GetAwaiter().GetResult();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Sends <paramref name="request"/> and waits for the answer.</summary>
    /// <param name="before">Runs under the write lock right before sending and may return messages to send first (state the request
    /// needs); nothing of another thread gets in between.</param>
    /// <param name="buffer">The shared buffer of the request: returned to <see cref="Buffers"/> when the worker is done with it, also
    /// after a cancellation or an error. Only on success the caller returns it, after reading.</param>
    /// <exception cref="WorkerLostException">The worker ended, hung or broke the protocol.</exception>
    /// <exception cref="WorkerRequestException">The worker could not answer this request and goes on.</exception>
    public T Request<T>(WorkerRequest request, AnswerReader<T> read, CancellationToken cancellationToken, Func<WorkerConnection, IEnumerable<WorkerRequest>>? before = null, BitmapBuffer? buffer = null)
    {
        var pending = new PendingRequest(buffer);
        var id = Register(request, pending, cancellationToken);
        Send(request, id, before);
        WireFrame answer;
        try
        {
            answer = pending.Wait(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // The answer still comes (the worker drops the request or finishes it) and frees the buffer. Not on this thread: a
            // cancellation may come from the user interface, which must never wait for the pipe.
            BackgroundTasks.Run(() => Send(new CancelRequest(), id), "cancel worker request");
            throw;
        }

        var done = false;
        try
        {
            if (answer.Kind == WorkerMessage.Failed)
            {
                var error = Read(answer.Payload, WorkerResponse.ReadError);
                throw error == WorkerError.Canceled && cancellationToken.IsCancellationRequested
                    ? new OperationCanceledException(cancellationToken)
                    : new WorkerRequestException(error);
            }

            var result = Read(answer.Payload, read);
            done = true;
            return result;
        }
        finally
        {
            if (!done && buffer is not null)
            {
                Buffers.Return(buffer);
            }
        }
    }

    /// <summary>Notes the request before it is sent. From then on its buffer belongs to it.</summary>
    private int Register(WorkerRequest request, PendingRequest pending, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_failure is { } failure)
                {
                    throw new WorkerLostException(failure);
                }

                var id = ++_nextId;
                _pending.Add(id, pending);
                _watchdog.OnSent(id, request.Kind, _clock.Elapsed);
                return id;
            }
        }
        catch
        {
            pending.Buffer?.Dispose(); // never sent
            throw;
        }
    }

    /// <summary>Sends a message without an answer. A lost worker is ignored: its successor starts fresh.</summary>
    public void Post(WorkerRequest request) => Send(request, 0);

    /// <summary>Reads an answer; one that breaks the protocol ends the worker.</summary>
    private T Read<T>(byte[] payload, AnswerReader<T> read)
    {
        try
        {
            return read(payload);
        }
        catch (WireFormatException)
        {
            Fail(WorkerFailure.InvalidResponse);
            throw new WorkerLostException(WorkerFailure.InvalidResponse);
        }
    }

    private void Send(WorkerRequest request, int id, Func<WorkerConnection, IEnumerable<WorkerRequest>>? before = null)
    {
        try
        {
            lock (_writeGate)
            {
                if (before is not null)
                {
                    foreach (var first in before(this))
                    {
                        WriteFrame(first, 0);
                    }
                }

                WriteFrame(request, id);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The worker is ending: the reader thread notices it, says why and frees whoever waits.
        }
    }

    private void WriteFrame(WorkerRequest request, int id)
    {
        using var writer = request.Write(id); // overwritten when it holds passwords (decision 166)
        _process.Input.Write(writer.Finish());
    }

    private void ReadAnswers()
    {
        var failure = WorkerFailure.InvalidResponse;
        try
        {
            while (WireFrame.Read(_process.Output, WireLimits.FromWorker) is { } frame && frame.Kind != WorkerMessage.CrashText)
            {
                Handle(frame);
            }

            failure = Diagnose();
        }
        catch (WireFormatException)
        {
            // failure: InvalidResponse
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            failure = Diagnose();
        }
#pragma warning disable CA1031 // whatever an answer causes here ends this worker, never the app
        catch (Exception ex)
#pragma warning restore CA1031
        {
            AppLog.Warning(LogCategory.General, $"sandbox: answer could not be handled: {ex.GetType().Name}");
        }

        Fail(failure);
    }

    private void Handle(WireFrame frame)
    {
        switch (frame.Kind)
        {
            case WorkerMessage.Hello when !_ready.Task.IsCompleted:
                WorkerResponse.ReadHello(frame.Payload);
                lock (_gate)
                {
                    _watchdog.OnAnswered(0, _clock.Elapsed);
                }

                _ready.TrySetResult();
                break;
            case WorkerMessage.AnnotationsRead when AnnotationsRead is { } handler:
                handler(frame.Payload);
                break;
            case WorkerMessage.Progress or WorkerMessage.Output when OutputReceived is { } receive:
                Receive(frame, receive);
                break;
            case WorkerMessage.Done or WorkerMessage.Failed:
                PendingRequest? pending;
                lock (_gate)
                {
                    if (!_pending.Remove(frame.RequestId, out pending))
                    {
                        throw new WireFormatException("answer to an unknown request");
                    }

                    _watchdog.OnAnswered(frame.RequestId, _clock.Elapsed);
                }

                if (!pending.Complete(frame) && pending.Buffer is { } abandoned)
                {
                    Buffers.Return(abandoned);
                }

                break;
            default:
                throw new WireFormatException("unexpected message");
        }
    }

    /// <summary>Hands on a part of a file. While it is being written (a slow drive) the worker waits for this process, not the other way round.</summary>
    private void Receive(WireFrame frame, Func<WireFrame, Exception?> receive)
    {
        PendingRequest? pending;
        lock (_gate)
        {
            if (!_pending.TryGetValue(frame.RequestId, out pending))
            {
                throw new WireFormatException("output of an unknown request");
            }

            _receiving = true;
        }

        var error = receive(frame);
        lock (_gate)
        {
            _receiving = false;
            _watchdog.OnProgress(_clock.Elapsed);
        }

        if (error is not null)
        {
            pending.Fail(error);
        }
    }

    /// <summary>
    /// Why the worker ended by itself: exit code and memory use. Before the greeting it never started properly. After a crash the
    /// process may still be there for a minute, waiting for the error reporting of Windows it cannot reach: it is not waited for.
    /// </summary>
    private WorkerFailure Diagnose()
    {
        var code = _process.ExitCode(TimeSpan.FromMilliseconds(500));
        if (!_ready.Task.IsCompleted)
        {
            _ready.TrySetException(new SandboxStartException(StepWorkerEnded, code ?? 0));
            return WorkerFailure.StartFailed;
        }

        // 0xE0000008: PDFium's own code for a failed allocation; 0xC0000017/0xC000012D: Windows had no memory left.
        return code is WorkerExit.OutOfMemory or unchecked((int)0xE0000008) or unchecked((int)0xC0000017) or unchecked((int)0xC000012D)
            || WorkerMemory.LooksExhausted(_process.PeakMemory, _process.MemoryLimit)
            ? WorkerFailure.OutOfMemory
            : WorkerFailure.Crashed;
    }

    private void CheckTime()
    {
        bool expired;
        lock (_gate)
        {
            if (_disposed || _failure is not null || _receiving)
            {
                return;
            }

            _watchdog.LimitOverride = TimeLimitForTests;
            expired = _watchdog.IsExpired(_clock.Elapsed);
        }

        if (expired)
        {
            Fail(WorkerFailure.TimedOut);
        }
    }

    /// <summary>Ends the worker and frees everyone who waits. Only the first failure counts.</summary>
    private void Fail(WorkerFailure failure)
    {
        lock (_gate)
        {
            if (_disposed || _failure is not null)
            {
                return;
            }

            _failure = failure;
        }

        _process.Kill();
        _timer.Dispose();
        AppLog.Warning(LogCategory.General, $"sandbox: worker lost: {failure}"); // the kind only, nothing about the document
        _ready.TrySetException(new SandboxStartException(failure == WorkerFailure.TimedOut ? "worker did not answer" : "worker sent no greeting", 0));
        Lost?.Invoke(this, failure);
        ReleaseWaiting(new WorkerLostException(failure));
    }

    private void ReleaseWaiting(Exception error)
    {
        List<PendingRequest> waiting;
        lock (_gate)
        {
            waiting = _pending.Values.ToList();
            _pending.Clear();
        }

        foreach (var pending in waiting)
        {
            pending.Fail(error);
            pending.Buffer?.Dispose(); // the worker is gone, nobody writes into it any more
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _timer.Dispose();
        _process.Kill();
        ReleaseWaiting(new ObjectDisposedException("PDF worker"));
        Buffers.Dispose();
        _process.Dispose();
    }

    /// <summary>One request on its way. Either the answer or the cancellation comes first, never both.</summary>
    private sealed class PendingRequest(BitmapBuffer? buffer)
    {
        private readonly TaskCompletionSource<WireFrame> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public BitmapBuffer? Buffer { get; } = buffer;

        public WireFrame Wait(CancellationToken cancellationToken)
        {
            try
            {
                _answer.Task.Wait(cancellationToken);
            }
            catch (OperationCanceledException) when (!_answer.TrySetCanceled(cancellationToken))
            {
                // Answered at the same moment: the answer counts, and the buffer is the caller's again.
            }
            catch (AggregateException)
            {
                // thrown below, unwrapped
            }

            return _answer.Task.GetAwaiter().GetResult();
        }

        /// <summary>False if the caller has given up.</summary>
        public bool Complete(WireFrame frame) => _answer.TrySetResult(frame);

        public void Fail(Exception error)
        {
            if (_answer.TrySetException(error))
            {
                _ = _answer.Task.Exception; // observed here: the caller may be canceled at the same moment
            }
        }
    }
}

/// <summary>A request the worker could not fulfil; it goes on working.</summary>
internal sealed class WorkerRequestException(WorkerError error) : Exception($"PDF worker: {error}")
{
    public WorkerError Error { get; } = error;
}
