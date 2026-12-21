using PdfViewer.Core.Caching;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Scheduling;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Core.Links;

/// <summary>
/// Small LRU cache of the links of source pages (one per document session), loaded lazily on one background worker
/// through a <see cref="JobScheduler{TKey, TRequest, TResult}"/> (deduplicated, cancelable; never on the calling thread).
/// Keyed like page texts by the source page (<see cref="PageRef"/> with rotation 0): links are in page coordinates, so
/// reordering, rotating or showing a page twice keeps the entry, and pages of different documents (tabs) never share one,
/// because source ids are unique in the process.
/// </summary>
public sealed class PageLinkCache : IDisposable
{
    /// <summary>Pages whose links are kept (links are small; this covers the pages around the view in every tab).</summary>
    public const int DefaultMaxPages = 64;

    private readonly IPageLinkProvider _provider;
    private readonly LruCache<PageRef, PageLinks> _cache;
    private readonly JobScheduler<PageRef, PageRef, PageLinks> _scheduler;
    private readonly object _gate = new();
    private readonly Dictionary<PageRef, List<TaskCompletionSource<PageLinks>>> _waiters = new();
    private bool _disposed;

    public PageLinkCache(IPageLinkProvider provider, int maxPages = DefaultMaxPages)
    {
        _provider = provider;
        _cache = new LruCache<PageRef, PageLinks>(maxPages);
        _scheduler = new JobScheduler<PageRef, PageRef, PageLinks>(Load, OnLoaded, 1, OnFailed);
    }

    /// <summary>Raised on a worker thread when the links of a page were loaded (handlers only post to the UI thread).</summary>
    public event Action<PageRef, PageLinks>? Loaded;

    /// <summary>Number of cached pages (diagnostics, tests).</summary>
    public int Count => _cache.Count;

    /// <summary>Number of pages loaded from the provider so far (tests: lazy loading, cache hits).</summary>
    public long LoadCount => Interlocked.Read(ref _loadCount);

    private long _loadCount;

    /// <summary>Cache key of a page: its source page; the user rotation does not change page coordinates.</summary>
    public static PageRef Key(PageRef page) => page.Rotation == 0 ? page : page with { Rotation = 0 };

    /// <summary>Synchronous, non-blocking lookup (safe on the UI thread).</summary>
    public bool TryGet(PageRef page, out PageLinks links) => _cache.TryGet(Key(page), out links);

    /// <summary>Starts loading in the background unless cached or already loading.</summary>
    public void Request(PageRef page, double priority = 0)
    {
        page = Key(page);
        if (_cache.Contains(page))
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
        }

        _scheduler.Enqueue(page, page, priority);
    }

    /// <summary>
    /// Keeps loads for <paramref name="pages"/> (the visible pages) and cancels other queued loads, except pages somebody
    /// awaits via <see cref="GetAsync"/>: fast scrolling through a long document never builds up a backlog.
    /// </summary>
    public void SetWanted(IEnumerable<(PageRef Page, double Priority)> pages)
    {
        List<(PageRef, PageRef, double)> wanted;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            wanted = pages.Select(p => (Page: Key(p.Page), p.Priority)).Where(p => !_cache.Contains(p.Page)).Select(p => (p.Page, p.Page, p.Priority)).ToList();
            foreach (var awaited in _waiters.Keys)
            {
                if (!wanted.Exists(w => w.Item1 == awaited))
                {
                    wanted.Add((awaited, awaited, -1));
                }
            }
        }

        _scheduler.SetWanted(wanted);
    }

    /// <summary>The links of the page, loaded in the background if necessary.</summary>
    public Task<PageLinks> GetAsync(PageRef page, CancellationToken cancellationToken = default)
    {
        page = Key(page);
        if (_cache.TryGet(page, out var cached))
        {
            return Task.FromResult(cached);
        }

        var tcs = new TaskCompletionSource<PageLinks>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_cache.TryPeek(page, out cached))
            {
                return Task.FromResult(cached);
            }

            if (!_waiters.TryGetValue(page, out var list))
            {
                _waiters[page] = list = new List<TaskCompletionSource<PageLinks>>();
            }

            list.Add(tcs);
        }

        _scheduler.Enqueue(page, page, -1);
        return tcs.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Cancels queued and running loads (the document's tab was left); awaited loads are canceled too.</summary>
    public void CancelLoads()
    {
        List<TaskCompletionSource<PageLinks>> pending;
        lock (_gate)
        {
            pending = _waiters.Values.SelectMany(w => w).ToList();
            _waiters.Clear();
        }

        _scheduler.CancelAll();
        foreach (var w in pending)
        {
            w.TrySetCanceled();
        }
    }

    /// <summary>Drops the links of a source document (the source was closed or replaced by the saved file).</summary>
    public int RemoveSource(int sourceId) => _cache.RemoveWhere(p => p.SourceId == sourceId);

    public void Dispose()
    {
        List<TaskCompletionSource<PageLinks>> pending;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            pending = _waiters.Values.SelectMany(w => w).ToList();
            _waiters.Clear();
        }

        _scheduler.Dispose();
        foreach (var w in pending)
        {
            w.TrySetCanceled();
        }

        _cache.Clear();
    }

    private PageLinks Load(PageRef page, CancellationToken ct)
    {
        var links = _provider.GetPageLinks(page, ct);
        Interlocked.Increment(ref _loadCount);
        return links.Count == 0 ? PageLinks.Empty : new PageLinks(links);
    }

    private void OnLoaded(PageRef page, PageLinks links)
    {
        List<TaskCompletionSource<PageLinks>>? waiters;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _cache.Add(page, links, 1);
            _waiters.Remove(page, out waiters);
        }

        if (waiters is not null)
        {
            foreach (var w in waiters)
            {
                w.TrySetResult(links);
            }
        }

        Loaded?.Invoke(page, links);
    }

    private void OnFailed(PageRef page, Exception error)
    {
        if (error is ObjectDisposedException or Sandbox.DocumentUnavailableException)
        {
            // The source was closed meanwhile or waits for "Neu laden" (decision 168): nothing to cache, waiters give up.
            List<TaskCompletionSource<PageLinks>>? waiters;
            lock (_gate)
            {
                _waiters.Remove(page, out waiters);
            }

            foreach (var w in waiters ?? new List<TaskCompletionSource<PageLinks>>())
            {
                w.TrySetCanceled();
            }

            return;
        }

        // A damaged page behaves like a page without links (no retry loop on every mouse move).
        AppLog.Warning(LogCategory.Exception, $"links of {page} could not be read: {error.Message}");
        OnLoaded(page, PageLinks.Empty);
    }
}
