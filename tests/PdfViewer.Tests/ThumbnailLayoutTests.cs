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
}
