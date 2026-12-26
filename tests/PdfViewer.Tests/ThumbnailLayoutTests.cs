using PdfViewer.Core;
using PdfViewer.Core.Layout;

namespace PdfViewer.Tests;

public class ThumbnailLayoutTests
{
    private static readonly SizeD A4 = new(595, 842);
    private static readonly SizeD A4Landscape = new(842, 595);

    [Fact]
    public void Cell_height_follows_the_aspect_ratio()
    {
        var layout = new ThumbnailLayout(new[] { A4, A4Landscape, new SizeD(100, 1000) }, 144);

        Assert.Equal(144, layout.GetImageRect(0).Width, 6);
        Assert.Equal(144 * 842 / 595.0, layout.GetImageRect(0).Height, 6);
        Assert.Equal(144 * 595 / 842.0, layout.GetImageRect(1).Height, 6);

        // Very tall page: limited to MaxAspect, narrower image.
        Assert.Equal(144 * ThumbnailLayout.MaxAspect, layout.GetImageRect(2).Height, 6);
        Assert.True(layout.GetImageRect(2).Width < 144);
    }

    [Fact]
    public void Cells_are_contiguous_and_every_y_maps_to_one_cell()
    {
        var sizes = Enumerable.Range(0, 50).Select(i => i % 3 == 0 ? A4Landscape : A4).ToArray();
        var layout = new ThumbnailLayout(sizes, 96);

        for (var i = 1; i < sizes.Length; i++)
        {
            Assert.Equal(layout.GetCellRect(i - 1).Bottom, layout.GetCellRect(i).Top, 6);
        }

        for (var i = 0; i < sizes.Length; i++)
        {
            var cell = layout.GetCellRect(i);
            Assert.Equal(i, layout.GetPageAt(cell.Top + 0.01));
            Assert.Equal(i, layout.GetPageAt(cell.Bottom - 0.01));
            Assert.Equal(i, layout.HitTest(new PointD(10, cell.Center.Y)));
        }

        Assert.True(layout.TotalHeight >= layout.GetCellRect(sizes.Length - 1).Bottom);
    }

    [Fact]
    public void Range_query_returns_visible_cells_only()
    {
        var layout = new ThumbnailLayout(Enumerable.Repeat(A4, 500).ToArray(), 144);
        var top = layout.GetCellRect(100).Top + 5;

        var (first, last) = layout.GetPagesInRange(top, top + 600);

        Assert.Equal(100, first);
        Assert.InRange(last - first, 2, 4);
        Assert.Equal((0, -1), new ThumbnailLayout(Array.Empty<SizeD>(), 144).GetPagesInRange(0, 100));
    }

    [Fact]
    public void Insertion_index_uses_the_middle_of_the_image()
    {
        var layout = new ThumbnailLayout(Enumerable.Repeat(A4, 5).ToArray(), 100);
        var image = layout.GetImageRect(2);

        Assert.Equal(2, layout.GetInsertionIndex(image.Top + 1));
        Assert.Equal(3, layout.GetInsertionIndex(image.Bottom - 1));
        Assert.Equal(0, layout.GetInsertionIndex(-100));
        Assert.Equal(5, layout.GetInsertionIndex(layout.TotalHeight + 100));
        Assert.Equal(layout.GetCellRect(2).Top, layout.GetInsertionMarkerY(2), 6);
        Assert.Equal(layout.GetCellRect(4).Bottom, layout.GetInsertionMarkerY(5), 6);
    }

    [Theory]
    [InlineData(144, 400, 144)] // room enough: the chosen size, never larger
    [InlineData(144, 168, 144)] // exactly enough
    [InlineData(144, 167.9, 143)]
    [InlineData(144, 100, 76)]
    [InlineData(200, 65, 41)] // narrowest sidebar (80 DIP without the scroll bar)
    [InlineData(96, 65, 41)]
    [InlineData(144, 10, 16)] // never vanishes
    [InlineData(144, 0, 144)] // not laid out yet
    [InlineData(144, -15, 144)]
    [InlineData(144, double.NaN, 144)]
    [InlineData(144, double.PositiveInfinity, 144)]
    public void Width_follows_the_sidebar_up_to_the_chosen_size(double preferred, double available, double expected) =>
        Assert.Equal(expected, ThumbnailLayout.FitWidth(preferred, available), 6);

    [Fact]
    public void Every_width_shows_whole_undistorted_thumbnails_with_their_labels()
    {
        var sizes = new[] { A4, A4Landscape, new SizeD(100, 1000), new SizeD(1000, 100), A4 };
        foreach (var preferred in new[] { 96.0, 144, 200 })
        {
            for (var available = 65.0; available <= 505; available += 0.5)
            {
                var layout = new ThumbnailLayout(sizes, ThumbnailLayout.FitWidth(preferred, available));
                Assert.True(layout.TotalWidth <= available, $"cut off at {available}");
                for (var i = 0; i < sizes.Length; i++)
                {
                    var image = layout.GetImageRect(i);
                    Assert.Equal(sizes[i].Height / sizes[i].Width, image.Height / image.Width, 6);
                    Assert.Equal(image.Bottom, layout.GetLabelRect(i).Top, 6);
                    Assert.True(i == 0 || image.Top >= layout.GetLabelRect(i - 1).Bottom);
                }
            }
        }
    }

    [Fact]
    public void The_place_at_the_top_is_found_again_in_a_layout_of_another_width()
    {
        var sizes = Enumerable.Range(0, 200).Select(i => i % 3 == 0 ? A4Landscape : A4).ToArray();
        var wide = new ThumbnailLayout(sizes, 144);
        var narrow = new ThumbnailLayout(sizes, 41);
        var offset = wide.GetCellRect(120).Top + (wide.GetCellRect(120).Height / 4);

        var there = narrow.GetOffset(wide.GetAnchor(offset));

        Assert.Equal(120, narrow.GetPageAt(there));
        Assert.Equal(offset, wide.GetOffset(narrow.GetAnchor(there)), 6);
        Assert.Equal(0, narrow.GetOffset(wide.GetAnchor(0)));

        // Fewer pages than before, or none.
        Assert.Equal(new ThumbnailLayout(new[] { A4 }, 96).GetCellRect(0).Top + 1, new ThumbnailLayout(new[] { A4 }, 96).GetOffset(new ThumbnailAnchor(7, 1 / new ThumbnailLayout(new[] { A4 }, 96).GetCellRect(0).Height)), 6);
        Assert.Equal(0, new ThumbnailLayout(Array.Empty<SizeD>(), 96).GetOffset(new ThumbnailAnchor(7, 0.5)));
        Assert.Equal(default, new ThumbnailLayout(Array.Empty<SizeD>(), 96).GetAnchor(50));
    }
}
