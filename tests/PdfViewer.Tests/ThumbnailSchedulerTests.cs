using System.Collections.Concurrent;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Scheduling;

namespace PdfViewer.Tests;

public class ThumbnailSchedulerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static ThumbnailKey K(int page) => new(new PdfViewer.Core.Documents.PageRef(0, page), 100, 141);

    [Fact]
    public async Task Thumbnails_wait_until_the_main_view_is_idle()
    {
        var mainIdle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rendered = new ConcurrentQueue<int>();
        var done = new TaskCompletionSource<ThumbnailKey>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var scheduler = new ThumbnailScheduler<string>(
            (k, _) =>
            {
                rendered.Enqueue(k.Page.SourcePageIndex);
                return "bmp";
            },
            (k, _) => done.TrySetResult(k),
            () => mainIdle.Task);

        scheduler.Update(new[] { (K(1), 0.0) });
        await Task.Delay(100);
        Assert.Empty(rendered); // main view still busy

        mainIdle.SetResult();
        Assert.Equal(K(1), await done.Task.WaitAsync(Timeout));
    }

    [Fact]
    public async Task Waiting_jobs_are_canceled_by_a_new_wanted_set()
    {
        var mainIdle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rendered = new ConcurrentQueue<int>();
        using var scheduler = new ThumbnailScheduler<string>(
            (k, _) =>
            {
                rendered.Enqueue(k.Page.SourcePageIndex);
                return "bmp";
            },
            (_, _) => { },
            () => mainIdle.Task);

        scheduler.Update(Enumerable.Range(0, 20).Select(p => (K(p), (double)p)));
        await Task.Delay(50);
        scheduler.Update(new[] { (K(100), 0.0) }); // fast scroll: everything else is obsolete
        mainIdle.SetResult();
        await scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 100 }, rendered.ToArray());
        Assert.True(scheduler.CanceledCount >= 20);
    }

    [Fact]
    public void Thumbnail_cache_has_its_own_budget()
    {
        var cache = new ThumbnailCache<string>(maxBytes: 3 * K(0).ByteSize);
        for (var p = 0; p < 5; p++)
        {
            cache.Add(K(p), "x", K(p).ByteSize);
        }

        Assert.Equal(3, cache.Count);
        Assert.True(cache.CurrentBytes <= cache.MaxBytes);
        Assert.Equal(64L * 1024 * 1024, ThumbnailCache<string>.DefaultMaxBytes);
    }
}
