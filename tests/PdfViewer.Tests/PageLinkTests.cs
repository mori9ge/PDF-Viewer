using System.Collections.Concurrent;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Links;

namespace PdfViewer.Tests;

/// <summary>
/// J4.1/J4.8: links of a page (hit test in page coordinates, through the central page transform at every rotation and
/// with a CropBox offset) and the lazy, source-page keyed link cache.
/// </summary>
public class PageLinkTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static PageLink Uri(RectD rect, string target, PageLinkOrigin origin = PageLinkOrigin.Annotation) =>
        new(PageLinkKind.Uri, new[] { rect }, target, null, origin);

    // ---------------------------------------------------------------- PageLink / PageLinks

    [Fact]
    public void Bounds_is_the_union_of_all_rectangles()
    {
        var link = new PageLink(PageLinkKind.Uri, new[] { new RectD(10, 10, 50, 10), new RectD(5, 22, 20, 10) }, "https://a.example", null, PageLinkOrigin.Text);
        Assert.Equal(RectD.FromLtrb(5, 10, 60, 32), link.Bounds);
        Assert.True(link.Contains(new PointD(55, 15)));
        Assert.True(link.Contains(new PointD(10, 30)));
        Assert.False(link.Contains(new PointD(55, 30)), "the gap between the two line rectangles is not part of the link");
        Assert.False(link.Contains(new PointD(24, 33)));
        Assert.True(link.Contains(new PointD(24, 33), tolerance: 1.5));
    }

    [Fact]
    public void Hit_test_misses_outside_and_finds_inside()
    {
        var links = new PageLinks(new[] { Uri(new RectD(100, 100, 80, 12), "http://a.example") });
        Assert.NotNull(links.HitTest(new PointD(100, 100)));
        Assert.NotNull(links.HitTest(new PointD(180, 112)));
        Assert.Null(links.HitTest(new PointD(99.5, 105)));
        Assert.Null(links.HitTest(new PointD(150, 112.6)));
        Assert.NotNull(links.HitTest(new PointD(150, 112.6), tolerance: 1));
        Assert.Null(PageLinks.Empty.HitTest(new PointD(150, 105)));
    }

    [Fact]
    public void Topmost_annotation_wins_and_annotations_win_over_text_urls()
    {
        var area = new RectD(0, 0, 100, 20);
        var text = Uri(area, "https://text.example", PageLinkOrigin.Text);
        var lower = Uri(area, "https://lower.example");
        var upper = Uri(new RectD(50, 0, 100, 20), "https://upper.example");
        var links = new PageLinks(new[] { lower, upper, text });

        Assert.Same(upper, links.HitTest(new PointD(60, 10)));
        Assert.Same(lower, links.HitTest(new PointD(20, 10)));
        Assert.Same(text, new PageLinks(new[] { text }).HitTest(new PointD(20, 10)));
    }

    /// <summary>A link in page coordinates is hit at the view point the page transform maps it to, at every rotation and zoom.</summary>
    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(90, 1.0)]
    [InlineData(180, 1.0)]
    [InlineData(270, 1.0)]
    [InlineData(0, 2.5)]
    [InlineData(90, 0.5)]
    [InlineData(180, 4.0)]
    [InlineData(270, 1.5)]
    public void Hit_test_through_the_page_transform_at_every_rotation(int rotation, double scale)
    {
        var pageBox = new RectD(0, 0, 595, 842);
        var transform = new PageTransform(pageBox, rotation, scale, new PointD(40, 1200));
        var linkRect = new RectD(72, 90, 228, 17);
        var links = new PageLinks(new[] { Uri(linkRect, "http://example.com/") });

        // Center and a point just inside every corner hit; a point just outside each edge misses.
        var center = transform.ToView(linkRect.Center);
        Assert.NotNull(links.HitTest(transform, center));
        foreach (var corner in new[] { new PointD(72.2, 90.2), new PointD(299.8, 90.2), new PointD(72.2, 106.8), new PointD(299.8, 106.8) })
        {
            Assert.NotNull(links.HitTest(transform, transform.ToView(corner)));
        }

        foreach (var outside in new[] { new PointD(71, 98), new PointD(301, 98), new PointD(186, 89), new PointD(186, 108) })
        {
            Assert.Null(links.HitTest(transform, transform.ToView(outside)));
        }

        // The view rectangle of the link is rotated with the page (width and height swap at 90 and 270 degrees).
        var view = transform.ToView(linkRect);
        Assert.Equal(rotation is 90 or 270 ? 17 * scale : 228 * scale, view.Width, 6);
    }

    /// <summary>
    /// CropBox: page coordinates start at the CropBox (PDFium delivers them that way), so a link keeps its place
    /// relative to the visible area; a page box with an offset is honored by the transform as well.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Hit_test_with_a_crop_box_offset(int rotation)
    {
        var cropBox = new RectD(20, 20, 555, 802);
        var transform = new PageTransform(cropBox, rotation, 1.25, new PointD(12, 12));
        var linkRect = new RectD(52, 680, 228, 20);
        var links = new PageLinks(new[] { Uri(linkRect, "https://example.com/rotated") });

        Assert.NotNull(links.HitTest(transform, transform.ToView(linkRect.Center)));
        Assert.Null(links.HitTest(transform, transform.ToView(new PointD(linkRect.Left - 1, linkRect.Center.Y))));

        // A view point outside the page box never hits, even if a (damaged) link lies outside the visible page.
        var outsideLinks = new PageLinks(new[] { Uri(new RectD(0, 0, 10, 10), "https://hidden.example") });
        Assert.Null(outsideLinks.HitTest(transform, transform.ToView(new PointD(5, 5))));
    }

    [Fact]
    public void Tolerance_in_view_units_is_converted_with_the_zoom()
    {
        var transform = new PageTransform(new RectD(0, 0, 600, 800), 0, 4, default);
        var links = new PageLinks(new[] { Uri(new RectD(100, 100, 50, 10), "https://a.example") });

        // 2 DIP outside at 400 % = 0.5 pt outside: hit with 2 DIP tolerance, miss without.
        var p = new PointD((150 * 4) + 2, 105 * 4);
        Assert.Null(links.HitTest(transform, p));
        Assert.NotNull(links.HitTest(transform, p, toleranceView: 2.5));
    }

    // ---------------------------------------------------------------- PageLinkCache

    private sealed class FakeLinkProvider : IPageLinkProvider
    {
        public ConcurrentDictionary<PageRef, int> Calls { get; } = new();
        public ConcurrentBag<int> Threads { get; } = new();
        public ManualResetEventSlim Gate { get; } = new(true);
        public PageRef? FailPage { get; set; }

        public IReadOnlyList<PageLink> GetPageLinks(PageRef page, CancellationToken cancellationToken)
        {
            Threads.Add(Environment.CurrentManagedThreadId);
            Calls.AddOrUpdate(page, 1, (_, n) => n + 1);
            Gate.Wait(cancellationToken);
            if (page == FailPage)
            {
                throw new InvalidOperationException("broken page");
            }

            return page.SourcePageIndex == 9
                ? Array.Empty<PageLink>()
                : new[] { Uri(new RectD(0, 0, 10, 10), $"https://s{page.SourceId}p{page.SourcePageIndex}.example") };
        }

        public LinkJump? ResolveDestination(PageRef page, LinkDestination destination, CancellationToken cancellationToken) =>
            new LinkJump(destination.PageIndex, destination.UserX, destination.UserY);
    }

    [Fact]
    public async Task Links_are_loaded_lazily_in_the_background_and_cached()
    {
        var provider = new FakeLinkProvider();
        using var cache = new PageLinkCache(provider);
        Assert.False(cache.TryGet(new PageRef(1, 0), out _));
        Assert.Empty(provider.Calls);

        var links = await cache.GetAsync(new PageRef(1, 0)).WaitAsync(Timeout);
        var again = await cache.GetAsync(new PageRef(1, 0)).WaitAsync(Timeout);

        Assert.Same(links, again);
        Assert.Equal("https://s1p0.example", links.Items[0].Target);
        Assert.Equal(1, provider.Calls[new PageRef(1, 0)]);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, provider.Threads);
        Assert.True(cache.TryGet(new PageRef(1, 0), out var cached));
        Assert.Same(links, cached);
        Assert.Equal(1, cache.LoadCount);
    }

    [Fact]
    public async Task The_key_is_the_source_page_so_rotation_and_order_do_not_matter_but_the_source_does()
    {
        var provider = new FakeLinkProvider();
        using var cache = new PageLinkCache(provider);
        var links = await cache.GetAsync(new PageRef(3, 5)).WaitAsync(Timeout);

        // Rotated, or shown at another position: the same entry (links are in page coordinates).
        Assert.True(cache.TryGet(new PageRef(3, 5, 90), out var rotated));
        Assert.Same(links, rotated);
        Assert.Same(links, await cache.GetAsync(new PageRef(3, 5, 270)).WaitAsync(Timeout));
        Assert.Single(provider.Calls);

        // Same page index of another source (another tab or an inserted document): a different entry.
        Assert.False(cache.TryGet(new PageRef(4, 5), out _));
        var other = await cache.GetAsync(new PageRef(4, 5)).WaitAsync(Timeout);
        Assert.Equal("https://s4p5.example", other.Items[0].Target);
        Assert.Equal(PageLinkCache.Key(new PageRef(3, 5, 180)), new PageRef(3, 5));
    }

    [Fact]
    public async Task The_cache_is_small_and_evicts_least_recently_used_pages()
    {
        var provider = new FakeLinkProvider();
        using var cache = new PageLinkCache(provider, maxPages: 3);
        for (var i = 0; i < 5; i++)
        {
            await cache.GetAsync(new PageRef(1, i)).WaitAsync(Timeout);
        }

        Assert.Equal(3, cache.Count);
        Assert.False(cache.TryGet(new PageRef(1, 0), out _));
        Assert.True(cache.TryGet(new PageRef(1, 4), out _));
    }

    [Fact]
    public async Task Pages_without_links_share_the_empty_instance_and_broken_pages_count_as_empty()
    {
        var provider = new FakeLinkProvider { FailPage = new PageRef(1, 2) };
        using var cache = new PageLinkCache(provider);
        Assert.Same(PageLinks.Empty, await cache.GetAsync(new PageRef(1, 9)).WaitAsync(Timeout));
        Assert.Same(PageLinks.Empty, await cache.GetAsync(new PageRef(1, 2)).WaitAsync(Timeout));
        Assert.True(cache.TryGet(new PageRef(1, 2), out _)); // no retry on every mouse move
    }

    [Fact]
    public async Task Request_loads_once_and_raises_Loaded()
    {
        var provider = new FakeLinkProvider();
        provider.Gate.Reset();
        using var cache = new PageLinkCache(provider);
        var loaded = new TaskCompletionSource<PageRef>(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Loaded += (page, _) => loaded.TrySetResult(page);

        cache.Request(new PageRef(2, 1));
        cache.Request(new PageRef(2, 1, 90));
        cache.Request(new PageRef(2, 1));
        provider.Gate.Set();

        Assert.Equal(new PageRef(2, 1), await loaded.Task.WaitAsync(Timeout));
        Assert.Equal(1, provider.Calls[new PageRef(2, 1)]);
    }

    [Fact]
    public async Task RemoveSource_drops_only_that_source()
    {
        var provider = new FakeLinkProvider();
        using var cache = new PageLinkCache(provider);
        await cache.GetAsync(new PageRef(1, 0)).WaitAsync(Timeout);
        await cache.GetAsync(new PageRef(1, 1)).WaitAsync(Timeout);
        await cache.GetAsync(new PageRef(2, 0)).WaitAsync(Timeout);

        Assert.Equal(2, cache.RemoveSource(1));
        Assert.False(cache.TryGet(new PageRef(1, 0), out _));
        Assert.True(cache.TryGet(new PageRef(2, 0), out _));
    }

    [Fact]
    public async Task CancelLoads_and_Dispose_cancel_awaited_loads()
    {
        var provider = new FakeLinkProvider();
        provider.Gate.Reset();
        var cache = new PageLinkCache(provider);
        var pending = cache.GetAsync(new PageRef(1, 0));
        cache.CancelLoads();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(Timeout));

        var second = cache.GetAsync(new PageRef(1, 1));
        cache.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second.WaitAsync(Timeout));
        provider.Gate.Set();
        Assert.Equal(0, cache.Count);
        Assert.Throws<ObjectDisposedException>(() => { _ = cache.GetAsync(new PageRef(1, 3)); });
        cache.Request(new PageRef(1, 4)); // ignored after disposal
    }
}
