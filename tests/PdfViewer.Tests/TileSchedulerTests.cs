using System.Collections.Concurrent;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Scheduling;

namespace PdfViewer.Tests;

public class TileSchedulerTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static TileSpec Spec(int col, int page = 0) =>
        new(new TileKey(new PageRef(0, page), col, 0, 100), new RectD(col * 10, 0, 10, 10), 16, 16);

    /// <summary>Fake renderer: records calls, can block until released, honors cancellation.</summary>
    private sealed class FakeRenderer
    {
        private int _concurrent;

        public ConcurrentQueue<TileKey> Started { get; } = new();
        public ManualResetEventSlim Gate { get; } = new(initialState: true);
        public int MaxConcurrent;
        public int Calls;

        public byte[] Render(TileSpec spec, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Started.Enqueue(spec.Key);
            var now = Interlocked.Increment(ref _concurrent);
            InterlockedMax(ref MaxConcurrent, now);
            try
            {
                Gate.Wait(ct);
                Thread.Sleep(1);
                ct.ThrowIfCancellationRequested();
                return new byte[spec.PixelWidth * spec.PixelHeight * 4];
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int current;
            while (value > (current = Volatile.Read(ref target)) &&
                   Interlocked.CompareExchange(ref target, value, current) != current)
            {
            }
        }
    }

    private sealed class Harness : IDisposable
    {
        public Harness(int maxConcurrency, bool blocked = false)
        {
            if (blocked)
            {
                Renderer.Gate.Reset();
            }

            Scheduler = new TileScheduler<byte[]>(Renderer.Render, (k, _) => Completed.Enqueue(k), maxConcurrency, (k, _) => Failed.Enqueue(k));
        }

        public FakeRenderer Renderer { get; } = new();
        public ConcurrentQueue<TileKey> Completed { get; } = new();
        public ConcurrentQueue<TileKey> Failed { get; } = new();
        public TileScheduler<byte[]> Scheduler { get; }

        public void Dispose() => Scheduler.Dispose();
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached in time");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Runs_jobs_in_priority_order()
    {
        using var h = new Harness(maxConcurrency: 1, blocked: true);
        h.Scheduler.Enqueue(Spec(0).Key, Spec(0), 0); // occupies the single worker
        await WaitUntil(() => h.Scheduler.RunningCount == 1);

        h.Scheduler.Enqueue(Spec(3).Key, Spec(3), 3);
        h.Scheduler.Enqueue(Spec(1).Key, Spec(1), 1);
        h.Scheduler.Enqueue(Spec(2).Key, Spec(2), 2);
        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 0, 1, 2, 3 }, h.Completed.Select(k => k.Col));
    }

    [Fact]
    public async Task Reprioritizing_a_queued_job_moves_it_forward()
    {
        using var h = new Harness(maxConcurrency: 1, blocked: true);
        h.Scheduler.Enqueue(Spec(0).Key, Spec(0), 0);
        await WaitUntil(() => h.Scheduler.RunningCount == 1);
        h.Scheduler.Enqueue(Spec(1).Key, Spec(1), 5);
        h.Scheduler.Enqueue(Spec(2).Key, Spec(2), 6);

        h.Scheduler.Enqueue(Spec(2).Key, Spec(2), 1);
        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 0, 2, 1 }, h.Completed.Select(k => k.Col));
    }

    [Fact]
    public async Task Duplicate_requests_render_once_and_call_back_once()
    {
        using var h = new Harness(maxConcurrency: 2, blocked: true);
        for (var i = 0; i < 10; i++)
        {
            h.Scheduler.Enqueue(Spec(7).Key, Spec(7), i);
        }

        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(1, h.Renderer.Calls);
        Assert.Single(h.Completed);
    }

    [Fact]
    public async Task Concurrency_limit_is_respected()
    {
        using var h = new Harness(maxConcurrency: 3, blocked: true);
        for (var i = 0; i < 20; i++)
        {
            h.Scheduler.Enqueue(Spec(i).Key, Spec(i), i);
        }

        // Jobs count as running before the thread pool starts them: wait until all three are in the renderer.
        await WaitUntil(() => Volatile.Read(ref h.Renderer.MaxConcurrent) == 3);
        await Task.Delay(50);
        Assert.Equal(3, h.Scheduler.RunningCount);

        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);
        await WaitUntil(() => h.Completed.Count == 20); // the last callbacks may still run when the scheduler is idle

        Assert.Equal(3, h.Renderer.MaxConcurrent);
        Assert.Equal(20, h.Completed.Count);
    }

    [Fact]
    public async Task Canceled_queued_job_never_runs()
    {
        using var h = new Harness(maxConcurrency: 1, blocked: true);
        h.Scheduler.Enqueue(Spec(0).Key, Spec(0), 0);
        await WaitUntil(() => h.Scheduler.RunningCount == 1);
        h.Scheduler.Enqueue(Spec(1).Key, Spec(1), 1);

        Assert.True(h.Scheduler.Cancel(Spec(1).Key));
        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.DoesNotContain(Spec(1).Key, h.Renderer.Started);
        Assert.Equal(new[] { Spec(0).Key }, h.Completed);
        Assert.Equal(1, h.Scheduler.CanceledCount);
    }

    [Fact]
    public async Task Canceled_running_job_does_not_call_back()
    {
        using var h = new Harness(maxConcurrency: 1, blocked: true);
        h.Scheduler.Enqueue(Spec(0).Key, Spec(0), 0);
        await WaitUntil(() => h.Scheduler.RunningCount == 1);

        h.Scheduler.Cancel(Spec(0).Key);
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Empty(h.Completed);
        Assert.Empty(h.Failed);
        Assert.Equal(1, h.Scheduler.CanceledCount);
    }

    [Fact]
    public async Task Rerequest_after_cancel_while_running_starts_a_fresh_job()
    {
        using var h = new Harness(maxConcurrency: 2, blocked: true);
        var key = Spec(0).Key;
        h.Scheduler.Enqueue(key, Spec(0), 0);
        await WaitUntil(() => Volatile.Read(ref h.Renderer.Calls) == 1); // render really started

        h.Scheduler.Cancel(key);
        h.Scheduler.Enqueue(key, Spec(0), 0);
        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(2, h.Renderer.Calls);
        Assert.Single(h.Completed); // only the fresh job delivers
    }

    [Fact]
    public async Task Update_cancels_tiles_that_are_no_longer_wanted()
    {
        using var h = new Harness(maxConcurrency: 1, blocked: true);
        var first = Enumerable.Range(0, 5).Select(i => new TileRequest(Spec(i), RectD.Empty, i, true)).ToList();
        h.Scheduler.Update(first);
        await WaitUntil(() => h.Scheduler.RunningCount == 1);

        var second = Enumerable.Range(10, 3).Select(i => new TileRequest(Spec(i), RectD.Empty, i, true)).ToList();
        h.Scheduler.Update(second);
        h.Renderer.Gate.Set();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { 10, 11, 12 }, h.Completed.Select(k => k.Col).Order());
        Assert.Equal(5, h.Scheduler.CanceledCount); // 1 running + 4 queued
    }

    [Fact]
    public async Task Failures_are_reported_separately()
    {
        var failed = new ConcurrentQueue<TileKey>();
        var completed = new ConcurrentQueue<TileKey>();
        using var scheduler = new TileScheduler<byte[]>(
            (spec, _) => spec.Key.Col == 1 ? throw new InvalidOperationException("broken page") : Array.Empty<byte>(),
            (k, _) => completed.Enqueue(k),
            2,
            (k, _) => failed.Enqueue(k));

        scheduler.Enqueue(Spec(0).Key, Spec(0), 0);
        scheduler.Enqueue(Spec(1).Key, Spec(1), 1);
        await scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Equal(new[] { Spec(1).Key }, failed);
        Assert.Equal(new[] { Spec(0).Key }, completed);
        Assert.Equal(1, scheduler.FailedCount);
    }

    [Fact]
    public async Task Fast_scrolling_never_delivers_unwanted_or_duplicate_results()
    {
        var delivered = new ConcurrentDictionary<TileKey, int>();
        var wantedNow = new ConcurrentDictionary<TileKey, bool>();
        using var scheduler = new TileScheduler<byte[]>(
            (spec, ct) =>
            {
                Thread.SpinWait(2000);
                ct.ThrowIfCancellationRequested();
                return Array.Empty<byte>();
            },
            (k, _) => delivered.AddOrUpdate(k, 1, (_, n) => n + 1),
            4);

        var rnd = new Random(42);
        for (var frame = 0; frame < 2000; frame++)
        {
            var start = rnd.Next(0, 500);
            var tiles = Enumerable.Range(start, 12).Select(i => new TileRequest(Spec(i % 4, i / 4), RectD.Empty, i - start, true)).ToList();
            foreach (var t in tiles)
            {
                wantedNow[t.Tile.Key] = true;
            }

            scheduler.Update(tiles);
        }

        await scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.All(delivered.Keys, k => Assert.True(wantedNow.ContainsKey(k)));
        Assert.Equal(scheduler.CompletedCount, delivered.Values.Sum());
        Assert.Equal(0, scheduler.PendingCount);
        Assert.Equal(0, scheduler.RunningCount);
    }

    [Fact]
    public async Task Dispose_cancels_everything()
    {
        var h = new Harness(maxConcurrency: 1, blocked: true);
        for (var i = 0; i < 5; i++)
        {
            h.Scheduler.Enqueue(Spec(i).Key, Spec(i), i);
        }

        await WaitUntil(() => h.Scheduler.RunningCount == 1);
        h.Dispose();
        await h.Scheduler.WhenIdleAsync().WaitAsync(Timeout);

        Assert.Empty(h.Completed);
        Assert.Throws<ObjectDisposedException>(() => h.Scheduler.Enqueue(Spec(9).Key, Spec(9), 0));
    }
}
