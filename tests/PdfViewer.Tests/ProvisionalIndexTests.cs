using System.Collections.Concurrent;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Search;

namespace PdfViewer.Tests;

/// <summary>
/// Scanned pages first searchable from the PDF's own text layer, later replaced by the OCR text (phase J3.8,
/// decision 75): provisional index entries, the two passes of the builder, re-searching replaced pages, the current hit
/// across a replacement and the counter.
/// </summary>
public class ProvisionalIndexTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // ---------------------------------------------------------------- index entries

    [Fact]
    public void Provisional_entry_is_searchable_and_replaced_by_the_final_one()
    {
        var index = new SearchIndex();
        var page = new PageRef(1, 3);

        Assert.True(index.AddProvisional(page, Text("Prufung", 3)));
        Assert.False(index.AddProvisional(page, Text("anders", 3)));
        Assert.True(index.Contains(page));
        Assert.False(index.IsFinal(page));
        Assert.True(index.TryGet(page, out var text, out var provisional));
        Assert.True(provisional);
        Assert.Equal("Prufung", text.Text);
        Assert.Equal(0, index.FinalCount);

        var version = index.Version;
        Assert.True(index.Add(page, Text("Prüfung", 3)));
        Assert.True(index.Version > version);
        Assert.True(index.IsFinal(page));
        Assert.True(index.TryGet(page, out text, out provisional));
        Assert.False(provisional);
        Assert.Equal("Prüfung", text.Text);
        Assert.False(index.Add(page, Text("wieder anders", 3))); // final stays
        Assert.False(index.AddProvisional(page, Text("vorläufig", 3)));
        Assert.Equal(1, index.FinalCount);
    }

    [Fact]
    public void MakeFinal_keeps_the_provisional_text_and_alias_carries_only_final_entries()
    {
        var index = new SearchIndex();
        index.AddProvisional(new PageRef(1, 0), Text("Scan", 0));
        index.Add(new PageRef(1, 1), Text("Text", 1));

        Assert.False(index.Alias(new PageRef(1, 0), new PageRef(2, 0)));
        Assert.True(index.Alias(new PageRef(1, 1), new PageRef(2, 1)));
        Assert.True(index.MakeFinal(new PageRef(1, 0)));
        Assert.False(index.MakeFinal(new PageRef(1, 0)));
        Assert.True(index.TryGet(new PageRef(1, 0), out var text, out var provisional));
        Assert.Equal(("Scan", false), (text.Text, provisional));
    }

    // ---------------------------------------------------------------- two passes

    [Fact]
    public async Task First_pass_indexes_every_page_then_the_scans_get_their_final_text()
    {
        var log = new ConcurrentQueue<string>();
        var scans = new HashSet<int> { 1, 3, 4 };
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(
            index,
            (page, _) =>
            {
                log.Enqueue($"text {page.SourcePageIndex}");
                return new IndexEntry(Text($"Schicht {page.SourcePageIndex}", page.SourcePageIndex), scans.Contains(page.SourcePageIndex));
            },
            (page, _) =>
            {
                log.Enqueue($"ocr {page.SourcePageIndex}");
                return Text($"OCR {page.SourcePageIndex}", page.SourcePageIndex);
            });
        builder.SetPages(Pages(6));
        builder.Start(focus: 2);
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        // All pages from the text layer first (around the focus), then the OCR of the scans, again around the focus.
        Assert.Equal(new[] { "text 2", "text 3", "text 1", "text 4", "text 0", "text 5", "ocr 3", "ocr 1", "ocr 4" }, log);
        Assert.True(index.TryGet(new PageRef(1, 3), out var scan, out var provisional));
        Assert.Equal(("OCR 3", false), (scan.Text, provisional));
        Assert.True(index.TryGet(new PageRef(1, 2), out var page2, out _));
        Assert.Equal("Schicht 2", page2.Text);
        Assert.Equal(100, builder.Percent);
        Assert.True(builder.IsComplete);
    }

    [Fact]
    public async Task Progress_counts_final_pages_and_completion_waits_for_the_ocr()
    {
        using var ocr = new ManualResetEventSlim(false);
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(
            index,
            (page, _) => new IndexEntry(Text("x", page.SourcePageIndex), page.SourcePageIndex == 0),
            (page, ct) =>
            {
                ocr.Wait(ct);
                return Text("y", page.SourcePageIndex);
            });
        builder.SetPages(Pages(4));
        builder.Start();
        await WaitUntil(() => builder.Indexed == 4);

        Assert.Equal(3, builder.Final);
        Assert.Equal(75, builder.Percent);
        Assert.False(builder.IsComplete);
        Assert.False(builder.WhenCompleteAsync().IsCompleted);

        ocr.Set();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);
        Assert.Equal(4, builder.Final);
    }

    [Fact]
    public async Task Failing_ocr_makes_the_provisional_text_final()
    {
        var index = new SearchIndex();
        var failed = new ConcurrentQueue<PageRef>();
        using var builder = new SearchIndexBuilder(
            index,
            (page, _) => new IndexEntry(Text("Schicht", page.SourcePageIndex), Provisional: true),
            (_, _) => throw new InvalidOperationException("keine OCR"));
        builder.PageFailed += (page, _) => failed.Enqueue(page);
        builder.SetPages(Pages(2));
        builder.Start();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(2, failed.Count);
        Assert.True(index.TryGet(new PageRef(1, 1), out var text, out var provisional));
        Assert.Equal(("Schicht", false), (text.Text, provisional));
    }

    [Fact]
    public async Task Without_a_second_pass_provisional_texts_count_as_final()
    {
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, (page, _) => new IndexEntry(Text("a", page.SourcePageIndex), Provisional: true), finish: null);
        builder.SetPages(Pages(3));
        builder.Start();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(3, index.FinalCount);
    }

    // ---------------------------------------------------------------- search

    [Fact]
    public async Task Provisional_pages_are_searched_at_once_and_again_with_the_final_text()
    {
        var index = new SearchIndex();
        var source = new IndexSearchSource(Pages(3), index);
        index.Add(new PageRef(1, 0), Text("Prüfung eins", 0));
        index.AddProvisional(new PageRef(1, 1), Text("Prufung Prüfung", 1)); // the layer misread one word
        index.Add(new PageRef(1, 2), Text("nichts", 2));
        var reported = new ConcurrentQueue<SearchPageResult>();
        var firstPass = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var run = Task.Run(() => SearchService.RunAsync(source, new SearchRequest("prüfung", false), r =>
        {
            reported.Enqueue(r);
            if (reported.Count == 3)
            {
                firstPass.TrySetResult();
            }
        }, CancellationToken.None));

        await firstPass.Task.WaitAsync(Timeout);
        Assert.False(run.IsCompleted); // waits for the OCR of page 1
        var provisional = reported.Single(r => r.Page == 1);
        Assert.True(provisional.Provisional);
        Assert.False(provisional.Replaces);
        Assert.Single(provisional.Hits);

        index.Add(new PageRef(1, 1), Text("Prüfung Prüfung", 1));
        var total = await run.WaitAsync(Timeout);

        var final = reported.Last();
        Assert.Equal((1, true, false), (final.Page, final.Replaces, final.Provisional));
        Assert.Equal(2, final.Hits.Count);
        Assert.Equal(3, final.PagesSearched); // a page searched again is not counted twice
        Assert.Equal(3, total);
    }

    [Fact]
    public void Replaced_hits_keep_the_current_hit_on_another_page()
    {
        var results = new SearchResults("x", false, new SearchOrigin(0), 3);
        results.Add(Result(0, new[] { 5 }, searched: 1));
        results.Add(Result(1, new[] { 1, 9 }, searched: 2, provisional: true));
        results.Add(Result(2, new[] { 4 }, searched: 3));
        results.MoveNext();
        results.MoveNext();
        results.MoveNext(); // current: page 2
        Assert.True(results.HasProvisional);
        Assert.True(results.IsProvisional(1));

        Assert.False(results.Add(Result(1, new[] { 2, 7, 12 }, searched: 3, replaces: true)));

        Assert.Equal(new[] { 0, 1, 1, 1, 2 }, results.Hits.Select(h => h.Page));
        Assert.Equal(new SearchHit(2, 4, 5), results.Current);
        Assert.False(results.HasProvisional);
    }

    [Fact]
    public void A_current_hit_on_a_replaced_page_moves_to_the_next_new_hit()
    {
        var results = new SearchResults("x", false, new SearchOrigin(0), 3);
        results.Add(Result(0, new[] { 5 }, searched: 1, provisional: true));
        results.Add(Result(1, Array.Empty<int>(), searched: 2));
        results.Add(Result(2, new[] { 4 }, searched: 3));
        Assert.Equal(new SearchHit(0, 5, 6), results.Current);

        results.Add(Result(0, new[] { 2, 8 }, searched: 3, replaces: true));
        Assert.Equal(new SearchHit(0, 8, 9), results.Current); // at or after the old position

        results.Add(Result(0, Array.Empty<int>(), searched: 3, replaces: true));
        Assert.Equal(new SearchHit(2, 4, 5), results.Current); // the page has no hit any more: the next one

        results.Add(Result(2, Array.Empty<int>(), searched: 3, replaces: true));
        Assert.Null(results.Current);
        Assert.Equal(0, results.Count);
    }

    [Fact]
    public void Counter_marks_provisional_hits()
    {
        var results = new SearchResults("nadel", false, new SearchOrigin(0), 2);
        results.Add(Result(0, new[] { 1, 5 }, searched: 1, provisional: true));
        results.Add(Result(1, new[] { 3 }, searched: 2));

        Assert.Equal("1 / 3 (vorläufig)", SearchStatus.Format("nadel", results, running: true));
        results.Add(Result(0, new[] { 1 }, searched: 2, replaces: true));
        Assert.Equal("1 / 2 …", SearchStatus.Format("nadel", results, running: true));

        var none = new SearchResults("nadel", false, new SearchOrigin(0), 1);
        none.Add(Result(0, Array.Empty<int>(), searched: 1, provisional: true));
        Assert.Equal("Keine Treffer (vorläufig)", SearchStatus.Format("nadel", none, running: true));
        Assert.False(SearchStatus.IsNoMatch("nadel", none)); // not red while the OCR may still find it
    }

    private static SearchablePageText Text(string text, int page) => SearchIndexTests.Text(text, page);

    private static PageRef[] Pages(int count) => Enumerable.Range(0, count).Select(i => new PageRef(1, i)).ToArray();

    private static SearchPageResult Result(int page, int[] starts, int searched, bool provisional = false, bool replaces = false) =>
        new(page, starts.Select(s => new SearchHit(page, s, s + 1)).ToArray(), searched, false, 0, provisional, replaces);

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException();
            }

            await Task.Delay(5);
        }
    }
}
