using System.Diagnostics;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Core.Search;

/// <summary>The document a search runs on (the main view bound to the active tab).</summary>
public interface ISearchTarget
{
    /// <summary>The text of the document, or null without a document.</summary>
    ISearchTextSource? CreateSearchSource();

    /// <summary>The reading position the search starts from.</summary>
    SearchOrigin GetSearchOrigin();

    /// <summary>Shows these hits (null: none). Called again with the same results whenever they changed.</summary>
    void ShowSearchResults(SearchResults? results);

    /// <summary>Scrolls so that the (current) hit is visible.</summary>
    void RevealSearchHit(SearchHit hit);
}

/// <summary>
/// The search popup of a window (phase J2), without UI: one per window, the target is the active tab's view.
/// <list type="bullet">
/// <item>Search while typing: <see cref="SetQuery"/> cancels a running search at once (CancellationToken) and starts the
/// new one after <see cref="DebounceMilliseconds"/> without further input; from <see cref="MinQueryLength"/>
/// characters on, at most <see cref="MaxHits"/> hits.</item>
/// <item>Enter/F3 (<see cref="Next"/>) and Shift+Enter/Shift+F3 (<see cref="Previous"/>) move cyclically; pressed
/// while the debounce waits, they start the search at once.</item>
/// <item>Closing hides the hits and remembers the query (<see cref="LastQuery"/>, per window); opening puts it back and
/// searches again at once.</item>
/// <item>The hits belong to the active document: <see cref="Detach"/> returns them for the tab being left,
/// <see cref="Attach"/> shows a kept complete search for the same query and case option at once and otherwise searches
/// the new document.</item>
/// </list>
/// Every member is called on the UI thread; the search runs in the background and its results come back through the
/// <c>postToUi</c> callback (in the app: the dispatcher at background priority, below input and rendering).
/// </summary>
public sealed class SearchController : IDisposable
{
    /// <summary>Pause after the last keystroke before the search starts (150–250 ms).</summary>
    public const int DebounceMilliseconds = 200;

    /// <summary>Shorter queries are not searched (one character would flood the document with hits).</summary>
    public const int MinQueryLength = 2;

    public static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(DebounceMilliseconds);

    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly Func<ISearchTextSource, SearchRequest, Action<SearchPageResult>, CancellationToken, Task<int>> _run;
    private readonly ITimer _timer;
    private ISearchTarget? _target;
    private CancellationTokenSource? _cts;
    private DateTimeOffset _dueAt;
    private TaskCompletionSource? _idle;
    private readonly System.Collections.Concurrent.ConcurrentQueue<(SearchResults Results, CancellationTokenSource Cts, SearchPageResult Page)> _pages = new();
    private int _drainQueued;
    private long _searchStarted;
    private TimeSpan? _firstHitAfter;
    private bool _disposed;

    /// <param name="time">Clock and timer of the debounce (tests inject a manual clock).</param>
    /// <param name="postToUi">Runs an action on the UI thread later (results, debounce).</param>
    /// <param name="run">Runs a search; default: <see cref="SearchService.RunAsync"/> on the thread pool.</param>
    public SearchController(TimeProvider time, Action<Action> postToUi, Func<ISearchTextSource, SearchRequest, Action<SearchPageResult>, CancellationToken, Task<int>>? run = null)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(postToUi);
        _time = time;
        _post = postToUi;
        _run = run ?? ((source, request, onPage, ct) => Task.Run(() => SearchService.RunAsync(source, request, onPage, ct), ct));
        _timer = time.CreateTimer(_ => _post(OnDebounceElapsed), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Raised on the UI thread when the query, the results, the counter or the open state changed.</summary>
    public event EventHandler? Changed;

    public bool IsOpen { get; private set; }

    /// <summary>Text in the search field.</summary>
    public string Query { get; private set; } = string.Empty;

    public bool MatchCase { get; private set; }

    /// <summary>The query put back into the field when the popup opens again (per window).</summary>
    public string LastQuery { get; private set; } = string.Empty;

    /// <summary>Hits of the active document for <see cref="Query"/> (null: none shown).</summary>
    public SearchResults? Results { get; private set; }

    /// <summary>The debounce waits for the end of typing.</summary>
    public bool IsPending { get; private set; }

    /// <summary>A search runs in the background.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Hit limit of a search.</summary>
    public int MaxHits { get; init; } = SearchService.DefaultMaxHits;

    /// <summary>The query in the field is long enough to be searched.</summary>
    public bool HasSearchableQuery => SearchNormalizer.NormalizeQuery(Query, matchCase: true).Length >= MinQueryLength;

    /// <summary>Counter text: "3 / 27", "10.000+", "Keine Treffer".</summary>
    public string StatusText => SearchStatus.Format(Query, Results, IsRunning);

    /// <summary>The field is shown red: nothing found.</summary>
    public bool IsNoMatch => SearchStatus.IsNoMatch(Query, Results);

    /// <summary>Completes when no search runs and none waits for the debounce.</summary>
    public Task WhenIdleAsync()
    {
        if (!IsRunning && !IsPending)
        {
            return Task.CompletedTask;
        }

        _idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _idle.Task;
    }

    /// <summary>
    /// Opens the popup: the last query is back in the field and searched at once. Returns false if it was open already
    /// (the caller only focuses the field and selects its text).
    /// </summary>
    public bool Open()
    {
        if (IsOpen)
        {
            return false;
        }

        IsOpen = true;
        Query = LastQuery;
        StartSearch();
        return true;
    }

    /// <summary>Closes the popup: the search stops, the hits disappear, the query is remembered.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        if (HasSearchableQuery)
        {
            LastQuery = Query;
        }

        StopDebounce();
        CancelRun();
        SetResults(null);
        RaiseChanged();
    }

    /// <summary>The text in the field changed: cancel the running search, search again after the debounce.</summary>
    public void SetQuery(string? text)
    {
        text ??= string.Empty;
        if (string.Equals(text, Query, StringComparison.Ordinal))
        {
            return;
        }

        Query = text;
        CancelRun();
        if (!IsOpen)
        {
            RaiseChanged();
            return;
        }

        if (!HasSearchableQuery)
        {
            StopDebounce();
            SetResults(null);
            RaiseChanged();
            return;
        }

        _dueAt = _time.GetUtcNow() + DebounceDelay;
        IsPending = true;
        _timer.Change(DebounceDelay, Timeout.InfiniteTimeSpan);
        RaiseChanged();
    }

    /// <summary>"Groß-/Kleinschreibung beachten" changed: search again at once.</summary>
    public void SetMatchCase(bool matchCase)
    {
        if (matchCase == MatchCase)
        {
            return;
        }

        MatchCase = matchCase;
        if (IsOpen)
        {
            StartSearch();
        }
        else
        {
            RaiseChanged();
        }
    }

    /// <summary>
    /// A new window takes over the popup of the window a tab was torn off from (decision 85): open or closed, query, case
    /// option and the remembered query; nothing is searched yet. Call before <see cref="Attach"/>, which then shows the
    /// tab's kept hits at once (same query and case option) or searches its document.
    /// </summary>
    public void CopyQueryFrom(SearchController other)
    {
        ArgumentNullException.ThrowIfNull(other);
        StopDebounce();
        CancelRun();
        SetResults(null);
        IsOpen = other.IsOpen;
        Query = other.Query;
        MatchCase = other.MatchCase;
        LastQuery = other.LastQuery;
        RaiseChanged();
    }

    /// <summary>Enter / F3: the next hit (cyclic); while the debounce waits, the search starts at once instead.</summary>
    public void Next() => Move(+1);

    /// <summary>Shift+Enter / Shift+F3: the previous hit (cyclic).</summary>
    public void Previous() => Move(-1);

    /// <summary>Searches the query now (debounce skipped), e.g. after the page list changed.</summary>
    public void SearchNow()
    {
        if (IsOpen)
        {
            StartSearch();
        }
    }

    /// <summary>
    /// The active document changes (tab switch): the search of the document being left, for its tab to keep. The hits
    /// are hidden and a running search is canceled.
    /// </summary>
    public SearchState Detach()
    {
        var state = Results is { } r ? r.ToState() : SearchState.Empty;
        StopDebounce();
        CancelRun();
        _target?.ShowSearchResults(null);
        Results = null;
        _target = null;
        RaiseChanged();
        return state;
    }

    /// <summary>
    /// The active document (null: none). With the popup open, a kept complete search of the document for the same query
    /// and case option is shown at once; otherwise the document is searched again.
    /// </summary>
    public void Attach(ISearchTarget? target, SearchState? kept = null)
    {
        StopDebounce();
        CancelRun();
        Results = null;
        _target = target;
        if (!IsOpen || target is null || !HasSearchableQuery)
        {
            target?.ShowSearchResults(null);
            RaiseChanged();
            return;
        }

        if (kept is { Complete: true } && kept.MatchCase == MatchCase
            && string.Equals(kept.Query, Query, StringComparison.Ordinal)
            && target.CreateSearchSource() is { } source)
        {
            Results = SearchResults.FromState(kept, source.PageCount);
            target.ShowSearchResults(Results);
            RaiseChanged();
            return;
        }

        StartSearch();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Dispose();
        CancelRun();
    }

    private void Move(int direction)
    {
        if (!IsOpen)
        {
            return;
        }

        if (IsPending || Results is null || !string.Equals(Results.Query, Query, StringComparison.Ordinal) || Results.MatchCase != MatchCase)
        {
            StartSearch(); // the first hit after the reading position becomes current by itself
            return;
        }

        if (direction > 0 ? Results.MoveNext() : Results.MovePrevious())
        {
            _target?.ShowSearchResults(Results);
            _target?.RevealSearchHit(Results.Current!.Value);
            RaiseChanged();
        }
    }

    private void OnDebounceElapsed()
    {
        if (_disposed || !IsPending)
        {
            return;
        }

        // The due time may have moved (new input after the timer fired), and system timers may fire a little before the
        // clock reaches the due time: then wait for the rest instead of dropping the search.
        var remaining = _dueAt - _time.GetUtcNow();
        if (remaining > TimeSpan.Zero)
        {
            _timer.Change(remaining, Timeout.InfiniteTimeSpan);
            return;
        }

        StartSearch();
    }

    private void StartSearch()
    {
        StopDebounce();
        CancelRun();
        var source = IsOpen && HasSearchableQuery ? _target?.CreateSearchSource() : null;
        if (source is null || _target is not { } target)
        {
            SetResults(null);
            RaiseChanged();
            return;
        }

        LastQuery = Query;
        var origin = target.GetSearchOrigin();
        var request = new SearchRequest(Query, MatchCase, origin.Page, MaxHits);
        var results = new SearchResults(Query, MatchCase, origin, source.PageCount);
        var cts = new CancellationTokenSource();
        _cts = cts;
        _searchStarted = _time.GetTimestamp();
        _firstHitAfter = null;
        IsRunning = true;
        SetResults(results);
        RaiseChanged();
        RunAsync(source, request, results, cts).Forget("search");
    }

    private async Task RunAsync(ISearchTextSource source, SearchRequest request, SearchResults results, CancellationTokenSource cts)
    {
        Exception? error = null;
        try
        {
            await _run(source, request, page => QueuePage(results, cts, page), cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // replaced by a newer search, closed or detached
        }
#pragma warning disable CA1031 // A failing background search must not take the app down: it ends like a complete one.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            error = ex;
        }

        _post(() => OnFinished(results, cts, error));
    }

    /// <summary>
    /// Search thread: a searched page waits in a queue; at most one drain waits on the UI thread (decision 73). On a
    /// complete index hundreds of pages are searched within milliseconds; they reach the view as a few batches with one
    /// redraw each instead of one dispatcher call and redraw per page.
    /// </summary>
    private void QueuePage(SearchResults results, CancellationTokenSource cts, SearchPageResult page)
    {
        _pages.Enqueue((results, cts, page));
        if (Interlocked.Exchange(ref _drainQueued, 1) == 0)
        {
            _post(DrainPages);
        }
    }

    /// <summary>UI thread: adds every queued page of the current search, then shows the results once.</summary>
    private void DrainPages()
    {
        Interlocked.Exchange(ref _drainQueued, 0);
        SearchResults? shown = null;
        SearchHit? reveal = null;
        while (_pages.TryDequeue(out var item))
        {
            var (results, cts, page) = item;
            if (_cts != cts)
            {
                continue; // stale: a newer search replaced this one
            }

            if (results.Add(page) && results.Current is { } hit)
            {
                reveal = hit;
            }

            if (_firstHitAfter is null && page.Hits.Count > 0)
            {
                _firstHitAfter = _time.GetElapsedTime(_searchStarted);
            }

            shown = results;
        }

        if (shown is null)
        {
            return;
        }

        _target?.ShowSearchResults(shown);
        if (reveal is { } current && shown.Current == current)
        {
            _target?.RevealSearchHit(current);
        }

        RaiseChanged();
    }

    private void OnFinished(SearchResults results, CancellationTokenSource cts, Exception? error)
    {
        DrainPages(); // pages reported before the end come first
        if (_cts != cts)
        {
            cts.Dispose();
            return;
        }

        if (error is not null)
        {
            // Without the query (decision 119): the warning is written in release, the search term never.
            AppLog.Warning(LogCategory.Exception, $"search: failed after {results.PagesSearched} pages: {error.GetType().Name}: {error.Message}");
            AppLog.Info(LogCategory.SearchTerm, $"search: the failed query was \"{results.Query}\"");
        }
        else
        {
            // Timing for the log (decision 72): time to the first hit and to the end (the end may wait for the index).
            AppLog.Info(LogCategory.SearchTerm, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"search: \"{results.Query}\" {results.Count} hits on {results.PagesSearched} pages, first hit after {_firstHitAfter?.TotalMilliseconds ?? double.NaN:F0} ms, complete after {_time.GetElapsedTime(_searchStarted).TotalMilliseconds:F0} ms"));
        }

        _cts = null;
        cts.Dispose();
        IsRunning = false;
        var chosen = results.Complete();
        _target?.ShowSearchResults(results);
        if (chosen && results.Current is { } hit)
        {
            _target?.RevealSearchHit(hit);
        }

        RaiseChanged();
    }

    private void StopDebounce()
    {
        IsPending = false;
        if (!_disposed)
        {
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    private void CancelRun()
    {
        if (_cts is { } cts)
        {
            _cts = null;
            cts.Cancel(); // disposed by the run's OnFinished, which then sees it is stale
        }

        IsRunning = false;
    }

    private void SetResults(SearchResults? results)
    {
        Results = results;
        _target?.ShowSearchResults(results);
    }

    private void RaiseChanged()
    {
        Changed?.Invoke(this, EventArgs.Empty);
        if (_idle is { } idle && !IsRunning && !IsPending)
        {
            _idle = null;
            idle.TrySetResult();
        }
    }
}
