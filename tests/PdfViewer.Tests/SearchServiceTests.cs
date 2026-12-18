using PdfViewer.Core.Search;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

public class SearchServiceTests
{
    // ---------------------------------------------------------------- order, incremental results, limit, cancel

    [Fact]
    public void Search_order_starts_at_the_reading_position_and_wraps()
    {
        Assert.Equal(new[] { 3, 4, 5, 0, 1, 2 }, SearchService.SearchOrder(6, 3));
        Assert.Equal(new[] { 0, 1, 2 }, SearchService.SearchOrder(3, 0));
        Assert.Equal(new[] { 2, 0, 1 }, SearchService.SearchOrder(3, 99)); // clamped to the last page
        Assert.Empty(SearchService.SearchOrder(0, 0));
    }

    [Fact]
    public async Task Pages_are_reported_one_by_one_in_search_order()
    {
        var source = new MemorySearchSource("x Nadel", "nichts", "Nadel Nadel", "nadel");
        var reported = new List<SearchPageResult>();

        var total = await SearchService.RunAsync(source, new SearchRequest("nadel", false, StartPage: 2), reported.Add, CancellationToken.None);

        Assert.Equal(new[] { 2, 3, 0, 1 }, reported.Select(r => r.Page));
        Assert.Equal(new[] { 1, 2, 3, 4 }, reported.Select(r => r.PagesSearched));
        Assert.Equal(new[] { 2, 1, 1, 0 }, reported.Select(r => r.Hits.Count));
        Assert.Equal(4, total);
        Assert.All(reported, r => Assert.False(r.LimitReached));
    }

    [Fact]
    public async Task Hit_limit_stops_the_search_and_is_reported()
    {
        var source = new MemorySearchSource("ab ab ab", "ab ab", "ab");
        var reported = new List<SearchPageResult>();

        var total = await SearchService.RunAsync(source, new SearchRequest("ab", false, MaxHits: 4), reported.Add, CancellationToken.None);

        Assert.Equal(4, total);
        Assert.Equal(2, reported.Count); // page 2 is not searched any more
        Assert.Single(reported[1].Hits);
        Assert.True(reported[1].LimitReached);
    }

    [Fact]
    public async Task Exactly_the_limit_is_not_reported_as_more()
    {
        var source = new MemorySearchSource("ab ab", "ab ab");
        var reported = new List<SearchPageResult>();

        var total = await SearchService.RunAsync(source, new SearchRequest("ab", false, MaxHits: 4), reported.Add, CancellationToken.None);

        Assert.Equal(4, total);
        Assert.DoesNotContain(reported, r => r.LimitReached);
    }

    [Fact]
    public async Task Canceled_search_stops_before_the_next_page()
    {
        using var cts = new CancellationTokenSource();
        var source = new MemorySearchSource("a", "b", "c", "d");
        var reported = new List<int>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SearchService.RunAsync(
            source,
            new SearchRequest("zz", false),
            r =>
            {
                reported.Add(r.Page);
                if (reported.Count == 2)
                {
                    cts.Cancel();
                }
            },
            cts.Token));

        Assert.Equal(new[] { 0, 1 }, reported);
        Assert.Equal(2, source.Requested.Count);
    }

    [Fact]
    public async Task Query_shorter_than_nothing_searches_nothing()
    {
        var source = new MemorySearchSource("a");

        Assert.Equal(0, await SearchService.RunAsync(source, new SearchRequest("   ", false), _ => throw new InvalidOperationException(), CancellationToken.None));
        Assert.Empty(source.Requested);
    }

    // ---------------------------------------------------------------- results: document order, current hit, cycling

    private static SearchPageResult Page(int page, int searched, params int[] starts) =>
        new(page, starts.Select(s => new SearchHit(page, s, s + 2)).ToArray(), searched, false);

    [Fact]
    public void Hits_stay_in_document_order_when_the_search_wraps()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(2), 4);

        results.Add(Page(2, 1, 5));
        results.Add(Page(3, 2, 1, 9));
        results.Add(Page(0, 3, 4));
        results.Add(Page(1, 4, 7));

        Assert.Equal(new[] { (0, 4), (1, 7), (2, 5), (3, 1), (3, 9) }, results.Hits.Select(h => (h.Page, h.Start)));
        Assert.Equal(new SearchHit(2, 5, 7), results.Current); // the first hit at the reading position stays current
        Assert.Equal(2, results.CurrentIndex); // ... and its number follows the inserted earlier pages
        Assert.Equal(2, results.HitsOnPage(3).Count);
        Assert.Empty(results.HitsOnPage(9));
    }

    [Fact]
    public void First_hit_at_or_after_the_reading_position_becomes_current_at_once()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(5), 10);

        Assert.True(results.Add(Page(5, 1, 3)));
        Assert.Equal(new SearchHit(5, 3, 5), results.Current);
        Assert.False(results.Add(Page(6, 2, 1)));
    }

    [Fact]
    public void Hits_above_the_view_on_the_origin_page_are_skipped()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(5, h => h.Start < 10), 10);

        Assert.True(results.Add(Page(5, 1, 2, 8, 12)));

        Assert.Equal(12, results.Current!.Value.Start);
    }

    [Fact]
    public void Without_a_hit_after_the_reading_position_the_first_hit_of_the_document_becomes_current()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(5, _ => true), 7);

        Assert.False(results.Add(Page(5, 1, 2)));  // above the view
        Assert.False(results.Add(Page(6, 2)));     // nothing to the end
        Assert.True(results.Add(Page(1, 4, 3)));   // wrapped: first hit of the document

        Assert.Equal(new SearchHit(1, 3, 5), results.Current);
        Assert.Equal(0, results.CurrentIndex);
    }

    [Fact]
    public void Completing_makes_the_first_hit_current_when_only_hits_above_the_view_exist()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(0, _ => true), 1);
        results.Add(Page(0, 1, 2, 6));

        Assert.Null(results.Current);
        Assert.True(results.Complete());
        Assert.Equal(0, results.CurrentIndex);
        Assert.True(results.IsComplete);
    }

    [Fact]
    public void Next_and_previous_cycle_at_the_ends()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(0), 2);
        results.Add(Page(0, 1, 1, 5));
        results.Add(Page(1, 2, 3));
        results.Complete();

        Assert.Equal(0, results.CurrentIndex);
        results.MoveNext();
        results.MoveNext();
        Assert.Equal(2, results.CurrentIndex);
        results.MoveNext();
        Assert.Equal(0, results.CurrentIndex); // after the last hit: the first
        results.MovePrevious();
        Assert.Equal(2, results.CurrentIndex); // before the first: the last
    }

    [Fact]
    public void Moving_without_hits_does_nothing()
    {
        var results = new SearchResults("ab", false, new SearchOrigin(0), 1);
        results.Complete();

        Assert.False(results.MoveNext());
        Assert.False(results.MovePrevious());
        Assert.Null(results.Current);
    }

    [Fact]
    public void Kept_state_restores_hits_current_hit_and_options()
    {
        var results = new SearchResults("Ab", true, new SearchOrigin(1), 3);
        results.Add(Page(1, 1, 4));
        results.Add(Page(2, 2, 1));
        results.Add(new SearchPageResult(0, new[] { new SearchHit(0, 2, 4) }, 3, LimitReached: true));
        results.Complete();
        results.MoveNext();

        var restored = SearchResults.FromState(results.ToState(), 3);

        Assert.Equal(results.Hits, restored.Hits);
        Assert.Equal(results.CurrentIndex, restored.CurrentIndex);
        Assert.True(restored.MatchCase);
        Assert.True(restored.LimitReached);
        Assert.True(restored.IsComplete);
        Assert.Equal("Ab", restored.Query);
    }

    [Fact]
    public void Kept_state_drops_hits_on_pages_that_no_longer_exist()
    {
        var state = new SearchState("ab", new[] { new SearchHit(0, 1, 3), new SearchHit(4, 1, 3) }, 1, true);

        var restored = SearchResults.FromState(state, 2);

        Assert.Single(restored.Hits);
        Assert.Equal(-1, restored.CurrentIndex);
    }

    // ---------------------------------------------------------------- counter

    [Fact]
    public void Counter_texts()
    {
        var results = new SearchResults("haus", false, new SearchOrigin(0), 2);

        Assert.Equal(string.Empty, SearchStatus.Format("  ", null, running: false));
        Assert.Equal(SearchStatus.TooShort, SearchStatus.Format("h", null, running: false));
        Assert.Equal(SearchStatus.Searching, SearchStatus.Format("haus", results, running: true));

        results.Add(Page(0, 1, 1, 5, 9));
        Assert.Equal("1 / 3 …", SearchStatus.Format("haus", results, running: true));
        results.MoveNext();
        results.MoveNext();
        results.Complete();
        Assert.Equal("3 / 3", SearchStatus.Format("haus", results, running: false));
    }

    [Fact]
    public void Counter_without_hits_and_red_field()
    {
        var results = new SearchResults("haus", false, new SearchOrigin(0), 2);
        Assert.False(SearchStatus.IsNoMatch("haus", results)); // still searching

        results.Complete();

        Assert.Equal(SearchStatus.NoMatches, SearchStatus.Format("haus", results, running: false));
        Assert.True(SearchStatus.IsNoMatch("haus", results));
        Assert.False(SearchStatus.IsNoMatch("h", results));
    }

    [Fact]
    public void Counter_shows_the_hit_limit_with_german_grouping()
    {
        Assert.Equal("10.000+", SearchStatus.FormatCount(10_000, limitReached: true));
        Assert.Equal("1.234", SearchStatus.FormatCount(1234, limitReached: false));
        Assert.Equal("27", SearchStatus.FormatCount(27, limitReached: false));

        var results = new SearchResults("ab", false, new SearchOrigin(0), 1);
        results.Add(new SearchPageResult(0, Enumerable.Range(0, 10_000).Select(i => new SearchHit(0, i * 3, (i * 3) + 2)).ToArray(), 1, LimitReached: true));
        results.Complete();
        Assert.Equal("1 / 10.000+", SearchStatus.Format("ab", results, running: false));
    }
}
