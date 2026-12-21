using System.Diagnostics;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Scheduling;

namespace PdfViewer.Core.Text;

/// <summary>
/// LRU cache of <see cref="PageText"/>, limited by page count and keyed by the source page of a <see cref="PageRef"/>
/// (without its rotation), so reordering or rotating the displayed pages keeps every cached text: <see cref="PageText"/> is
/// in page coordinates (the user rotation not applied), and only <see cref="Layout.PageTransform"/> knows the rotation.
/// The provider is always asked for rotation 0. Text is loaded lazily on background workers
/// (never on the calling thread) through a <see cref="JobScheduler{TKey, TRequest, TResult}"/>, so loads are
/// deduplicated, prioritized and cancelable.
/// </summary>
public sealed class PageTextCache : IDisposable
{
    public const int DefaultMaxPages = 500;

    private readonly IPageTextProvider _provider;
    private readonly LruCache<PageRef, PageText> _cache;
    private readonly bool _ownsStore;
    private readonly JobScheduler<PageRef, PageRef, PageText> _scheduler;
    private readonly object _gate = new();
    private readonly Dictionary<PageRef, List<TaskCompletionSource<PageText>>> _waiters = new();
    private long _loadCount;
    private long _loadTicks;
    private bool _disposed;

    public PageTextCache(IPageTextProvider provider, int maxPages = DefaultMaxPages, int maxConcurrency = 1)
        : this(provider, CreateStore(maxPages), maxConcurrency, ownsStore: true)
    {
    }

    /// <summary>
    /// A cache whose texts live in a store shared by several documents (one page limit across all tabs, decision 59).
    /// Keys carry the globally unique source id, so documents never see each other's texts; disposing this cache only
    /// drops its loads and waiters, the owner removes its sources from the store (<see cref="RemoveSource"/>).
    /// </summary>
    public PageTextCache(IPageTextProvider provider, LruCache<PageRef, PageText> sharedStore, int maxConcurrency = 1)
        : this(provider, sharedStore, maxConcurrency, ownsStore: false)
    {
    }

    private PageTextCache(IPageTextProvider provider, LruCache<PageRef, PageText> store, int maxConcurrency, bool ownsStore)
    {
        _provider = provider;
        _cache = store;
        _ownsStore = ownsStore;
        _scheduler = new JobScheduler<PageRef, PageRef, PageText>(Load, OnLoaded, maxConcurrency, OnFailed);
    }

    /// <summary>A text store holding up to <paramref name="maxPages"/> page texts (each text counts 1).</summary>
    public static LruCache<PageRef, PageText> CreateStore(int maxPages = DefaultMaxPages) => new(maxPages);

    /// <summary>Cancels all queued and running loads (the document's tab was deactivated); awaited loads are canceled too.</summary>
    public void CancelLoads()
    {
        List<TaskCompletionSource<PageText>> pending;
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

    /// <summary>Raised on a worker thread when a page's text was loaded.</summary>
    public event Action<PageRef, PageText>? Loaded;

    /// <summary>Raised on a worker thread when loading failed (the page is treated as text-less).</summary>
    public event Action<PageRef, Exception>? LoadFailed;

    public long LoadCount => Interlocked.Read(ref _loadCount);

    public double AverageLoadMilliseconds
    {
        get
        {
            var count = LoadCount;
            return count == 0 ? 0 : TimeSpan.FromTicks(Interlocked.Read(ref _loadTicks) / count).TotalMilliseconds;
        }
    }

    public double HitRate => _cache.HitRate;

    public int Count => _cache.Count;

    /// <summary>Synchronous, non-blocking lookup (safe on the UI thread).</summary>
    public bool TryGet(PageRef page, out PageText text) => _cache.TryGet(Key(page), out text);

    /// <summary>Cache key of a page: its source page; the user rotation does not change the text (page coordinates).</summary>
    public static PageRef Key(PageRef page) => page.Rotation == 0 ? page : page with { Rotation = 0 };

    /// <summary>Starts loading in the background if not cached or already loading.</summary>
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
    /// Keeps loads for <paramref name="pages"/> (e.g. visible pages) and cancels other queued loads,
    /// except pages somebody awaits via <see cref="GetAsync"/>.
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

    /// <summary>Returns the page text, loading it in the background if necessary.</summary>
    public Task<PageText> GetAsync(PageRef page, CancellationToken cancellationToken = default)
    {
        page = Key(page);
        if (_cache.TryGet(page, out var cached))
        {
            return Task.FromResult(cached);
        }

        var tcs = new TaskCompletionSource<PageText>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            // Re-check under the lock: a load may have completed in between.
            if (_cache.TryPeek(page, out cached))
            {
                return Task.FromResult(cached);
            }

            if (!_waiters.TryGetValue(page, out var list))
            {
                _waiters[page] = list = new List<TaskCompletionSource<PageText>>();
            }

            list.Add(tcs);
        }

        _scheduler.Enqueue(page, page, -1); // awaited loads go first
        return tcs.Task.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Makes a cached text also available under <paramref name="alias"/> (after saving, a page of the saved file shows
    /// exactly what its former <see cref="PageRef"/> showed). Returns false if <paramref name="existing"/> is not cached.
    /// Only valid if both have the same page coordinates: a page saved with an additional rotation has a new /Rotate,
    /// so its text in page coordinates differs and must be loaded again.
    /// </summary>
    public bool Alias(PageRef existing, PageRef alias) =>
        _cache.TryPeek(Key(existing), out var text) && _cache.Add(Key(alias), text, 1);

    /// <summary>
    /// Takes a text that was computed elsewhere (the search index ran OCR on a scanned page, decision 69), so showing the
    /// page does not compute it again. Ignored if the page is cached already; waiters get it at once.
    /// </summary>
    public void Offer(PageRef page, PageText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        page = Key(page);
        if (!_cache.Contains(page))
        {
            OnLoaded(page, text);
        }
    }

    /// <summary>Drops all texts of a source document (when that source is closed).</summary>
    public int RemoveSource(int sourceId) => _cache.RemoveWhere(p => p.SourceId == sourceId);

    public void Dispose()
    {
        List<TaskCompletionSource<PageText>> pending;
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

        if (_ownsStore)
        {
            _cache.Clear();
        }
    }

    private PageText Load(PageRef page, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var text = _provider.GetPageText(page, ct);
        Interlocked.Increment(ref _loadCount);
        Interlocked.Add(ref _loadTicks, sw.Elapsed.Ticks);
        return text;
    }

    private void OnLoaded(PageRef page, PageText text)
    {
        List<TaskCompletionSource<PageText>>? waiters;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _cache.Add(page, text, 1);
            _waiters.Remove(page, out waiters);
        }

        if (waiters is not null)
        {
            foreach (var w in waiters)
            {
                w.TrySetResult(text);
            }
        }

        Loaded?.Invoke(page, text);
    }

    private void OnFailed(PageRef page, Exception error)
    {
        if (error is Sandbox.DocumentUnavailableException)
        {
            // The document is waiting for "Neu laden" (decision 168): nothing is known about the page, whoever waits gives up.
            List<TaskCompletionSource<PageText>>? waiters;
            lock (_gate)
            {
                _waiters.Remove(page, out waiters);
            }

            foreach (var w in waiters ?? new List<TaskCompletionSource<PageText>>())
            {
                w.TrySetCanceled();
            }

            return;
        }

        // A broken page behaves like a page without text, so selection simply is not offered.
        OnLoaded(page, PageText.Empty(page.SourcePageIndex));
        LoadFailed?.Invoke(page, error);
    }
}
