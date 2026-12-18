using System.Collections.Concurrent;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

public class PageTextCacheTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static PageRef P(int page) => new(0, page);

    private sealed class FakeTextProvider : IPageTextProvider
    {
        public ConcurrentBag<int> Threads { get; } = new();
        public ConcurrentDictionary<int, int> Calls { get; } = new();
        public ManualResetEventSlim Gate { get; } = new(true);
        public int FailPage { get; set; } = -1;

        public PageText GetPageText(PageRef page, CancellationToken cancellationToken)
        {
            var pageIndex = page.SourcePageIndex;
            Threads.Add(Environment.CurrentManagedThreadId);
            Calls.AddOrUpdate(pageIndex, 1, (_, n) => n + 1);
            Gate.Wait(cancellationToken);
            if (pageIndex == FailPage)
            {
                throw new InvalidOperationException("broken");
            }

            return SyntheticPage.Build(new[] { $"page {pageIndex}" }, page: pageIndex);
        }
    }

    [Fact]
    public async Task GetAsync_loads_on_background_thread_and_caches()
    {
        var provider = new FakeTextProvider();
        using var cache = new PageTextCache(provider);

        var text = await cache.GetAsync(P(4)).WaitAsync(Timeout);
        var again = await cache.GetAsync(P(4)).WaitAsync(Timeout);

        Assert.Equal("page 4", text.Text);
        Assert.Same(text, again);
        Assert.Equal(1, provider.Calls[4]);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, provider.Threads);
        Assert.True(cache.TryGet(P(4), out _));
    }

    [Fact]
    public async Task Concurrent_requests_for_one_page_load_once()
    {
        var provider = new FakeTextProvider();
        provider.Gate.Reset();
        using var cache = new PageTextCache(provider);

        var tasks = Enumerable.Range(0, 10).Select(_ => cache.GetAsync(P(2))).ToList();
        cache.Request(P(2));
        provider.Gate.Set();
        var results = await Task.WhenAll(tasks).WaitAsync(Timeout);

        Assert.Equal(1, provider.Calls[2]);
        Assert.All(results, r => Assert.Same(results[0], r));
    }

    [Fact]
    public async Task Request_raises_Loaded_without_blocking()
    {
        var provider = new FakeTextProvider();
        provider.Gate.Reset();
        using var cache = new PageTextCache(provider);
        var loaded = new TaskCompletionSource<PageText>();
        cache.Loaded += (_, t) => loaded.TrySetResult(t);

        cache.Request(P(7));
        Assert.False(cache.TryGet(P(7), out _)); // returns immediately, nothing loaded yet

        provider.Gate.Set();
        var text = await loaded.Task.WaitAsync(Timeout);
        Assert.Equal(7, text.PageIndex);
    }

    [Fact]
    public async Task Failed_page_becomes_empty_text()
    {
        var provider = new FakeTextProvider { FailPage = 1 };
        using var cache = new PageTextCache(provider);

        var text = await cache.GetAsync(P(1)).WaitAsync(Timeout);

        Assert.False(text.HasText);
    }

    [Fact]
    public async Task Cache_is_limited_by_page_count()
    {
        var provider = new FakeTextProvider();
        using var cache = new PageTextCache(provider, maxPages: 3);

        for (var p = 0; p < 5; p++)
        {
            await cache.GetAsync(P(p)).WaitAsync(Timeout);
        }

        Assert.Equal(3, cache.Count);
        Assert.False(cache.TryGet(P(0), out _));
        Assert.True(cache.TryGet(P(4), out _));
    }

    [Fact]
    public async Task Caller_cancellation_does_not_break_the_shared_load()
    {
        var provider = new FakeTextProvider();
        provider.Gate.Reset();
        using var cache = new PageTextCache(provider);
        using var cts = new CancellationTokenSource();

        var canceled = cache.GetAsync(P(3), cts.Token);
        var other = cache.GetAsync(P(3));
        cts.Cancel();
        provider.Gate.Set();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceled);
        Assert.Equal("page 3", (await other.WaitAsync(Timeout)).Text);
    }

    [Fact]
    public async Task SetWanted_cancels_unwanted_queued_loads()
    {
        var provider = new FakeTextProvider();
        provider.Gate.Reset();
        using var cache = new PageTextCache(provider, maxConcurrency: 1);

        cache.SetWanted(Enumerable.Range(0, 10).Select(p => (P(p), (double)p)));
        await Task.Delay(50);
        cache.SetWanted(new[] { (P(20), 0.0) });
        provider.Gate.Set();
        await cache.GetAsync(P(20)).WaitAsync(Timeout);
        await Task.Delay(50);

        Assert.True(provider.Calls.Keys.Count(k => k < 10) <= 1); // at most the one already running
    }

    [Fact]
    public async Task Dispose_cancels_waiters()
    {
        var provider = new FakeTextProvider();
        provider.Gate.Reset();
        var cache = new PageTextCache(provider);

        var task = cache.GetAsync(P(1));
        cache.Dispose();
        provider.Gate.Set();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task.WaitAsync(Timeout));
    }
}
