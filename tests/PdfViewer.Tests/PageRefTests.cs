using PdfViewer.Core;
using PdfViewer.Core.Caching;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Tests;

public class PageRefTests
{
    [Theory]
    [InlineData(0, 90, 90)]
    [InlineData(270, 90, 0)]
    [InlineData(0, -90, 270)]
    [InlineData(180, -270, 270)]
    [InlineData(90, 720, 90)]
    public void Rotation_is_normalized(int start, int delta, int expected) =>
        Assert.Equal(expected, new PageRef(1, 2, start).Rotated(delta).Rotation);

    [Fact]
    public void Rotation_swaps_display_size_for_quarter_turns()
    {
        var size = new SizeD(595, 842);

        Assert.Equal(size, new PageRef(1, 0).Apply(size));
        Assert.Equal(new SizeD(842, 595), new PageRef(1, 0, 90).Apply(size));
        Assert.Equal(size, new PageRef(1, 0, 180).Apply(size));
        Assert.Equal(new SizeD(842, 595), new PageRef(1, 0, 270).Apply(size));
        Assert.Equal(3, new PageRef(1, 0, 270).QuarterTurns);
    }

    [Fact]
    public void Cached_tiles_do_not_depend_on_the_displayed_position()
    {
        // The same source page at another position in the list finds its tile; a rotation does not.
        var cache = new TileCache<string>(1000);
        var page = new PageRef(SourceId: 3, SourcePageIndex: 7);
        cache.Add(new TileKey(page, 0, 0, 100), "tile", 10);

        var reordered = new PageListModel();
        reordered.Reset(new[] { new PageRef(3, 1), page, new PageRef(3, 0) });

        Assert.True(cache.Contains(new TileKey(reordered[1], 0, 0, 100)));
        Assert.False(cache.Contains(new TileKey(reordered[1].Rotated(90), 0, 0, 100)));
        Assert.Equal(1, cache.RemoveSource(3));
    }

    [Fact]
    public void Page_list_reset_raises_changed_with_an_immutable_snapshot()
    {
        var model = new PageListModel();
        var raised = 0;
        model.Changed += (_, _) => raised++;
        model.Reset(new[] { new PageRef(1, 0), new PageRef(1, 1) });
        var snapshot = model.Pages;

        model.Reset(new[] { new PageRef(2, 0) });

        Assert.Equal(2, raised);
        Assert.Equal(2, snapshot.Count);
        Assert.Equal(1, model.Count);
    }
}
