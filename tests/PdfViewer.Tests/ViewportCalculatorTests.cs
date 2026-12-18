using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;

namespace PdfViewer.Tests;

public class ViewportCalculatorTests
{
    private static PageRef Page(int i) => new(0, i);

    private static readonly SizeD A4 = new(595, 842);
    private static readonly SizeD A4Landscape = new(842, 595);

    [Theory]
    [InlineData(0.1, 25)]
    [InlineData(0.25, 25)]
    [InlineData(0.26, 50)]
    [InlineData(1.0, 100)]
    [InlineData(1.1, 150)]
    [InlineData(3.5, 400)]
    [InlineData(8.0, 800)]
    [InlineData(20.0, 800)]
    public void Quantize_picks_next_higher_level(double zoom, int expected)
    {
        Assert.Equal(expected, ZoomLevels.Quantize(zoom));
    }

    [Fact]
    public void Zoom_steps_move_between_levels()
    {
        Assert.Equal(1.5, ZoomLevels.Step(1.0, +1));
        Assert.Equal(0.75, ZoomLevels.Step(1.0, -1));
        Assert.Equal(1.0, ZoomLevels.Step(1.2, -1));
        Assert.Equal(ZoomLevels.MaxZoom, ZoomLevels.Step(8.0, +1));
    }

    [Fact]
    public void Tile_grid_covers_page_exactly()
    {
        var grid = new TileGrid(100, 1.0, 256);
        var (w, h) = grid.GetPagePixelSize(A4);
        var (cols, rows) = grid.GetGridSize(A4);

        Assert.Equal(794, w); // 595 * 4/3 = 793.33
        Assert.Equal(1123, h);
        Assert.Equal(4, cols);
        Assert.Equal(5, rows);

        var last = grid.GetTile(Page(0), cols - 1, rows - 1, A4);
        Assert.Equal(794 - (3 * 256), last.PixelWidth);
        Assert.Equal(1123 - (4 * 256), last.PixelHeight);
        Assert.Equal(w / grid.RenderScale, last.SourceRect.Right, 6);
    }

    [Fact]
    public void Tile_size_follows_dpi_within_bounds()
    {
        Assert.Equal(256, TileGrid.TileSizeForDpi(1.0));
        Assert.Equal(384, TileGrid.TileSizeForDpi(1.5));
        Assert.Equal(512, TileGrid.TileSizeForDpi(2.0));
        Assert.Equal(512, TileGrid.TileSizeForDpi(3.0));
        Assert.Equal(256, TileGrid.TileSizeForDpi(0.5));
    }

    [Fact]
    public void Single_page_fully_visible_requests_all_its_tiles()
    {
        var layout = new DocumentLayout(new[] { A4 }, 1.0);
        var grid = new TileGrid(100, 1.0, 256);
        var viewport = new RectD(0, 0, layout.TotalWidth, layout.TotalHeight);

        var tiles = ViewportCalculator.Calculate(layout, viewport, grid, Page);

        Assert.Equal(20, tiles.Count);
        Assert.All(tiles, t => Assert.True(t.IsVisible));
        Assert.Equal(20, tiles.Select(t => t.Tile.Key).Distinct().Count());
    }

    [Fact]
    public void Visible_tiles_come_first_sorted_by_distance_to_center()
    {
        var layout = new DocumentLayout(Enumerable.Repeat(A4, 10).ToArray(), 1.0);
        var grid = new TileGrid(100, 1.0, 256);
        var page3 = layout.GetPageRect(3);
        var viewport = new RectD(0, page3.Top, layout.TotalWidth, 600);

        var tiles = ViewportCalculator.Calculate(layout, viewport, grid, Page, prefetchFactor: 1.0);

        var firstPrefetch = tiles.FindIndex(t => !t.IsVisible);
        Assert.True(firstPrefetch > 0);
        Assert.All(tiles.Skip(firstPrefetch), t => Assert.False(t.IsVisible));
        for (var i = 1; i < tiles.Count; i++)
        {
            Assert.True(tiles[i - 1].Priority <= tiles[i].Priority);
        }

        // The tile nearest the viewport center is first.
        Assert.True(tiles[0].LayoutRect.Contains(viewport.Center) || tiles[0].LayoutRect.DistanceTo(viewport.Center) < 1);
        // Prefetch margin reaches into page 2 above and page 4 below.
        Assert.Contains(tiles, t => t.Tile.Key.Page.SourcePageIndex == 2 && !t.IsVisible);
        Assert.Contains(tiles, t => t.Tile.Key.Page.SourcePageIndex == 4 && !t.IsVisible);
    }

    [Fact]
    public void Five_thousand_pages_only_touch_pages_near_the_viewport()
    {
        var sizes = Enumerable.Range(0, 5000).Select(i => i % 2 == 0 ? A4 : A4Landscape).ToArray();
        var layout = new DocumentLayout(sizes, 1.0);
        var grid = new TileGrid(100, 1.0, 256);
        var middle = layout.GetPageRect(2500);
        var viewport = new RectD(0, middle.Top, layout.TotalWidth, 800);

        var tiles = ViewportCalculator.Calculate(layout, viewport, grid, Page);
        var pages = tiles.Select(t => t.Tile.Key.Page.SourcePageIndex).Distinct().ToList();

        Assert.InRange(pages.Min(), 2498, 2500);
        Assert.InRange(pages.Max(), 2500, 2502);
        Assert.Contains(2500, pages);
    }

    [Fact]
    public void Zoom_change_changes_level_and_tile_count()
    {
        var sizes = new[] { A4 };
        var viewportSize = new SizeD(1000, 800);

        int CountVisible(double zoom)
        {
            var layout = new DocumentLayout(sizes, zoom);
            var grid = new TileGrid(ZoomLevels.Quantize(zoom), 1.0, 256);
            var page = layout.GetPageRect(0);
            var viewport = new RectD(page.X, page.Y, viewportSize.Width, viewportSize.Height);
            var tiles = ViewportCalculator.Calculate(layout, viewport, grid, Page, prefetchFactor: 0);
            Assert.All(tiles, t => Assert.Equal(grid.ZoomLevel, t.Tile.Key.ZoomLevel));
            return tiles.Count;
        }

        var at50 = CountVisible(0.5);
        var at200 = CountVisible(2.0);
        var at150 = CountVisible(1.3); // rendered at 150 %, displayed at 130 %

        Assert.True(at50 <= 6);
        Assert.True(at200 > at50);
        Assert.True(at150 > 0);
    }

    [Fact]
    public void Tile_layout_rects_scale_with_display_zoom_not_render_level()
    {
        var layout = new DocumentLayout(new[] { A4 }, 1.3);
        var grid = new TileGrid(150, 1.0, 256);
        var viewport = new RectD(0, 0, layout.TotalWidth, layout.TotalHeight);

        var tiles = ViewportCalculator.Calculate(layout, viewport, grid, Page);
        var union = tiles.Select(t => t.LayoutRect).Aggregate(RectD.Empty, (a, b) => a.Union(b));
        var page = layout.GetPageRect(0);

        Assert.Equal(page.Width, union.Width, 3);
        Assert.Equal(page.Height, union.Height, 3);
    }

    [Fact]
    public void Landscape_pages_get_wider_grids()
    {
        var grid = new TileGrid(100, 1.0, 256);

        var (pc, pr) = grid.GetGridSize(A4);
        var (lc, lr) = grid.GetGridSize(A4Landscape);

        Assert.Equal((pc, pr), (lr, lc));
        Assert.True(lc > lr);
    }

    [Fact]
    public void Horizontal_scroll_limits_columns()
    {
        var layout = new DocumentLayout(new[] { A4 }, 4.0);
        var grid = new TileGrid(400, 1.0, 256);
        var page = layout.GetPageRect(0);
        var viewport = new RectD(page.X, page.Y, 300, 300);

        var tiles = ViewportCalculator.Calculate(layout, viewport, grid, Page, prefetchFactor: 0);

        Assert.All(tiles, t => Assert.InRange(t.Tile.Key.Col, 0, 1));
        Assert.All(tiles, t => Assert.InRange(t.Tile.Key.Row, 0, 1));
    }

    [Fact]
    public void Empty_viewport_or_document_yields_nothing()
    {
        var grid = new TileGrid(100, 1.0, 256);

        Assert.Empty(ViewportCalculator.Calculate(new DocumentLayout(Array.Empty<SizeD>(), 1), new RectD(0, 0, 100, 100), grid, Page));
        Assert.Empty(ViewportCalculator.Calculate(new DocumentLayout(new[] { A4 }, 1), RectD.Empty, grid, Page));
    }
}
