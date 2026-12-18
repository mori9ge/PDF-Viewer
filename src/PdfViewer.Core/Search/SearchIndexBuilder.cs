using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Search;

/// <summary>
/// Fills a <see cref="SearchIndex"/> in the background (phase J3.3, decision 70), so the first search usually finds the
/// document indexed already.
/// <list type="bullet">
/// <item><b>Order:</b> from the focus page (the page in view) outward in both directions: f, f+1, f−1, f+2, f−2, …
/// (<see cref="Order"/>). <see cref="Focus"/> moves the center (the user jumped far, a search waits for a page) and the
/// remaining pages are taken in the new order.</item>
/// <item><b>Pages:</b> the displayed page list (<see cref="SetPages"/>), deduplicated by source page; pages already in the
/// index (e.g. from the page text cache) are skipped. A changed page list only adds what is missing.</item>
/// <item><b>Priority:</b> the workers are background threads below normal priority; before every page they wait for
/// <c>waitForTurn</c> (in the app: no tile rendering pending and no scrolling or zooming for a moment), so rendering
/// always goes first. <see cref="Pause"/>/<see cref="Resume"/> stop and continue between pages (an inactive tab).</item>
/// <item><b>Parallelism:</b> up to <c>workers</c> pages at once (decision 71: the PDFium part stays serialized by the
/// provider; the layout of several pages runs in parallel).</item>
/// <item><b>Two passes</b> (decision 75): first every page with <c>extract</c>, which is fast; for a scanned page it may
/// return a provisional text (the PDF's own text layer). Only when no page lacks an entry, the second pass replaces the
/// provisional entries with <c>finish</c> (the app's OCR, about a second per page), again from the focus page outward.
/// So text pages are all searchable within seconds, even when scans lie in between.</item>
/// <item><b>Failures:</b> a page that cannot be read is indexed as empty (like the page text cache) and reported; if the
/// second pass fails, the provisional text becomes final.</item>
/// <item><b>End:</b> <see cref="Dispose"/> cancels the running extractions and lets the threads end; nothing is added
/// afterwards.</item>
/// </list>
/// </summary>
public sealed class SearchIndexBuilder : IDisposable
{
    private readonly SearchIndex _index;
    private readonly Func<PageRef, CancellationToken, IndexEntry> _extract;
    private readonly Func<PageRef, CancellationToken, SearchablePageText>? _finish;
    private readonly Func<CancellationToken, Task>? _waitForTurn;
    private readonly int _workers;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly ManualResetEventSlim _running = new(true);
    private readonly SemaphoreSlim _work = new(0);
    private readonly HashSet<PageRef> _inFlight = new();
    private TaskCompletionSource _complete = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private PageRef[] _pages = Array.Empty<PageRef>();
    private int[] _order = Array.Empty<int>();
    private int _cursor;
    private int _focus;
    private bool _started;
    private bool _disposed;
    private int _idleWorkers;
    private int _liveWorkers;

    /// <param name="index">The index to fill.</param>
    /// <param name="extract">Search text of a source page (called on a worker thread, rotation 0); always final.</param>
    /// <param name="workers">Pages indexed at the same time (at least 1).</param>
    /// <param name="waitForTurn">Waited for before every page (rendering first); null: no waiting.</param>
    public SearchIndexBuilder(SearchIndex index, Func<PageRef, CancellationToken, SearchablePageText> extract, int workers = 1, Func<CancellationToken, Task>? waitForTurn = null)
        : this(index, AlwaysFinal(extract), null, workers, waitForTurn)
    {
    }

    /// <param name="index">The index to fill.</param>
    /// <param name="extract">First pass: the search text of a source page, possibly provisional (worker thread, rotation 0).</param>
    /// <param name="finish">Second pass: the final text of a page that got a provisional one; null: provisional counts as final.</param>
    /// <param name="workers">Pages indexed at the same time (at least 1).</param>
    /// <param name="waitForTurn">Waited for before every page (rendering first); null: no waiting.</param>
    public SearchIndexBuilder(
        SearchIndex index,
        Func<PageRef, CancellationToken, IndexEntry> extract,
        Func<PageRef, CancellationToken, SearchablePageText>? finish,
        int workers = 1,
        Func<CancellationToken, Task>? waitForTurn = null)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(extract);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        _index = index;
        _extract = extract;
        _finish = finish;
        _workers = workers;
        _waitForTurn = waitForTurn;
        _index.PageAdded += OnPageAdded;
    }

    private static Func<PageRef, CancellationToken, IndexEntry> AlwaysFinal(Func<PageRef, CancellationToken, SearchablePageText> extract)
    {
        ArgumentNullException.ThrowIfNull(extract);
        return (page, ct) => new IndexEntry(extract(page, ct), Provisional: false);
    }

    /// <summary>Raised (on a worker thread, or the thread that changed the pages) when <see cref="Indexed"/> or <see cref="Total"/> changed.</summary>
    public event EventHandler? ProgressChanged;

    /// <summary>Raised on a worker thread when a page could not be read (it is indexed as empty).</summary>
    public event Action<PageRef, Exception>? PageFailed;

    public int Workers => _workers;

    public bool IsStarted
    {
        get
        {
            lock (_gate)
            {
                return _started;
            }
        }
    }

    public bool IsPaused => !_running.IsSet;

    /// <summary>Distinct source pages of the page list.</summary>
    public int Total
    {
        get
        {
            lock (_gate)
            {
                return _pages.Length;
            }
        }
    }

    /// <summary>Source pages of the page list that are in the index (provisional or final): searchable.</summary>
    public int Indexed => Count(_index.Contains);

    /// <summary>Source pages of the page list whose index entry is final.</summary>
    public int Final => Count(_index.IsFinal);

    /// <summary>Every page of the page list has its final text.</summary>
    public bool IsComplete => Final == Total;

    /// <summary>Share of the pages with their final text, 0..100 (the status bar, decision 75).</summary>
    public int Percent
    {
        get
        {
            var total = Total;
            return total == 0 ? 100 : (int)Math.Floor(100.0 * Final / total);
        }
    }

    private int Count(Func<PageRef, bool> predicate)
    {
        PageRef[] pages;
        lock (_gate)
        {
            pages = _pages;
        }

        var count = 0;
        foreach (var page in pages)
        {
            if (predicate(page))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Pages in indexing order around <paramref name="focus"/>: f, f+1, f−1, f+2, f−2, … (only valid indices).</summary>
    public static IEnumerable<int> Order(int count, int focus)
    {
        if (count <= 0)
        {
            yield break;
        }

        focus = Math.Clamp(focus, 0, count - 1);
        yield return focus;
        for (var d = 1; d < count; d++)
        {
            if (focus + d < count)
            {
                yield return focus + d;
            }

            if (focus - d >= 0)
            {
                yield return focus - d;
            }

            if (focus + d >= count && focus - d < 0)
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// The displayed pages (in display order). Source pages are deduplicated; the focus keeps its displayed index (clamped).
    /// </summary>
    public void SetPages(IReadOnlyList<PageRef> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var seen = new HashSet<PageRef>();
            var list = new List<PageRef>(pages.Count);
            foreach (var page in pages)
            {
                var key = SearchIndex.Key(page);
                if (seen.Add(key))
                {
                    list.Add(key);
                }
            }

            _pages = list.ToArray();
            ResetOrderLocked();
        }

        Signal();
        RaiseProgress();
    }

    /// <summary>Indexes from this page (an index into the page list given to <see cref="SetPages"/>) outward from now on.</summary>
    public void Focus(int page)
    {
        lock (_gate)
        {
            if (_disposed || page == _focus)
            {
                return;
            }

            _focus = page;
            ResetOrderLocked();
        }

        Signal();
    }

    /// <summary>Starts the workers (once); <paramref name="focus"/> is the page in view.</summary>
    public void Start(int focus = 0)
    {
        lock (_gate)
        {
            if (_disposed || _started)
            {
                return;
            }

            _started = true;
            _focus = focus;
            ResetOrderLocked();
            _liveWorkers = _workers;
            for (var i = 0; i < _workers; i++)
            {
                var thread = new Thread(WorkerLoop)
                {
                    IsBackground = true,
                    Priority = ThreadPriority.BelowNormal,
                    Name = $"Search index {i + 1}",
                };
                thread.Start();
            }
        }
    }

    /// <summary>Stops taking new pages (a page being indexed completes).</summary>
    public void Pause()
    {
        if (!_cts.IsCancellationRequested)
        {
            _running.Reset();
        }
    }

    public void Resume()
    {
        if (!_cts.IsCancellationRequested)
        {
            _running.Set();
        }
    }

    /// <summary>Completes when every page of the page list has its final text in the index.</summary>
    public Task WhenCompleteAsync()
    {
        lock (_gate)
        {
            if (IsCompleteLocked())
            {
                _complete.TrySetResult();
            }

            return _complete.Task;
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

        _index.PageAdded -= OnPageAdded;
        _cts.Cancel(); // every wait of the workers (pause, turn, no work) takes the token: they wake up and end
        if (!IsStarted)
        {
            DisposeWaitHandles();
        }
    }

    /// <summary>The last worker (or Dispose, if none ran) releases the wait handles.</summary>
    private void DisposeWaitHandles()
    {
        _cts.Dispose();
        _running.Dispose();
        _work.Dispose();
    }

    private void WorkerLoop()
    {
        var ct = _cts.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                _running.Wait(ct);
                if (_waitForTurn is not null)
                {
                    _waitForTurn(ct).Wait(ct);
                }

                bool took;
                bool finishing;
                PageRef page;
                lock (_gate)
                {
                    took = TryTakeLocked(out page, out finishing);
                    if (took)
                    {
                        _inFlight.Add(page);
                    }
                    else
                    {
                        _idleWorkers++;
                        if (IsCompleteLocked())
                        {
                            _complete.TrySetResult();
                        }
                    }
                }

                if (!took)
                {
                    try
                    {
                        _work.Wait(ct); // nothing to do until the pages or the focus change
                    }
                    finally
                    {
                        lock (_gate)
                        {
                            _idleWorkers--;
                        }
                    }

                    continue;
                }

                IndexPage(page, finishing, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // disposed
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            // disposed while waiting for the turn
        }
        catch (ObjectDisposedException)
        {
            // disposed
        }
        finally
        {
            if (Interlocked.Decrement(ref _liveWorkers) == 0 && _cts.IsCancellationRequested)
            {
                DisposeWaitHandles();
            }
        }
    }

    private void IndexPage(PageRef page, bool finishing, CancellationToken ct)
    {
        try
        {
            if (finishing ? !_index.IsFinal(page) : !_index.Contains(page))
            {
                IndexEntry entry;
                try
                {
                    entry = finishing ? new IndexEntry(_finish!(page, ct), Provisional: false) : _extract(page, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception) when (ct.IsCancellationRequested)
                {
                    throw new OperationCanceledException(ct); // the document is closing: whatever failed, nothing is reported
                }
#pragma warning disable CA1031 // A broken page must not stop the index: it is indexed as empty, like the page text cache does.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    PageFailed?.Invoke(page, ex);
                    if (finishing)
                    {
                        _index.MakeFinal(page); // keep the provisional text instead of trying again and again
                        return;
                    }

                    entry = new IndexEntry(SearchablePageText.Empty(page.SourcePageIndex), Provisional: false);
                }

                ct.ThrowIfCancellationRequested();
                if (entry.Provisional && _finish is not null)
                {
                    _index.AddProvisional(page, entry.Text); // raises PageAdded -> progress
                }
                else
                {
                    _index.Add(page, entry.Text);
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _inFlight.Remove(page);
                if (IsCompleteLocked())
                {
                    _complete.TrySetResult();
                }
            }

            Signal(); // a provisional page may now be waiting for the second pass
        }
    }

    /// <summary>
    /// The next page to work on. Caller holds the gate. First pass: the next page in order without any entry (cursor);
    /// only when there is none, the second pass: the first page in order with a provisional entry.
    /// </summary>
    private bool TryTakeLocked(out PageRef page, out bool finishing)
    {
        finishing = false;
        while (_cursor < _order.Length)
        {
            var candidate = _pages[_order[_cursor]];
            _cursor++;
            if (!_index.Contains(candidate) && !_inFlight.Contains(candidate))
            {
                page = candidate;
                return true;
            }
        }

        if (_finish is not null)
        {
            foreach (var k in _order)
            {
                var candidate = _pages[k];
                if (!_inFlight.Contains(candidate) && _index.TryGet(candidate, out _, out var provisional) && provisional)
                {
                    page = candidate;
                    finishing = true;
                    return true;
                }
            }
        }

        page = default;
        return false;
    }

    private void ResetOrderLocked()
    {
        _order = Order(_pages.Length, _focus).ToArray();
        _cursor = 0;
        if (IsCompleteLocked())
        {
            _complete.TrySetResult();
        }
        else if (_complete.Task.IsCompleted)
        {
            _complete = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private bool IsCompleteLocked()
    {
        if (_inFlight.Count > 0)
        {
            return false;
        }

        foreach (var page in _pages)
        {
            if (!_index.IsFinal(page))
            {
                return false;
            }
        }

        return true;
    }

    private void Signal()
    {
        int idle;
        lock (_gate)
        {
            idle = _idleWorkers;
        }

        if (idle > 0)
        {
            try
            {
                _work.Release(idle);
            }
            catch (ObjectDisposedException)
            {
                // disposed meanwhile
            }
        }
    }

    private void OnPageAdded(PageRef page) => RaiseProgress();

    private void RaiseProgress() => ProgressChanged?.Invoke(this, EventArgs.Empty);
}
