using PdfViewer.Core;
using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class PrintLayoutCalculatorTests
{
    private const double Tolerance = 0.01;
    private static readonly SizeD A4 = new(595, 842);
    private static readonly SizeD A4Landscape = new(842, 595);
    private static readonly SizeD A5 = new(420, 595);
    private static readonly SizeD A0 = new(2384, 3370);

    /// <summary>A4 portrait with a printer margin of 18 pt left/right, 12 pt top, 24 pt bottom.</summary>
    private static readonly PrintSheet Sheet = new(A4, RectD.FromLtrb(18, 12, 595 - 18, 842 - 24));

    private static void AssertRect(RectD expected, RectD actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Width, actual.Width, Tolerance);
        Assert.Equal(expected.Height, actual.Height, Tolerance);
    }

    [Fact]
    public void Fit_scales_into_the_printable_area_and_centers_it()
    {
        var p = PrintLayoutCalculator.Place(A4, Sheet, new PrintLayoutOptions());

        var area = RectD.FromLtrb(18, 12, 577, 818);
        var scale = Math.Min(area.Width / 595, area.Height / 842);
        Assert.Equal(scale, p.Scale, 6);
        Assert.Equal(area.Width, p.Bounds.Width, Tolerance); // width limits
        Assert.Equal(area.Y + ((area.Height - (842 * scale)) / 2), p.Bounds.Y, Tolerance);
        Assert.False(p.Overflows);
        AssertRect(area, p.Clip);
        Assert.Equal(0, p.QuarterTurns);
    }

    [Fact]
    public void Fit_enlarges_small_pages()
    {
        var p = PrintLayoutCalculator.Place(A5, Sheet, new PrintLayoutOptions());

        Assert.True(p.Scale > 1.3);
    }

    [Fact]
    public void Shrink_only_keeps_small_pages_at_100_percent_and_centers_them()
    {
        var p = PrintLayoutCalculator.Place(A5, Sheet, new PrintLayoutOptions(PrintScaleMode.ShrinkOnly));

        Assert.Equal(1, p.Scale, 6);
        Assert.Equal(18 + ((559 - 420) / 2.0), p.Bounds.X, Tolerance);
    }

    [Fact]
    public void Shrink_only_shrinks_large_pages()
    {
        var p = PrintLayoutCalculator.Place(A0, Sheet, new PrintLayoutOptions(PrintScaleMode.ShrinkOnly));

        Assert.True(p.Scale < 0.25);
        Assert.False(p.Overflows);
        Assert.True(p.Bounds.Right <= 577 + Tolerance && p.Bounds.Bottom <= 818 + Tolerance);
    }

    [Fact]
    public void Actual_size_overflows_the_printable_area_of_a_borderless_page()
    {
        var p = PrintLayoutCalculator.Place(A4, Sheet, new PrintLayoutOptions(PrintScaleMode.ActualSize));

        Assert.Equal(1, p.Scale);
        Assert.True(p.Overflows); // the printer margin cuts off the page edge
        Assert.Equal(18 + ((559 - 595) / 2.0), p.Bounds.X, Tolerance); // centered: overflows on both sides
    }

    [Fact]
    public void Actual_size_without_centering_starts_at_the_printable_area()
    {
        var p = PrintLayoutCalculator.Place(A5, Sheet, new PrintLayoutOptions(PrintScaleMode.ActualSize, Center: false));

        AssertRect(new RectD(18, 12, 420, 595), p.Bounds);
    }

    [Theory]
    [InlineData(50, 0.5)]
    [InlineData(5, 0.1)] // clamped to 10 %
    [InlineData(1000, 4)] // clamped to 400 %
    [InlineData(double.NaN, 1)]
    public void Custom_factor(double percent, double expected) =>
        Assert.Equal(expected, PrintLayoutCalculator.Place(A4, Sheet, new PrintLayoutOptions(PrintScaleMode.Custom, percent)).Scale, 6);

    [Fact]
    public void Margin_reduces_the_area_further()
    {
        var area = PrintLayoutCalculator.AvailableArea(Sheet, 36);

        AssertRect(RectD.FromLtrb(36, 36, 595 - 36, 842 - 36), area);
        AssertRect(RectD.FromLtrb(18, 12, 577, 818), PrintLayoutCalculator.AvailableArea(Sheet, 5)); // smaller than the printer margin
    }

    [Fact]
    public void Offset_of_the_printable_area_moves_the_page()
    {
        var shifted = new PrintSheet(A4, new RectD(100, 50, 400, 600));
        var p = PrintLayoutCalculator.Place(A5, shifted, new PrintLayoutOptions(PrintScaleMode.ActualSize, Center: false));

        Assert.Equal(100, p.Bounds.X);
        Assert.Equal(50, p.Bounds.Y);
    }

    [Theory]
    [InlineData(PrintOrientation.Auto, 595, 842, false)]
    [InlineData(PrintOrientation.Auto, 842, 595, true)]
    [InlineData(PrintOrientation.Auto, 500, 500, false)] // square: portrait
    [InlineData(PrintOrientation.Portrait, 842, 595, false)]
    [InlineData(PrintOrientation.Landscape, 595, 842, true)]
    public void Orientation(PrintOrientation orientation, double width, double height, bool landscape) =>
        Assert.Equal(landscape, PrintLayoutCalculator.UseLandscape(new SizeD(width, height), new PrintLayoutOptions(Orientation: orientation)));

    [Fact]
    public void Landscape_page_on_landscape_paper_fills_it()
    {
        var landscapeSheet = Sheet.Turned();
        var p = PrintLayoutCalculator.Place(A4Landscape, landscapeSheet, new PrintLayoutOptions());

        Assert.True(landscapeSheet.IsLandscape);
        Assert.Equal(0, p.QuarterTurns);
        Assert.True(p.Scale > 0.9);
    }

    [Fact]
    public void Turned_sheet_keeps_the_margins_counter_clockwise()
    {
        var turned = Sheet.Turned();

        Assert.Equal(new SizeD(842, 595), turned.Paper);
        AssertRect(RectD.FromLtrb(12, 18, 842 - 24, 595 - 18), turned.Imageable); // top margin -> left, bottom -> right
    }

    [Fact]
    public void Without_orientation_change_landscape_pages_are_turned_on_portrait_paper()
    {
        var options = new PrintLayoutOptions(CanChangeOrientation: false);

        Assert.False(PrintLayoutCalculator.UseLandscape(A4Landscape, options));
        var p = PrintLayoutCalculator.Place(A4Landscape, Sheet, options);
        Assert.Equal(3, p.QuarterTurns);
        Assert.True(p.Bounds.Height > p.Bounds.Width); // turned: tall on the sheet
        Assert.True(p.Scale > 0.9);
    }

    [Fact]
    public void Fixed_orientation_never_turns_the_content()
    {
        var p = PrintLayoutCalculator.Place(A4Landscape, Sheet, new PrintLayoutOptions(Orientation: PrintOrientation.Portrait));

        Assert.Equal(0, p.QuarterTurns);
        Assert.True(p.Bounds.Width > p.Bounds.Height);
    }

    [Theory]
    [InlineData(2384, 3370)] // A0
    [InlineData(10, 5000)] // very narrow strip
    [InlineData(5000, 10)]
    [InlineData(0, 0)]
    [InlineData(-5, double.NaN)]
    [InlineData(double.PositiveInfinity, 100)]
    [InlineData(1e300, 1e300)]
    public void Extreme_page_sizes_fit_without_overflow_or_division_by_zero(double width, double height)
    {
        var p = PrintLayoutCalculator.Place(new SizeD(width, height), Sheet, new PrintLayoutOptions());

        Assert.True(double.IsFinite(p.Scale) && p.Scale > 0);
        Assert.True(double.IsFinite(p.Bounds.X) && double.IsFinite(p.Bounds.Width));
        Assert.True(p.Bounds.Left >= 18 - Tolerance && p.Bounds.Right <= 577 + Tolerance);
        Assert.True(p.Bounds.Top >= 12 - Tolerance && p.Bounds.Bottom <= 818 + Tolerance);
        Assert.False(p.Overflows);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(double.NaN, 100)]
    public void Degenerate_printable_area_falls_back_to_the_paper(double width, double height)
    {
        var sheet = new PrintSheet(A4, new RectD(0, 0, width, height));

        AssertRect(new RectD(0, 0, 595, 842), PrintLayoutCalculator.AvailableArea(sheet, 0));
    }

    [Fact]
    public void Printable_area_outside_the_paper_is_cut_to_the_paper()
    {
        var sheet = new PrintSheet(A4, RectD.FromLtrb(-10, -10, 700, 900));

        AssertRect(new RectD(0, 0, 595, 842), PrintLayoutCalculator.AvailableArea(sheet, 0));
    }

    [Fact]
    public void Huge_margin_keeps_a_usable_area()
    {
        var area = PrintLayoutCalculator.AvailableArea(Sheet, 10_000);

        Assert.True(area.Width > 0 && area.Height > 0);
    }
}
