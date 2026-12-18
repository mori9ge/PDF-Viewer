using PdfViewer.Core;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>
/// Phase J5.5.3: the scroll position in page coordinates (<see cref="ViewAnchoring"/>): a tab moved into a window of
/// another size or scaling shows the same document point at the top center; the same size keeps the exact offsets.
/// </summary>
public class ViewAnchoringTests
{
    private static readonly SizeD A4 = new(595, 842);
    private static readonly SizeD Landscape = new(842, 595);

    private static DocumentLayout Layout(double zoom, params SizeD[] pages) =>
        new(pages.Length == 0 ? Enumerable.Repeat(A4, 10).ToList() : pages, zoom);

    private static PointD TopCenterPagePoint(DocumentLayout layout, PointD offset, SizeD viewport, out int page)
    {
        var point = ViewAnchoring.TopCenter(layout, offset.X, offset.Y, viewport);
        page = layout.GetPageIndexAt(point.Y);
        return layout.ToPagePoint(page, point);
    }

    [Fact]
    public void The_same_viewport_restores_the_exact_offsets()
    {
        var layout = Layout(1.5);
        var viewport = new SizeD(800, 600);
        var view = ViewAnchoring.Capture(layout, 123.4, 4567.8, viewport, 3);

        Assert.Equal(new PointD(123.4, 4567.8), ViewAnchoring.Restore(view, layout, viewport));
        Assert.Equal(new PointD(123.4, 4567.8), ViewAnchoring.Restore(view, layout, new SizeD(800.3, 599.8))); // layout rounding
    }

    [Theory]
    [InlineData(600, 900)] // wider window
    [InlineData(1400, 500)] // narrower window
    [InlineData(1000, 400)] // another monitor scaling: the same window has another size in DIP
    public void Another_viewport_shows_the_same_page_point_at_the_top_center(double fromWidth, double toWidth)
    {
        var layout = Layout(2.0); // 595 pt at 200 % ≈ 1587 DIP: wider than every viewport here
        var from = new SizeD(fromWidth, 700);
        var to = new SizeD(toWidth, 900);
        var offset = new PointD(500, 5432);
        var before = TopCenterPagePoint(layout, offset, from, out var pageBefore);
        var view = ViewAnchoring.Capture(layout, offset.X, offset.Y, from, 4);

        var restored = ViewAnchoring.Restore(view, layout, to);
        var after = TopCenterPagePoint(layout, restored, to, out var pageAfter);

        Assert.Equal(pageBefore, pageAfter);
        Assert.Equal(before.X, after.X, 6);
        Assert.Equal(before.Y, after.Y, 6);
        Assert.Equal(new ViewAnchor(pageBefore, before), view.Anchor);
    }

    [Fact]
    public void A_point_the_new_viewport_cannot_center_is_clamped_to_the_scroll_range()
    {
        var layout = Layout(2.0);
        var view = ViewAnchoring.Capture(layout, 0, 3000, new SizeD(400, 700), 2); // the left edge of the pages

        var restored = ViewAnchoring.Restore(view, layout, new SizeD(1200, 700));

        Assert.Equal(0, restored.X); // would have to be negative
        Assert.Equal(3000, restored.Y, 6);
    }

    [Fact]
    public void A_document_narrower_than_the_new_viewport_is_centered()
    {
        var layout = Layout(1.0); // 595 pt ≈ 793 DIP plus margins
        var view = ViewAnchoring.Capture(layout, 200, 1000, new SizeD(500, 700), 1);

        var restored = ViewAnchoring.Restore(view, layout, new SizeD(1600, 700));

        Assert.Equal(0, restored.X); // centered: no horizontal offset
        Assert.Equal(1000, restored.Y, 6);
    }

    [Fact]
    public void Rotated_and_landscape_pages_keep_their_point()
    {
        var layout = new DocumentLayout(new[] { A4, Landscape, A4, A4 }, 1.75, rotations: new[] { 0, 90, 0, 270 });
        var from = new SizeD(700, 800);
        var offset = new PointD(350, layout.GetPageRect(3).Top + 120);
        var before = TopCenterPagePoint(layout, offset, from, out var page);
        var view = ViewAnchoring.Capture(layout, offset.X, offset.Y, from, page);

        var after = TopCenterPagePoint(layout, ViewAnchoring.Restore(view, layout, new SizeD(1000, 600)), new SizeD(1000, 600), out var pageAfter);

        Assert.Equal(3, page);
        Assert.Equal(3, pageAfter);
        Assert.Equal(before.X, after.X, 6);
        Assert.Equal(before.Y, after.Y, 6);
    }

    [Fact]
    public void States_without_anchor_or_viewport_use_their_offsets()
    {
        var layout = Layout(1.0);
        var old = new ViewState(1.0, 40, 900, 1); // captured before J5.5: no anchor
        var empty = ViewAnchoring.Capture(layout, 40, 900, default, 1); // never laid out

        Assert.Equal(new PointD(40, 900), ViewAnchoring.Restore(old, layout, new SizeD(1000, 700)));
        Assert.Null(empty.Anchor);
        Assert.Equal(new PointD(40, 900), ViewAnchoring.Restore(empty, layout, new SizeD(1000, 700)));
        Assert.Equal(new PointD(40, 900), ViewAnchoring.Restore(view: ViewAnchoring.Capture(layout, 40, 900, new SizeD(500, 700), 1), layout, default));
    }

    [Fact]
    public void A_page_that_no_longer_exists_falls_back_to_the_offsets()
    {
        var view = ViewAnchoring.Capture(Layout(1.0), 0, 9000, new SizeD(800, 600), 8);

        Assert.Equal(new PointD(0, 9000), ViewAnchoring.Restore(view, Layout(1.0, A4, A4), new SizeD(1000, 600)));
    }
}
