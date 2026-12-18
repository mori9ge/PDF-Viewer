using PdfViewer.Core;
using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class NUpLayoutTests
{
    private static readonly RectD Area = new(10, 20, 600, 400);

    [Theory]
    [InlineData(1, false, 1, 1)]
    [InlineData(2, false, 1, 2)]
    [InlineData(2, true, 2, 1)]
    [InlineData(4, false, 2, 2)]
    [InlineData(6, false, 2, 3)]
    [InlineData(6, true, 3, 2)]
    [InlineData(9, true, 3, 3)]
    [InlineData(5, false, 1, 1)] // unsupported: 1
    public void Grid(int n, bool landscape, int columns, int rows) => Assert.Equal((columns, rows), NUpLayout.Grid(n, landscape));

    [Fact]
    public void Left_to_right_fills_rows_first()
    {
        var cells = NUpLayout.Cells(4, Area, landscape: true, new NUpOptions(NUpOrder.LeftToRight, GapPoints: 0));

        Assert.Equal(new RectD(10, 20, 300, 200), cells[0]);
        Assert.Equal(new RectD(310, 20, 300, 200), cells[1]);
        Assert.Equal(new RectD(10, 220, 300, 200), cells[2]);
    }

    [Fact]
    public void Top_to_bottom_fills_columns_first()
    {
        var cells = NUpLayout.Cells(4, Area, landscape: true, new NUpOptions(NUpOrder.TopToBottom, GapPoints: 0));

        Assert.Equal(new RectD(10, 220, 300, 200), cells[1]);
        Assert.Equal(new RectD(310, 20, 300, 200), cells[2]);
    }

    [Fact]
    public void Gap_separates_cells_and_cells_stay_in_the_area()
    {
        var cells = NUpLayout.Cells(9, Area, landscape: true, new NUpOptions(GapPoints: 12));

        Assert.Equal(9, cells.Count);
        Assert.Equal(12, cells[1].Left - cells[0].Right, 6);
        Assert.All(cells, c => Assert.True(c.Left >= Area.Left - 1e-9 && c.Right <= Area.Right + 1e-9 && c.Top >= Area.Top - 1e-9 && c.Bottom <= Area.Bottom + 1e-9));
    }

    [Fact]
    public void Huge_gap_is_limited()
    {
        var cells = NUpLayout.Cells(9, Area, landscape: true, new NUpOptions(GapPoints: 10_000));

        Assert.All(cells, c => Assert.True(c.Width > 0 && c.Height > 0));
    }

    [Theory]
    [InlineData(2, false, true)] // portrait pages side by side on landscape paper
    [InlineData(2, true, false)]
    [InlineData(4, false, false)]
    [InlineData(6, false, true)]
    [InlineData(9, true, true)]
    public void Automatic_paper_orientation(int n, bool pageLandscape, bool expected)
    {
        var page = pageLandscape ? new SizeD(842, 595) : new SizeD(595, 842);

        Assert.Equal(expected, NUpLayout.UseLandscape(n, page, new PrintLayoutOptions()));
    }

    [Fact]
    public void Fixed_orientation_wins() =>
        Assert.False(NUpLayout.UseLandscape(2, new SizeD(595, 842), new PrintLayoutOptions(Orientation: PrintOrientation.Portrait)));
}
