using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Core.Scheduling;

/// <summary>
/// Runs keyed background jobs by priority (lower value = sooner) with a concurrency limit.
/// <list type="bullet">
/// <item>Deduplication: at most one live job per key; re-enqueueing only updates the priority.</item>
/// <item>Cancellation: canceled queued jobs never run; running jobs see their token. Canceled jobs never
/// call back, so a stale result from a fast scroll cannot arrive after its request was withdrawn.</item>
/// <item>Each job calls back at most once, on a worker thread, outside any lock.</item>
/// </list>
/// </summary>
public class JobScheduler<TKey, TRequest, TResult> : IDisposable
    where TKey : notnull
{
    private readonly object _gate = new();
    private readonly Dictionary<TKey, Job> _jobs = new();
    private readonly PriorityQueue<(Job Job, long Version), (double Priority, long Sequence)> _queue = new();
    private readonly Func<TRequest, CancellationToken, TResult> _work;
    private readonly Action<TKey, TResult> _completed;
    private readonly Action<TKey, Exception>? _failed;
    private readonly List<TaskCompletionSource> _idleWaiters = new();
    private long _sequence;
    private int _running;
    private bool _disposed;
    private long _completedCount;
    private long _canceledCount;
    private long _failedCount;

    public JobScheduler(
        Func<TRequest, CancellationToken, TResult> work,
        Action<TKey, TResult> completed,
        int maxConcurrency,
        Action<TKey, Exception>? failed = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency);
        _work = work;
        _completed = completed;
        _failed = failed;
        MaxConcurrency = maxConcurrency;
    }

    public int MaxConcurrency { get; }

    public long CompletedCount => Interlocked.Read(ref _completedCount);
    public long CanceledCount => Interlocked.Read(ref _canceledCount);
    public long FailedCount => Interlocked.Read(ref _failedCount);

    public int RunningCount
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    /// <summary>Number of live (queued or running, not canceled) jobs.</summary>
    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                return _jobs.Count;
            }
        }
    }

    public bool IsPending(TKey key)
    {
        lock (_gate)
        {
            return _jobs.ContainsKey(key);
        }
    }

    /// <summary>Adds a job, or updates the priority of an existing queued job with the same key.</summary>
    public void Enqueue(TKey key, TRequest request, double priority)
    {
        lock (_gate)
        {
            EnqueueLocked(key, request, priority);
        }

        Pump();
    }

    /// <summary>
    /// Replaces the wanted set: jobs for keys not in <paramref name="wanted"/> are canceled (queued and
    /// running), new keys are enqueued and existing ones get the new priority.
    /// </summary>
    public void SetWanted(IEnumerable<(TKey Key, TRequest Request, double Priority)> wanted)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            var keys = new HashSet<TKey>();
            foreach (var (key, request, priority) in wanted)
            {
                keys.Add(key);
                EnqueueLocked(key, request, priority);
            }

            List<Job>? obsolete = null;
            foreach (var job in _jobs.Values)
            {
                if (!keys.Contains(job.Key))
                {
                    (obsolete ??= new List<Job>()).Add(job);
                }
            }

            if (obsolete is not null)
            {
                foreach (var job in obsolete)
                {
                    CancelLocked(job);
                }
            }
        }

        Pump();
    }

    public bool Cancel(TKey key)
    {
        lock (_gate)
        {
            if (_jobs.TryGetValue(key, out var job))
            {
                CancelLocked(job);
                return true;
            }
        }

        return false;
    }

    public void CancelAll()
    {
        lock (_gate)
        {
            foreach (var job in _jobs.Values.ToList())
            {
                CancelLocked(job);
            }
        }
    }

    /// <summary>Completes when no job is queued or running.</summary>
    public Task WhenIdleAsync()
    {
        lock (_gate)
        {
            if (IsIdleLocked())
            {
                return Task.CompletedTask;
            }

            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _idleWaiters.Add(tcs);
            return tcs.Task;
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

        CancelAll();
        GC.SuppressFinalize(this);
    }

    private void EnqueueLocked(TKey key, TRequest request, double priority)
    {
        ThrowIfDisposed();
        if (_jobs.TryGetValue(key, out var existing))
        {
            if (existing.State == JobState.Queued && existing.Priority != priority)
            {
                existing.Priority = priority;
                existing.Version++;
                _queue.Enqueue((existing, existing.Version), (priority, _sequence++));
            }

            return; // deduplicated: queued or already running
        }

        var job = new Job(key, request, priority);
        _jobs.Add(key, job);
        _queue.Enqueue((job, job.Version), (priority, _sequence++));
    }

    private void CancelLocked(Job job)
    {
        _jobs.Remove(job.Key);
        job.Cts.Cancel();
        if (job.State == JobState.Queued)
        {
            // Never started: finish it here. Its stale queue entries are skipped on dequeue.
            job.State = JobState.Done;
            job.Cts.Dispose();
            _canceledCount++;
            SignalIdleIfNeededLocked();
        }

        // Running jobs finish in Execute, which sees the canceled token and suppresses the callback.
    }

    private void Pump()
    {
        List<Job>? toStart = null;
        lock (_gate)
        {
            while (!_disposed && _running < MaxConcurrency && _queue.TryDequeue(out var entry, out _))
            {
                var job = entry.Job;
                if (job.State != JobState.Queued || job.Version != entry.Version)
                {
                    continue; // canceled or re-prioritized
                }

                job.State = JobState.Running;
                _running++;
                (toStart ??= new List<Job>()).Add(job);
            }

            if (_disposed)
            {
                _queue.Clear();
            }
        }

        if (toStart is null)
        {
            return;
        }

        foreach (var job in toStart)
        {
            BackgroundTasks.Run(() => Execute(job), "scheduler job");
        }
    }

    private void Execute(Job job)
    {
        var result = default(TResult);
        Exception? error = null;
        var canceled = false;
        var token = job.Cts.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            result = _work(job.Request, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            canceled = true;
        }
#pragma warning disable CA1031 // Any failure of a job is reported via the failure callback.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            error = ex;
        }

        bool deliver;
        lock (_gate)
        {
            _running--;
            job.State = JobState.Done;
            if (_jobs.TryGetValue(job.Key, out var current) && ReferenceEquals(current, job))
            {
                _jobs.Remove(job.Key);
            }

            canceled |= token.IsCancellationRequested;
            deliver = !canceled && !_disposed;
            if (canceled)
            {
                _canceledCount++;
            }
            else if (error is null)
            {
                _completedCount++;
            }
            else
            {
                _failedCount++;
            }

            job.Cts.Dispose();
        }

        try
        {
            if (deliver)
            {
                if (error is null)
                {
                    _completed(job.Key, result!);
                }
                else
                {
                    _failed?.Invoke(job.Key, error);
                }
            }
        }
        finally
        {
            Pump();
            lock (_gate)
            {
                SignalIdleIfNeededLocked();
            }
        }
    }

    private bool IsIdleLocked() => _running == 0 && _jobs.Count == 0;

    private void SignalIdleIfNeededLocked()
    {
        if (_idleWaiters.Count == 0 || !IsIdleLocked())
        {
            return;
        }

        foreach (var w in _idleWaiters)
        {
            w.TrySetResult();
        }

        _idleWaiters.Clear();
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private enum JobState
    {
        Queued,
        Running,
        Done,
    }

    private sealed class Job(TKey key, TRequest request, double priority)
    {
        public TKey Key { get; } = key;
        public TRequest Request { get; } = request;
        public double Priority { get; set; } = priority;
        public long Version { get; set; }
        public JobState State { get; set; } = JobState.Queued;
        public CancellationTokenSource Cts { get; } = new();
    }
}
