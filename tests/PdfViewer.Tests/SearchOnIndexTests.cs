using PdfViewer.Core.Documents;
using PdfViewer.Core.Scheduling;
using PdfViewer.Core.Search;

namespace PdfViewer.Tests;

/// <summary>
/// The search on a search index that is still being built (phase J3.3, decision 70): indexed pages at once, the rest as
/// the index grows, the result only grows by new hits, the current hit stays stable, the counter shows "27+".
/// </summary>
public class SearchOnIndexTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Indexed_pages_are_searched_at_once_and_the_rest_as_it_is_indexed()
    {
        var (index, source) = Document("Nadel", "nichts", "Nadel Nadel", "nadel", "Heu");
        Index(index, 2, "Nadel Nadel");
        Index(index, 4, "Heu");
        var reported = new List<SearchPageResult>();
        var firstTwo = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var run = Task.Run(() => SearchService.RunAsync(source, new SearchRequest("nadel", false, StartPage: 1), r =>
        {
            lock (reported)
            {
                reported.Add(r);
                if (reported.Count == 2)
                {
                    firstTwo.TrySetResult();
                }
            }
        }, CancellationToken.None));

        await firstTwo.Task.WaitAsync(Timeout);
        lock (reported)
        {
            // Only the indexed pages, in search order (from page 1: 2, then 4), each saying how many still wait.
            Assert.Equal(new[] { 2, 4 }, reported.Select(r => r.Page));
            Assert.Equal(new[] { 3, 3 }, reported.Select(r => r.PagesWaiting));
        }

        Assert.False(run.IsCompleted); // waits for the index
        Index(index, 0, "Nadel");
        Index(index, 1, "nichts");
        Index(index, 3, "nadel");
        var total = await run.WaitAsync(Timeout);

        Assert.Equal(4, total);
        Assert.Equal(5, reported.Count);
        Assert.Equal(new[] { 2, 4 }, reported.Take(2).Select(r => r.Page));
        Assert.Equal(0, reported[^1].PagesWaiting);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, reported.Select(r => r.PagesSearched));
        Assert.Equal(5, reported.Select(r => r.Page).Distinct().Count());
    }

    [Fact]
    public async Task A_complete_index_gives_the_same_hits_as_the_search_without_index()
    {
        var texts = new[] { "a Nadel b", "keine", "Nadel und nadel", "NADEL", "x" };
        var (index, source) = Document(texts);
        for (var i = 0; i < texts.Length; i++)
        {
            Index(index, i, texts[i]);
        }

        var viaIndex = new List<SearchPageResult>();
        var direct = new List<SearchPageResult>();
        await SearchService.RunAsync(source, new SearchRequest("nadel", false, StartPage: 3), viaIndex.Add, CancellationToken.None);
        await SearchService.RunAsync(new MemorySearchSource(texts), new SearchRequest("nadel", false, StartPage: 3), direct.Add, CancellationToken.None);

        Assert.Equal(direct.Select(r => r.Page), viaIndex.Select(r => r.Page)); // complete index: plain search order
        Assert.Equal(direct.SelectMany(r => r.Hits), viaIndex.SelectMany(r => r.Hits));
        Assert.All(viaIndex, r => Assert.Equal(0, r.PagesWaiting));
    }

    [Fact]
    public async Task Results_only_grow_by_new_hits_while_the_index_grows()
    {
        var texts = Enumerable.Range(0, 12).Select(i => i % 3 == 0 ? $"Nadel {i}" : $"Heu {i}").ToArray();
        var (index, source) = Document(texts);
        var results = new SearchResults("nadel", false, new SearchOrigin(0), texts.Length);
        var snapshots = new List<SearchHit[]>();
        var run = Task.Run(() => SearchService.RunAsync(source, new SearchRequest("nadel", false), r =>
        {
            lock (results)
            {
                results.Add(r);
                snapshots.Add(results.Hits.ToArray());
            }
        }, CancellationToken.None));

        foreach (var page in new[] { 6, 7, 5, 8, 4, 9, 3, 10, 2, 11, 1, 0 })
        {
            Index(index, page, texts[page]);
            await Task.Delay(2);
        }

        await run.WaitAsync(Timeout);
        lock (results)
        {
            for (var i = 1; i < snapshots.Count; i++)
            {
                // Every earlier hit is still there: a later snapshot only adds hits.
                Assert.True(snapshots[i - 1].All(h => snapshots[i].Contains(h)));
            }

            Assert.Equal(new[] { 0, 3, 6, 9 }, results.Hits.Select(h => h.Page));
        }
    }

    [Fact]
    public async Task Cancel_while_waiting_for_the_index_ends_the_search()
    {
        var (index, source) = Document("a", "b");
        Index(index, 0, "a");
        using var cts = new CancellationTokenSource();
        var run = SearchService.RunAsync(source, new SearchRequest("zz", false), _ => { }, cts.Token);
        await Task.Delay(20);
        Assert.False(run.IsCompleted);

        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Timeout));
    }

    [Fact]
    public async Task Hit_limit_on_the_index_stops_at_once()
    {
        var (index, source) = Document("ab ab ab", "ab ab", "ab");
        Index(index, 0, "ab ab ab");
        Index(index, 1, "ab ab"); // page 2 is never indexed: the limit ends the search before it is needed
        var reported = new List<SearchPageResult>();

        var total = await SearchService.RunAsync(source, new SearchRequest("ab", false, MaxHits: 4), reported.Add, CancellationToken.None).WaitAsync(Timeout);

        Assert.Equal(4, total);
        Assert.True(reported[^1].LimitReached);
    }

    // ---------------------------------------------------------------- current hit with pages out of order

    [Fact]
    public void Current_hit_waits_until_the_pages_before_it_are_searched()
    {
        var results = new SearchResults("nadel", false, new SearchOrigin(2), 6);

        Assert.False(results.Add(Page(5, 1, searched: 1, waiting: 5)));
        Assert.Equal(-1, results.CurrentIndex); // pages 2-4 may still have an earlier hit
        Assert.False(results.Add(Page(2, 0, searched: 2, waiting: 3)));
        Assert.Equal(-1, results.CurrentIndex);
        Assert.True(results.Add(Page(3, 1, searched: 3, waiting: 2)));
        Assert.Equal(3, results.Current!.Value.Page); // not page 5, which arrived first
        Assert.False(results.Add(Page(4, 1, searched: 4, waiting: 1)));
        Assert.Equal(3, results.Current!.Value.Page);
        Assert.Equal(new[] { 3, 4, 5 }, results.Hits.Select(h => h.Page));
    }

    [Fact]
    public void Wrapped_around_the_first_hit_of_the_document_becomes_current_once_the_pages_before_it_are_searched()
    {
        var results = new SearchResults("nadel", false, new SearchOrigin(3), 5);
        results.Add(Page(3, 0, 1, 4));
        results.Add(Page(4, 0, 2, 3));
        Assert.False(results.Add(Page(1, 1, 3, 2))); // page 0 is not searched yet
        Assert.True(results.Add(Page(0, 0, 4, 1)));
        Assert.Equal(1, results.Current!.Value.Page);
        Assert.Equal(0, results.CurrentIndex);
    }

    [Fact]
    public void Pages_in_search_order_choose_as_before()
    {
        var results = new SearchResults("nadel", false, new SearchOrigin(1), 4);
        Assert.False(results.Add(Page(1, 0, 1, 0)));
        Assert.True(results.Add(Page(2, 2, 2, 0)));
        Assert.Equal(2, results.Current!.Value.Page);
        Assert.False(results.Add(Page(3, 1, 3, 0)));
        Assert.False(results.Add(Page(0, 1, 4, 0)));
        Assert.Equal(2, results.Current!.Value.Page);
        Assert.Equal(1, results.CurrentIndex); // the hit of page 0 was inserted before it
    }

    // ---------------------------------------------------------------- counter

    [Fact]
    public void Counter_shows_plus_while_pages_wait_for_the_index()
    {
        var results = new SearchResults("nadel", false, new SearchOrigin(0), 10);
        results.Add(Page(0, 3, 1, 9));

        Assert.Equal("1 / 3+", SearchStatus.Format("nadel", results, running: true));
        results.Add(Page(1, 1, 2, 0));
        Assert.Equal("1 / 4 …", SearchStatus.Format("nadel", results, running: true));
        results.Complete();
        Assert.Equal("1 / 4", SearchStatus.Format("nadel", results, running: false));
    }

    [Fact]
    public void Index_progress_text()
    {
        Assert.Equal("Index wird erstellt 37 %", SearchStatus.FormatIndexProgress(37));
        Assert.Equal("Index wird erstellt 0 %", SearchStatus.FormatIndexProgress(-5));
        Assert.Equal("Index wird erstellt 99 %", SearchStatus.FormatIndexProgress(100)); // shown only while not complete
    }

    [Fact]
    public void Controller_counter_on_a_growing_index()
    {
        var time = new ManualTimeProvider();
        var ui = new ManualDispatcher();
        var (index, source) = Document("Nadel", "Nadel", "Heu");
        Index(index, 0, "Nadel");
        var target = new RecordingSearchTarget(source);
        using var controller = new SearchController(time, ui.Post, (s, r, onPage, ct) => SearchService.RunAsync(s, r, onPage, ct));
        controller.Attach(target);
        controller.Open();
        controller.SetQuery("nadel");
        controller.SearchNow();
        WaitFor(() => ui.Drain() > 0 && controller.Results is { Count: 1 });

        Assert.True(controller.IsRunning);
        Assert.Equal("1 / 1+", controller.StatusText);

        Index(index, 1, "Nadel");
        Index(index, 2, "Heu");
        WaitFor(() =>
        {
            ui.Drain();
            return !controller.IsRunning;
        });

        Assert.Equal("1 / 2", controller.StatusText);
    }

    [Fact]
    public void Pages_searched_quickly_reach_the_view_in_one_batch()
    {
        var time = new ManualTimeProvider();
        var ui = new ManualDispatcher();
        var texts = Enumerable.Range(0, 200).Select(i => i % 10 == 0 ? $"Nadel {i}" : $"Heu {i}").ToArray();
        var (index, source) = Document(texts);
        for (var i = 0; i < texts.Length; i++)
        {
            Index(index, i, texts[i]);
        }

        var target = new RecordingSearchTarget(source);
        using var controller = new SearchController(time, ui.Post);
        controller.Attach(target);
        controller.Open();
        controller.SetQuery("nadel");
        controller.SearchNow();
        var shownBefore = target.ShowCalls;
        WaitFor(() => WaitForFinish(ui, controller));

        Assert.Equal(20, controller.Results!.Count);
        Assert.True(target.ShowCalls - shownBefore <= 4, $"{target.ShowCalls - shownBefore} redraws for 200 pages");
        Assert.Equal("1 / 20", controller.StatusText);
        Assert.Equal(0, Assert.Single(target.Revealed).Page);
    }

    /// <summary>Lets the search finish on the thread pool, then runs everything it posted at once (one UI turn).</summary>
    private static bool WaitForFinish(ManualDispatcher ui, SearchController controller)
    {
        Thread.Sleep(200);
        ui.Drain();
        return !controller.IsRunning;
    }

    // ---------------------------------------------------------------- render priority

    [Fact]
    public void Gate_waits_for_a_quiet_view_and_idle_renderers()
    {
        var time = new ManualTimeProvider();
        var gate = new RenderPriorityGate(time, TimeSpan.FromMilliseconds(250));
        var busy = false;
        using (gate.Register(() => busy))
        {
            Assert.True(gate.IsClear);

            gate.NoteInteraction(); // the user scrolls
            Assert.False(gate.IsClear);
            time.Advance(TimeSpan.FromMilliseconds(200));
            Assert.False(gate.IsClear);
            time.Advance(TimeSpan.FromMilliseconds(60));
            Assert.True(gate.IsClear);

            busy = true; // tiles queued
            Assert.False(gate.IsClear);
            busy = false;
            Assert.True(gate.IsClear);
            busy = true;
        }

        Assert.True(gate.IsClear); // a closed document's renderer no longer counts
    }

    [Fact]
    public async Task Gate_releases_waiters_once_rendering_is_done()
    {
        var gate = new RenderPriorityGate(TimeProvider.System, TimeSpan.Zero);
        var busy = true;
        using var registration = gate.Register(() => Volatile.Read(ref busy));
        var wait = gate.WaitForTurnAsync(CancellationToken.None);
        await Task.Delay(60);
        Assert.False(wait.IsCompleted);

        Volatile.Write(ref busy, false);
        await wait.WaitAsync(Timeout);
    }

    private static (SearchIndex Index, IndexSearchSource Source) Document(params string[] texts)
    {
        var index = new SearchIndex();
        var pages = Enumerable.Range(0, texts.Length).Select(i => new PageRef(1, i)).ToArray();
        return (index, new IndexSearchSource(pages, index));
    }

    private static void Index(SearchIndex index, int page, string text) =>
        index.Add(new PageRef(1, page), SearchablePageText.Build(page, SyntheticPage.Build(new[] { text }, page: page)));

    private static SearchPageResult Page(int page, int hits, int searched, int waiting) =>
        new(page, Enumerable.Range(0, hits).Select(i => new SearchHit(page, i * 10, (i * 10) + 5)).ToArray(), searched, false, waiting);

    private static void WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException();
            }

            Thread.Sleep(5);
        }
    }
}
