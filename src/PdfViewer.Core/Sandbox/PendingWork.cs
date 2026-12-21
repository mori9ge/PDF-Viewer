namespace PdfViewer.Core.Sandbox;

/// <summary>
/// The worker's requests (decision 165): the lowest <see cref="WorkPriority"/> first, within one priority in the order they came.
/// One thread adds (the pipe reader), one takes (PDFium runs on a single thread). A canceled request that has not started is
/// handed out right away with <see cref="WorkItem.IsCanceled"/>, so the app gets its answer (and its buffer back) at once.
/// </summary>
public sealed class PendingWork
{
    private readonly object _gate = new();
    private readonly PriorityQueue<WorkItem, (int Priority, long Order)> _queue = new();
    private readonly Dictionary<int, WorkItem> _open = new();
    private long _order;
    private bool _completed;

    /// <summary>Requests waiting or running.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _open.Count;
            }
        }
    }

    public void Add(int requestId, WorkerRequest request, object? state = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_gate)
        {
            var item = new WorkItem(requestId, request, state);
            if (requestId != 0 && !_open.TryAdd(requestId, item))
            {
                throw new WireFormatException("request id used twice");
            }

            _queue.Enqueue(item, ((int)request.Priority, _order++));
            Monitor.Pulse(_gate);
        }
    }

    /// <summary>Cancels a request that waits or runs; unknown ids (already answered) are ignored.</summary>
    public void Cancel(int requestId)
    {
        lock (_gate)
        {
            if (_open.TryGetValue(requestId, out var item) && !item.IsCanceled)
            {
                item.Cancel();
                if (!item.IsTaken)
                {
                    _queue.Enqueue(item, (-1, _order++)); // answered next; its old entry is skipped
                    Monitor.Pulse(_gate);
                }
            }
        }
    }

    /// <summary>The next request; waits for one. Null after <see cref="Complete"/>.</summary>
    public WorkItem? Take()
    {
        lock (_gate)
        {
            while (true)
            {
                while (!_completed && _queue.TryDequeue(out var item, out _))
                {
                    if (!item.IsTaken)
                    {
                        item.IsTaken = true;
                        return item;
                    }
                }

                if (_completed)
                {
                    return null;
                }

                Monitor.Wait(_gate);
            }
        }
    }

    /// <summary>The request was answered.</summary>
    public void Finish(WorkItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            _open.Remove(item.RequestId);
            item.Dispose();
        }
    }

    /// <summary>The app is gone: whoever waits gets null, waiting requests are dropped.</summary>
    public void Complete()
    {
        lock (_gate)
        {
            _completed = true;
            foreach (var item in _open.Values)
            {
                item.Cancel();
            }

            Monitor.PulseAll(_gate);
        }
    }
}

/// <summary>One request in the <see cref="PendingWork"/>, with the state that applied when it arrived (form values).</summary>
public sealed class WorkItem(int requestId, WorkerRequest request, object? state) : IDisposable
{
    private readonly CancellationTokenSource _cancel = new();

    public int RequestId { get; } = requestId;

    public WorkerRequest Request { get; } = request;

    public object? State { get; } = state;

    public CancellationToken Token => _cancel.Token;

    public bool IsCanceled => _cancel.IsCancellationRequested;

    internal bool IsTaken { get; set; }

    internal void Cancel() => _cancel.Cancel();

    public void Dispose() => _cancel.Dispose();
}
