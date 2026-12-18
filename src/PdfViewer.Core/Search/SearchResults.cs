using PdfViewer.Core.Sessions;

namespace PdfViewer.Core.Search;

/// <summary>Where a search starts: the page at the top of the view and which of its hits lie above the view.</summary>
/// <param name="Page">Displayed page at the top of the view.</param>
/// <param name="IsBefore">True for a hit on <paramref name="Page"/> that lies above the visible area; null: none.</param>
public readonly record struct SearchOrigin(int Page, Func<SearchHit, bool>? IsBefore = null);

/// <summary>
/// The hits of one search as the view shows them (phase J2), filled page by page while the search runs. Lives on the UI
/// thread. Hits are kept in document order (page, then reading position) although pages arrive in search order (from the
/// origin page to the end, then from the first page), so "3 / 27" always counts in document order.
/// <para>
/// The current hit is the first hit at or after the reading position (<see cref="SearchOrigin"/>): the first acceptable
/// hit found on the way to the end of the document; if there is none, the search wrapped around and the first hit of
/// the document becomes current (as soon as one is found, or when the search is complete). Next/previous are cyclic.
/// </para>
/// <para>
/// Pages may arrive in any order (a search on a growing index, decision 70, reports indexed pages first). A hit only
/// becomes current once every page between the reading position and it is searched (the <i>frontier</i> of pages
/// searched without a gap in search order), so the view never jumps to a hit and then back to an earlier one. With pages
/// in search order (no index) the frontier moves with every page and nothing changes against before.
/// </para>
/// </summary>
public sealed class SearchResults
{
    private readonly List<SearchHit> _hits = new();
    private readonly Dictionary<int, IReadOnlyList<SearchHit>> _byPage = new();
    private readonly SearchOrigin _origin;
    private readonly bool[] _searched;
    private readonly HashSet<int> _provisional = new();
    private int _frontier;

    public SearchResults(string query, bool matchCase, SearchOrigin origin, int pageCount)
    {
        Query = query ?? string.Empty;
        MatchCase = matchCase;
        _origin = pageCount > 0 ? origin with { Page = Math.Clamp(origin.Page, 0, pageCount - 1) } : origin;
        PageCount = pageCount;
        _searched = new bool[Math.Max(0, pageCount)];
    }

    /// <summary>Query as typed.</summary>
    public string Query { get; }

    public bool MatchCase { get; }

    public int PageCount { get; }

    public int Count => _hits.Count;

    /// <summary>Hits in document order.</summary>
    public IReadOnlyList<SearchHit> Hits => _hits;

    /// <summary>Index of the current hit in <see cref="Hits"/>, or -1.</summary>
    public int CurrentIndex { get; private set; } = -1;

    public SearchHit? Current => CurrentIndex >= 0 ? _hits[CurrentIndex] : null;

    public int PagesSearched { get; private set; }

    /// <summary>Every page was searched, or the hit limit ended the search.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>More hits exist than were collected.</summary>
    public bool LimitReached { get; private set; }

    /// <summary>Pages wait for the background index: more hits may come (counter "27+", decision 70).</summary>
    public bool WaitingForIndex { get; private set; }

    /// <summary>Some pages were searched in a provisional text: their hits may still change (decision 75).</summary>
    public bool HasProvisional => _provisional.Count > 0;

    /// <summary>The hits of this page come from a provisional text (their rectangles come from that text, too).</summary>
    public bool IsProvisional(int page) => _provisional.Contains(page);

    /// <summary>Increases with every change (redraw).</summary>
    public int Version { get; private set; }

    /// <summary>Hits of a page in reading order (empty list for none).</summary>
    public IReadOnlyList<SearchHit> HitsOnPage(int page) => _byPage.TryGetValue(page, out var hits) ? hits : Array.Empty<SearchHit>();

    /// <summary>Adds the hits of a searched page. Returns true when this made a hit current (the view jumps to it).</summary>
    public bool Add(SearchPageResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Version++;
        PagesSearched = result.PagesSearched;
        LimitReached |= result.LimitReached;
        WaitingForIndex = result.PagesWaiting > 0;
        if (result.Provisional)
        {
            _provisional.Add(result.Page);
        }
        else
        {
            _provisional.Remove(result.Page);
        }

        if (result.Replaces)
        {
            Replace(result.Page, result.Hits);
            return false;
        }

        if (result.Hits.Count > 0 && !_byPage.ContainsKey(result.Page))
        {
            // Insert in document order: after every page before this one.
            var insertAt = LowerBound(result.Page);
            _hits.InsertRange(insertAt, result.Hits);
            _byPage[result.Page] = result.Hits.ToArray();
            if (CurrentIndex >= insertAt)
            {
                CurrentIndex += result.Hits.Count;
            }
        }

        if (result.Page < 0 || result.Page >= _searched.Length)
        {
            return false;
        }

        _searched[result.Page] = true;
        if (result.PagesWaiting == 0)
        {
            // No page waits for the index: pages are reported in search order (always so without an index), so every page
            // between the reading position and this one has been searched.
            var position = (result.Page - _origin.Page + _searched.Length) % _searched.Length;
            for (var k = _frontier; k < position; k++)
            {
                _searched[(_origin.Page + k) % _searched.Length] = true;
            }
        }

        return AdvanceFrontier();
    }

    /// <summary>
    /// The hits of a page searched again in its final text (decision 75) replace the provisional ones. The current hit
    /// stays where it is: on another page it keeps its hit (only its index moves); on this page it becomes the first new
    /// hit at or after its old position, else the next hit in document order (cyclic). The view does not jump.
    /// </summary>
    private void Replace(int page, IReadOnlyList<SearchHit> hits)
    {
        var start = LowerBound(page);
        var end = LowerBound(page + 1);
        var old = Current;
        var currentOnPage = CurrentIndex >= start && CurrentIndex < end;
        _hits.RemoveRange(start, end - start);
        _hits.InsertRange(start, hits);
        if (hits.Count > 0)
        {
            _byPage[page] = hits.ToArray();
        }
        else
        {
            _byPage.Remove(page);
        }

        if (CurrentIndex >= end)
        {
            CurrentIndex += hits.Count - (end - start);
        }
        else if (currentOnPage)
        {
            var next = start + hits.Count; // the first hit after this page
            for (var i = 0; i < hits.Count; i++)
            {
                if (hits[i].Start >= old!.Value.Start)
                {
                    next = start + i;
                    break;
                }
            }

            CurrentIndex = _hits.Count == 0 ? -1 : next % _hits.Count;
        }
    }

    /// <summary>
    /// Moves the frontier over the pages searched without a gap in search order and makes the first acceptable hit on the
    /// way current. Returns true when a hit became current.
    /// </summary>
    private bool AdvanceFrontier()
    {
        var chosen = false;
        while (_frontier < _searched.Length)
        {
            var page = (_origin.Page + _frontier) % _searched.Length;
            if (!_searched[page])
            {
                break;
            }

            _frontier++;
            if (CurrentIndex >= 0 || !_byPage.TryGetValue(page, out var hits))
            {
                continue;
            }

            var first = LowerBound(page);
            if (page > _origin.Page || (page == _origin.Page && _origin.IsBefore is null))
            {
                CurrentIndex = first;
                chosen = true;
            }
            else if (page == _origin.Page)
            {
                for (var i = 0; i < hits.Count; i++)
                {
                    if (!_origin.IsBefore!(hits[i]))
                    {
                        CurrentIndex = first + i;
                        chosen = true;
                        break;
                    }
                }

                // All hits of the origin page lie above the view: they come last in cyclic order.
            }
            else
            {
                // Wrapped around (a page before the origin): nothing after the reading position, and every page before
                // this one is searched without hits, so this is the first hit of the document.
                CurrentIndex = first;
                chosen = true;
            }
        }

        return chosen;
    }

    /// <summary>The search ended (all pages, or the hit limit). Returns true when this made a hit current.</summary>
    public bool Complete()
    {
        Version++;
        IsComplete = true;
        if (CurrentIndex < 0 && _hits.Count > 0)
        {
            CurrentIndex = 0;
            return true;
        }

        return false;
    }

    /// <summary>Next hit, cyclic (after the last comes the first). False without hits.</summary>
    public bool MoveNext() => Move(+1);

    /// <summary>Previous hit, cyclic (before the first comes the last). False without hits.</summary>
    public bool MovePrevious() => Move(-1);

    /// <summary>The search as a tab keeps it (decision 59).</summary>
    public SearchState ToState() => new(Query, _hits.ToArray(), CurrentIndex, IsComplete, MatchCase, LimitReached);

    /// <summary>Results of a completed search kept by a tab, shown again without searching.</summary>
    public static SearchResults FromState(SearchState state, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(state);
        var results = new SearchResults(state.Query, state.MatchCase, new SearchOrigin(0), pageCount);
        foreach (var group in state.Hits.Where(h => h.Page >= 0 && h.Page < pageCount).GroupBy(h => h.Page).OrderBy(g => g.Key))
        {
            var hits = group.OrderBy(h => h.Start).ToArray();
            results._hits.AddRange(hits);
            results._byPage[group.Key] = hits;
        }

        results.CurrentIndex = state.CurrentHit >= 0 && state.CurrentHit < results._hits.Count ? state.CurrentHit : -1;
        results.PagesSearched = pageCount;
        results.IsComplete = state.Complete;
        results.LimitReached = state.LimitReached;
        return results;
    }

    private bool Move(int direction)
    {
        if (_hits.Count == 0)
        {
            return false;
        }

        CurrentIndex = CurrentIndex < 0
            ? (direction > 0 ? 0 : _hits.Count - 1)
            : (CurrentIndex + direction + _hits.Count) % _hits.Count;
        Version++;
        return true;
    }

    /// <summary>Index of the first hit on a page after <paramref name="page"/> (= insertion point for that page).</summary>
    private int LowerBound(int page)
    {
        int lo = 0, hi = _hits.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_hits[mid].Page < page)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
