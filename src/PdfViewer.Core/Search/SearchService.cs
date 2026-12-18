namespace PdfViewer.Core.Search;

/// <summary>What to search: the query as typed, the case option, where to start and the hit limit.</summary>
/// <param name="Query">Query as typed (normalized by the search).</param>
/// <param name="MatchCase">"Groß-/Kleinschreibung beachten".</param>
/// <param name="StartPage">First page searched (the page at the top of the view); the search wraps around to page 0.</param>
/// <param name="MaxHits">The search stops after this many hits.</param>
public sealed record SearchRequest(string Query, bool MatchCase, int StartPage = 0, int MaxHits = SearchService.DefaultMaxHits)
{
    /// <summary>The query in the form that is searched (empty: nothing to search).</summary>
    public string NormalizedQuery { get; } = SearchNormalizer.NormalizeQuery(Query, MatchCase);
}

/// <summary>Hits of one searched page, reported as soon as the page is searched.</summary>
/// <param name="Page">Displayed page index.</param>
/// <param name="Hits">Hits of the page in reading order (possibly cut at the hit limit).</param>
/// <param name="PagesSearched">Pages searched so far, this one included.</param>
/// <param name="LimitReached">The hit limit was reached with this page; the search ends here.</param>
/// <param name="PagesWaiting">Pages not searched yet because the background index has not reached them (decision 70).</param>
/// <param name="Provisional">The hits come from a provisional text and will be reported again (decision 75).</param>
/// <param name="Replaces">The page was reported before: these hits replace its earlier ones.</param>
public sealed record SearchPageResult(int Page, IReadOnlyList<SearchHit> Hits, int PagesSearched, bool LimitReached, int PagesWaiting = 0, bool Provisional = false, bool Replaces = false);

/// <summary>
/// Full-text search over a document (phase J2). Runs on the calling (background) context, page by page in the order
/// <see cref="SearchOrder"/> (from the start page to the end, then from the first page up to the start page), and
/// reports every page as soon as it is searched, so hits appear incrementally and the first hit after the reading
/// position is found first. Cancellation is checked before and after every page. The text comes from an
/// <see cref="ISearchTextSource"/>.
/// <para>
/// On a search index that is still being built (<see cref="IIndexedSearchTextSource"/>, decision 70) the search does not
/// wait page by page: it searches every indexed page at once (in search order), then waits for the index to grow and
/// searches the new pages as they come, until all are searched. Pages may then be reported out of search order;
/// <see cref="SearchResults"/> keeps the current hit stable. Each report says how many pages still wait for the index.
/// </para>
/// </summary>
public static class SearchService
{
    /// <summary>The search stops after this many hits (shown as "10.000+").</summary>
    public const int DefaultMaxHits = 10_000;

    /// <summary>Pages in search order: <paramref name="startPage"/> … last, then 0 … <paramref name="startPage"/> − 1.</summary>
    public static IEnumerable<int> SearchOrder(int pageCount, int startPage)
    {
        if (pageCount <= 0)
        {
            yield break;
        }

        startPage = Math.Clamp(startPage, 0, pageCount - 1);
        for (var i = 0; i < pageCount; i++)
        {
            yield return (startPage + i) % pageCount;
        }
    }

    /// <summary>
    /// Searches every page (until the hit limit) and reports each through <paramref name="onPage"/>. Returns the total
    /// number of hits. Throws <see cref="OperationCanceledException"/> when canceled.
    /// </summary>
    public static async Task<int> RunAsync(ISearchTextSource source, SearchRequest request, Action<SearchPageResult> onPage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(onPage);
        var query = request.NormalizedQuery;
        if (query.Length == 0)
        {
            return 0;
        }

        if (source is IIndexedSearchTextSource indexed)
        {
            return await RunOnIndexAsync(indexed, request, query, onPage, cancellationToken).ConfigureAwait(false);
        }

        var total = 0;
        var searched = 0;
        foreach (var page in SearchOrder(source.PageCount, request.StartPage))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = await source.GetPageAsync(page, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            // One more than allowed tells "exactly the limit" from "more than the limit".
            var hits = text.Find(query, request.MatchCase, request.MaxHits - total + 1);
            var limit = total + hits.Count > request.MaxHits;
            if (limit)
            {
                hits.RemoveRange(request.MaxHits - total, hits.Count - (request.MaxHits - total));
            }

            total += hits.Count;
            searched++;
            onPage(new SearchPageResult(page, hits, searched, limit));
            if (limit)
            {
                break;
            }
        }

        return total;
    }

    /// <summary>
    /// The search on a (possibly growing) index: indexed pages at once, the others as they are indexed. A page with a
    /// provisional text (decision 75) is searched at once and again when its final text arrives; that report replaces
    /// the page's earlier hits (<see cref="SearchPageResult.Replaces"/>). The search ends when every page was searched in
    /// its final text (or at the hit limit).
    /// </summary>
    private static async Task<int> RunOnIndexAsync(IIndexedSearchTextSource source, SearchRequest request, string query, Action<SearchPageResult> onPage, CancellationToken cancellationToken)
    {
        var pending = SearchOrder(source.PageCount, request.StartPage).ToList();
        var reported = new Dictionary<int, int>(); // page -> hits reported for it
        var total = 0;
        var searched = 0;
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var version = source.Version; // read first: a page indexed meanwhile is either seen below or wakes the wait
            var remaining = new List<int>(pending.Count);
            var ready = new List<(int Page, SearchablePageText Text, bool Provisional)>();
            var notIndexed = 0;
            foreach (var page in pending)
            {
                if (!source.TryGetIndexed(page, out var text, out var provisional))
                {
                    remaining.Add(page);
                    notIndexed++;
                    continue;
                }

                if (provisional)
                {
                    remaining.Add(page); // searched again with the final text
                    if (reported.ContainsKey(page))
                    {
                        continue; // this provisional text was searched already
                    }
                }

                ready.Add((page, text, provisional));
            }

            foreach (var (page, text, provisional) in ready)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var replaces = reported.TryGetValue(page, out var before);
                var others = total - before;
                var hits = text.Find(query, request.MatchCase, request.MaxHits - others + 1);
                var limit = others + hits.Count > request.MaxHits;
                if (limit)
                {
                    hits.RemoveRange(request.MaxHits - others, hits.Count - (request.MaxHits - others));
                }

                total = others + hits.Count;
                reported[page] = hits.Count;
                if (!replaces)
                {
                    searched++;
                }

                onPage(new SearchPageResult(page, hits, searched, limit, notIndexed, provisional, replaces));
                if (limit)
                {
                    return total;
                }
            }

            pending = remaining;
            if (pending.Count > 0)
            {
                await source.WaitForChangeAsync(version, cancellationToken).ConfigureAwait(false);
            }
        }

        return total;
    }
}
