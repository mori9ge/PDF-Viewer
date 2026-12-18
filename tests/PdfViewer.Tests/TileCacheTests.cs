using PdfViewer.Core.Caching;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Tests;

public class TileCacheTests
{
    private static TileKey K(int i) => new(new PageRef(0, 0), i, 0, 100);

    [Fact]
    public void Evicts_least_recently_used_first()
    {
        var evicted = new List<TileKey>();
        var cache = new TileCache<string>(300, (k, _) => evicted.Add(k));

        cache.Add(K(1), "a", 100);
        cache.Add(K(2), "b", 100);
        cache.Add(K(3), "c", 100);
        Assert.True(cache.TryGet(K(1), out _)); // 1 becomes most recent, 2 is now oldest

        cache.Add(K(4), "d", 100);

        Assert.Equal(new[] { K(2) }, evicted);
        Assert.False(cache.Contains(K(2)));
        Assert.Equal(new[] { K(4), K(1), K(3) }, cache.GetKeysByRecency());
    }

    [Fact]
    public void Byte_limit_is_never_exceeded_and_large_items_evict_several()
    {
        var cache = new TileCache<string>(1000);
        for (var i = 0; i < 10; i++)
        {
            cache.Add(K(i), "x", 100);
        }

        Assert.Equal(1000, cache.CurrentBytes);

        cache.Add(K(99), "big", 450);

        Assert.True(cache.CurrentBytes <= 1000);
        Assert.Equal(950, cache.CurrentBytes);
        Assert.False(cache.Contains(K(0)));
        Assert.False(cache.Contains(K(4)));
        Assert.True(cache.Contains(K(5)));
        Assert.Equal(5, cache.Evictions);
    }

    [Fact]
    public void Item_larger_than_budget_is_rejected_without_flushing_cache()
    {
        var cache = new TileCache<string>(500);
        cache.Add(K(1), "a", 100);

        Assert.False(cache.Add(K(2), "huge", 501));
        Assert.True(cache.Contains(K(1)));
        Assert.Equal(100, cache.CurrentBytes);
    }

    [Fact]
    public void Replacing_a_key_updates_size_and_value()
    {
        var cache = new TileCache<string>(1000);
        cache.Add(K(1), "old", 300);
        cache.Add(K(1), "new", 200);

        Assert.Equal(1, cache.Count);
        Assert.Equal(200, cache.CurrentBytes);
        Assert.True(cache.TryGet(K(1), out var v));
        Assert.Equal("new", v);
    }

    [Fact]
    public void Peek_does_not_change_recency_or_statistics()
    {
        var cache = new TileCache<string>(200);
        cache.Add(K(1), "a", 100);
        cache.Add(K(2), "b", 100);

        Assert.True(cache.TryPeek(K(1), out _));
        cache.Add(K(3), "c", 100);

        Assert.False(cache.Contains(K(1))); // still evicted first
        Assert.Equal(0, cache.Hits + cache.Misses);
    }

    [Fact]
    public void Hit_rate_counts_gets()
    {
        var cache = new TileCache<string>(1000);
        cache.Add(K(1), "a", 10);

        cache.TryGet(K(1), out _);
        cache.TryGet(K(1), out _);
        cache.TryGet(K(1), out _);
        cache.TryGet(K(2), out _);

        Assert.Equal(0.75, cache.HitRate, 6);
    }

    [Fact]
    public void RemovePage_and_Clear_release_bytes()
    {
        var cache = new TileCache<string>(10_000);
        cache.Add(new TileKey(new PageRef(0, 0), 0, 0, 100), "a", 100);
        cache.Add(new TileKey(new PageRef(0, 1), 0, 0, 100), "b", 100);
        cache.Add(new TileKey(new PageRef(0, 1), 1, 0, 100), "c", 100);

        Assert.Equal(2, cache.RemovePage(new PageRef(0, 1)));
        Assert.Equal(100, cache.CurrentBytes);

        cache.Clear();
        Assert.Equal(0, cache.CurrentBytes);
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void Default_budget_is_384_megabytes()
    {
        Assert.Equal(384L * 1024 * 1024, new TileCache<byte[]>().MaxBytes);
    }

    [Fact]
    public async Task Parallel_access_keeps_cache_consistent()
    {
        const long budget = 64 * 1024;
        var cache = new TileCache<byte[]>(budget);

        var workers = Enumerable.Range(0, 8).Select(w => Task.Run(() =>
        {
            var rnd = new Random(w);
            for (var i = 0; i < 20_000; i++)
            {
                var key = new TileKey(new PageRef(0, rnd.Next(4)), rnd.Next(20), rnd.Next(20), 100);
                switch (rnd.Next(4))
                {
                    case 0:
                        cache.Remove(key);
                        break;
                    case 1:
                        cache.TryPeek(key, out _);
                        break;
                    default:
                        if (!cache.TryGet(key, out _))
                        {
                            var size = rnd.Next(256, 4096);
                            cache.Add(key, new byte[1], size);
                        }

                        break;
                }

                Assert.True(cache.CurrentBytes <= budget);
            }
        })).ToArray();

        await Task.WhenAll(workers);

        Assert.True(cache.CurrentBytes <= budget);
        Assert.Equal(cache.Count, cache.GetKeysByRecency().Distinct().Count());
    }
}
