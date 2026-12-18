namespace PdfViewer.Core.Scheduling;

/// <summary>
/// Where background work below the view waits for its turn (phase J3.3, decision 70): the search index builders of all
/// open documents wait here before every page. The turn comes when
/// <list type="bullet">
/// <item>no registered renderer is busy (in the app: the tile scheduler of every document has nothing queued or
/// running), and</item>
/// <item>the user has not scrolled or zoomed for <see cref="QuietPeriod"/> (<see cref="NoteInteraction"/>): tiles for a
/// moving view are requested every 30 ms, in between the scheduler may be idle for a moment.</item>
/// </list>
/// While it is not their turn, waiters check again every <see cref="PollInterval"/>. One page of the index (a few
/// milliseconds of PDFium work) can still be running when the user starts to scroll; the next one waits. Thread-safe.
/// </summary>
public sealed class RenderPriorityGate
{
    public static readonly TimeSpan DefaultQuietPeriod = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(40);

    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly List<Func<bool>> _busy = new();
    private DateTimeOffset _lastInteraction = DateTimeOffset.MinValue;

    public RenderPriorityGate(TimeProvider time, TimeSpan? quietPeriod = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        _time = time;
        QuietPeriod = quietPeriod ?? DefaultQuietPeriod;
    }

    public TimeSpan QuietPeriod { get; }

    /// <summary>The user scrolled or zoomed (any thread).</summary>
    public void NoteInteraction()
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            _lastInteraction = now;
        }
    }

    /// <summary>Adds a check "rendering is busy"; disposing the result removes it (a document is closed).</summary>
    public IDisposable Register(Func<bool> isBusy)
    {
        ArgumentNullException.ThrowIfNull(isBusy);
        lock (_gate)
        {
            _busy.Add(isBusy);
        }

        return new Registration(this, isBusy);
    }

    /// <summary>Nothing renders and the view has been still for <see cref="QuietPeriod"/>.</summary>
    public bool IsClear
    {
        get
        {
            Func<bool>[] busy;
            DateTimeOffset last;
            lock (_gate)
            {
                busy = _busy.ToArray();
                last = _lastInteraction;
            }

            if (_time.GetUtcNow() - last < QuietPeriod)
            {
                return false;
            }

            foreach (var check in busy)
            {
                if (check())
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Completes when it is the background work's turn (<see cref="IsClear"/>).</summary>
    public async Task WaitForTurnAsync(CancellationToken cancellationToken)
    {
        while (!IsClear)
        {
            await Task.Delay(PollInterval, _time, cancellationToken).ConfigureAwait(false);
        }
    }

    private void Unregister(Func<bool> isBusy)
    {
        lock (_gate)
        {
            _busy.Remove(isBusy);
        }
    }

    private sealed class Registration(RenderPriorityGate owner, Func<bool> isBusy) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Unregister(isBusy);
            }
        }
    }
}
