using System.Diagnostics;
using PdfViewer.Core;
using PdfViewer.Core.Layout;

namespace PdfViewer.Tests;

public class DocumentLayoutTests
{
    private static readonly SizeD A4 = new(595, 842);
    private static readonly SizeD A4Landscape = new(842, 595);

    private static SizeD[] Pages(int count, SizeD size) => Enumerable.Repeat(size, count).ToArray();

    [Fact]
    public void Empty_document_has_only_margins()
    {
        var layout = new DocumentLayout(Array.Empty<SizeD>(), 1, pageGap: 10, margin: 5);

        Assert.Equal(0, layout.PageCount);
        Assert.Equal(10, layout.TotalHeight);
        Assert.Equal(-1, layout.GetPageIndexAt(100));
        Assert.Equal((0, -1), layout.GetPagesInRange(0, 100));
    }

    [Fact]
    public void Pages_are_stacked_with_gap_and_scaled_by_zoom()
    {
        var layout = new DocumentLayout(Pages(3, A4), zoom: 2, pageGap: 10, margin: 20);
        var scale = 2 * DocumentLayout.DipsPerPoint;
        var h = 842 * scale;

        Assert.Equal(20, layout.GetPageRect(0).Top, 6);
        Assert.Equal(20 + h + 10, layout.GetPageRect(1).Top, 6);
        Assert.Equal(20 + (2 * (h + 10)), layout.GetPageRect(2).Top, 6);
        Assert.Equal(20 + (3 * h) + (2 * 10) + 20, layout.TotalHeight, 6);
        Assert.Equal((595 * scale) + 40, layout.TotalWidth, 6);
        Assert.Equal(595 * scale, layout.GetPageRect(1).Width, 6);
    }

    [Fact]
    public void Mixed_page_sizes_are_centered_horizontally()
    {
        var layout = new DocumentLayout(new[] { A4, A4Landscape, new SizeD(200, 300) }, 1, 10, 10);

        foreach (var page in Enumerable.Range(0, 3))
        {
            var r = layout.GetPageRect(page);
            Assert.Equal(layout.TotalWidth / 2, r.Center.X, 6);
        }

        Assert.Equal((842 * DocumentLayout.DipsPerPoint) + 20, layout.TotalWidth, 6);
    }

    [Fact]
    public void GetPageIndexAt_assigns_gap_to_the_page_above_and_clamps()
    {
        var layout = new DocumentLayout(Pages(3, new SizeD(72, 72)), 1, pageGap: 10, margin: 0);
        // Each page is 96 DIPs high, pages start at 0, 106, 212.

        Assert.Equal(0, layout.GetPageIndexAt(-50));
        Assert.Equal(0, layout.GetPageIndexAt(0));
        Assert.Equal(0, layout.GetPageIndexAt(100)); // gap
        Assert.Equal(1, layout.GetPageIndexAt(106));
        Assert.Equal(2, layout.GetPageIndexAt(250));
        Assert.Equal(2, layout.GetPageIndexAt(10_000));
    }

    [Fact]
    public void GetPagesInRange_excludes_pages_only_touched_by_gap()
    {
        var layout = new DocumentLayout(Pages(5, new SizeD(72, 72)), 1, pageGap: 10, margin: 0);

        Assert.Equal((0, 0), layout.GetPagesInRange(0, 50));
        Assert.Equal((1, 1), layout.GetPagesInRange(97, 150)); // starts in gap under page 0
        Assert.Equal((0, 2), layout.GetPagesInRange(50, 220));
        Assert.Equal((0, -1), layout.GetPagesInRange(97, 105)); // entirely in a gap
        Assert.Equal((4, 4), layout.GetPagesInRange(450, 9999));
    }

    [Fact]
    public void Coordinate_conversion_roundtrips()
    {
        var layout = new DocumentLayout(new[] { A4, A4Landscape }, 1.5, 10, 10);
        var pagePoint = new PointD(100, 200);

        var layoutPoint = layout.ToLayoutPoint(1, pagePoint);
        var back = layout.ToPagePoint(1, layoutPoint);

        Assert.Equal(pagePoint.X, back.X, 9);
        Assert.Equal(pagePoint.Y, back.Y, 9);
        Assert.Equal(1, layout.HitTestPage(layoutPoint));
    }

    [Fact]
    public void HitTestPage_returns_minus_one_outside_pages()
    {
        var layout = new DocumentLayout(Pages(2, A4), 1, 10, 10);
        var r = layout.GetPageRect(0);

        Assert.Equal(-1, layout.HitTestPage(new PointD(r.Left - 1, r.Top + 10)));
        Assert.Equal(-1, layout.HitTestPage(new PointD(r.Center.X, r.Bottom + 5)));
        Assert.Equal(0, layout.HitTestPage(r.Center));
    }

    [Fact]
    public void Large_documents_are_built_and_queried_quickly()
    {
        var sizes = Enumerable.Range(0, 5000).Select(i => i % 3 == 0 ? A4Landscape : A4).ToArray();

        // The best of several runs counts: a busy machine or CI runner can take the processor away from one (decision 137).
        var layout = new DocumentLayout(sizes, 1.25);
        var best = long.MaxValue;
        for (var run = 0; run < 5 && best >= 1000; run++)
        {
            var sw = Stopwatch.StartNew();
            layout = new DocumentLayout(sizes, 1.25);
            var sum = 0;
            for (var i = 0; i < 100_000; i++)
            {
                var y = i * layout.TotalHeight / 100_000;
                var (first, last) = layout.GetPagesInRange(y, y + 900);
                sum += last - first;
            }

            best = Math.Min(best, sw.ElapsedMilliseconds);
            Assert.True(sum > 0);
        }

        Assert.True(best < 1000, $"took {best} ms");

        // Every page is found by its own center.
        for (var p = 0; p < sizes.Length; p++)
        {
            Assert.Equal(p, layout.GetPageIndexAt(layout.GetPageRect(p).Center.Y));
        }
    }
}
