using System.Collections.Concurrent;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Search;

namespace PdfViewer.Tests;

/// <summary>Background indexing with a fake text provider (phase J3.3, decision 70).</summary>
public class SearchIndexBuilderTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void Order_goes_out_from_the_focus_in_both_directions()
    {
        Assert.Equal(new[] { 3, 4, 2, 5, 1, 0 }, SearchIndexBuilder.Order(6, 3));
        Assert.Equal(new[] { 0, 1, 2, 3 }, SearchIndexBuilder.Order(4, 0));
        Assert.Equal(new[] { 3, 2, 1, 0 }, SearchIndexBuilder.Order(4, 3));
        Assert.Equal(new[] { 3, 2, 1, 0 }, SearchIndexBuilder.Order(4, 99)); // clamped
        Assert.Empty(SearchIndexBuilder.Order(0, 0));
    }

    [Fact]
    public async Task Indexes_every_page_starting_at_the_current_one()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract);
        builder.SetPages(Pages(7));

        builder.Start(focus: 4);
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 4, 5, 3, 6, 2, 1, 0 }, fake.Extracted.Select(p => p.SourcePageIndex));
        Assert.Equal(7, index.Count);
        Assert.Equal(7, builder.Indexed);
        Assert.True(builder.IsComplete);
        Assert.True(index.TryGet(new PageRef(1, 5), out var text));
        Assert.Equal("Seite 5", text.Text);
    }

    [Fact]
    public async Task Focus_moves_the_center_for_the_remaining_pages()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract);
        builder.SetPages(Pages(10));
        fake.Block(); // the first page waits
        builder.Start(focus: 0);
        await fake.Started.WaitAsync(Timeout);

        builder.Focus(7); // the user jumped to page 8
        fake.Release();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 0, 7, 8, 6, 9, 5, 4, 3, 2, 1 }, fake.Extracted.Select(p => p.SourcePageIndex));
    }

    [Fact]
    public async Task Pages_already_in_the_index_and_duplicates_are_not_extracted_again()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        index.Add(new PageRef(1, 1), SearchIndexTests.Text("schon da", 1));
        using var builder = new SearchIndexBuilder(index, fake.Extract);

        // Page 2 displayed twice and once rotated: one source page.
        builder.SetPages(new[] { new PageRef(1, 0), new PageRef(1, 1), new PageRef(1, 2), new PageRef(1, 2, 90), new PageRef(1, 2) });
        Assert.Equal(3, builder.Total);
        Assert.Equal(1, builder.Indexed);
        builder.Start();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 0, 2 }, fake.Extracted.Select(p => p.SourcePageIndex));
    }

    [Fact]
    public async Task Pause_stops_between_pages_and_resume_continues()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract);
        builder.SetPages(Pages(5));
        fake.Block();
        builder.Start();
        await fake.Started.WaitAsync(Timeout);

        builder.Pause();
        Assert.True(builder.IsPaused);
        fake.Release(); // the page in progress completes, no new one starts
        await WaitUntil(() => index.Count == 1);
        await Task.Delay(100);
        Assert.Single(fake.Extracted);
        Assert.False(builder.IsComplete);

        builder.Resume();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);
        Assert.Equal(5, fake.Extracted.Count);
    }

    [Fact]
    public async Task Waits_for_its_turn_before_every_page()
    {
        using var fake = new FakeProvider();
        var turns = 0;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task WaitForTurn(CancellationToken ct)
        {
            Interlocked.Increment(ref turns);
            return gate.Task.WaitAsync(ct);
        }

        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract, waitForTurn: WaitForTurn);
        builder.SetPages(Pages(3));
        builder.Start();
        await WaitUntil(() => Volatile.Read(ref turns) == 1);
        await Task.Delay(50);
        Assert.Empty(fake.Extracted); // rendering is busy: nothing indexed

        gate.SetResult();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);
        Assert.Equal(3, fake.Extracted.Count);
        Assert.True(turns >= 3);
    }

    [Fact]
    public async Task Progress_is_reported_per_page()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract);
        var progress = new ConcurrentQueue<int>();
        builder.ProgressChanged += (_, _) => progress.Enqueue(builder.Indexed);
        builder.SetPages(Pages(4));
        builder.Start();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(0, progress.First()); // SetPages
        Assert.Equal(4, progress.Last());
        Assert.Equal(5, progress.Count);
        Assert.Equal(4, builder.Total);
    }

    [Fact]
    public async Task Dispose_cancels_the_running_page_and_adds_nothing_more()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        var builder = new SearchIndexBuilder(index, fake.Extract);
        builder.SetPages(Pages(5));
        fake.Block();
        builder.Start();
        await fake.Started.WaitAsync(Timeout);

        builder.Dispose();
        await fake.Canceled.WaitAsync(Timeout); // the extraction saw its token
        fake.Release();
        await Task.Delay(100);

        Assert.Equal(0, index.Count);
        builder.SetPages(Pages(8)); // ignored after Dispose
        builder.Dispose(); // twice is fine
        Assert.Equal(5, builder.Total);
    }

    [Fact]
    public async Task A_failing_page_is_indexed_as_empty_and_reported()
    {
        using var fake = new FakeProvider { FailOn = 1 };
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract);
        var failed = new ConcurrentQueue<PageRef>();
        builder.PageFailed += (page, _) => failed.Enqueue(page);
        builder.SetPages(Pages(3));
        builder.Start();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(new PageRef(1, 1), Assert.Single(failed));
        Assert.True(index.TryGet(new PageRef(1, 1), out var empty));
        Assert.Equal(string.Empty, empty.Text);
        Assert.Equal(3, index.Count);
    }

    [Fact]
    public async Task New_pages_are_indexed_after_completion()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract);
        builder.SetPages(Pages(2));
        builder.Start();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        // Pages of another document inserted in the middle.
        fake.Block();
        builder.SetPages(new[] { new PageRef(1, 0), new PageRef(2, 0), new PageRef(2, 1), new PageRef(1, 1) });
        Assert.False(builder.IsComplete);
        Assert.Equal(2, builder.Indexed);
        fake.Release();
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(4, index.Count);
        Assert.Equal(4, fake.Extracted.Count);
    }

    [Fact]
    public async Task Several_workers_index_every_page_once()
    {
        using var fake = new FakeProvider();
        var index = new SearchIndex();
        using var builder = new SearchIndexBuilder(index, fake.Extract, workers: 3);
        builder.SetPages(Pages(50));
        builder.Start(focus: 25);
        await builder.WhenCompleteAsync().WaitAsync(Timeout);

        Assert.Equal(50, index.Count);
        Assert.Equal(50, fake.Extracted.Distinct().Count());
        Assert.Equal(50, fake.Extracted.Count);
        Assert.Equal(3, builder.Workers);
    }

    private static PageRef[] Pages(int count) => Enumerable.Range(0, count).Select(i => new PageRef(1, i)).ToArray();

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

    /// <summary>Returns "Seite n" per page; can hold the next extraction until released.</summary>
    private sealed class FakeProvider : IDisposable
    {
        private readonly ManualResetEventSlim _gate = new(true);
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<PageRef> Extracted { get; } = new();

        public int FailOn { get; init; } = -1;

        public Task Started => _started.Task;

        public Task Canceled => _canceled.Task;

        public void Block() => _gate.Reset();

        public void Release() => _gate.Set();

        public void Dispose() => _gate.Dispose();

        public SearchablePageText Extract(PageRef page, CancellationToken ct)
        {
            Extracted.Enqueue(page);
            _started.TrySetResult();
            try
            {
                _gate.Wait(ct);
            }
            catch (OperationCanceledException)
            {
                _canceled.TrySetResult();
                throw;
            }

            if (page.SourcePageIndex == FailOn)
            {
                throw new InvalidOperationException("kaputt");
            }

            return SearchIndexTests.Text($"Seite {page.SourcePageIndex}", page.SourcePageIndex);
        }
    }
}
