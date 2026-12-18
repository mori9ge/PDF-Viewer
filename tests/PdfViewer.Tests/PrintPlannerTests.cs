using PdfViewer.Core;
using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class PrintPlannerTests
{
    private static readonly SizeD Portrait = new(595, 842);
    private static readonly SizeD Landscape = new(842, 595);
    private static readonly PrintSheet PortraitSheet = new(new SizeD(595, 842), RectD.FromLtrb(18, 18, 577, 824));

    private static PrintSheet SheetFor(bool landscape) => landscape ? PortraitSheet.Turned() : PortraitSheet;

    private static PrintPlan Build(IReadOnlyList<SizeD> pages, PrintPlanOptions options) => PrintPlanner.Build(pages, options, SheetFor);

    [Fact]
    public void One_side_per_page_with_its_own_orientation()
    {
        var plan = Build(new[] { Portrait, Landscape, Portrait }, new PrintPlanOptions(new PrintLayoutOptions()));

        Assert.Equal(3, plan.Sides.Count);
        Assert.Equal(new[] { false, true, false }, plan.Sides.Select(s => s.Landscape));
        Assert.True(plan.Sides[1].Sheet.IsLandscape);
        Assert.Equal(new[] { 0, 1, 2 }, plan.Sides.Select(s => s.Pages.Single().Position));
        Assert.Equal("3 Seiten auf 3 Blatt", plan.Summary);
    }

    [Fact]
    public void Fixed_orientation_for_all_pages()
    {
        var plan = Build(new[] { Portrait, Landscape }, new PrintPlanOptions(new PrintLayoutOptions(Orientation: PrintOrientation.Portrait)));

        Assert.All(plan.Sides, s => Assert.False(s.Landscape));
    }

    [Fact]
    public void Driver_copies_keep_one_copy_in_the_plan()
    {
        var plan = Build(new[] { Portrait, Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(), Copies: 2, Duplex: true));

        Assert.Equal(3, plan.Sides.Count);
        Assert.Equal(6, plan.PrintedPages);
        Assert.Equal(4, plan.Sheets); // 2 sheets per copy (3 sides duplex)
        Assert.Equal("6 Seiten auf 4 Blatt", plan.Summary);
    }

    [Fact]
    public void Software_copies_collated_with_duplex_insert_a_blank_side()
    {
        var plan = Build(new[] { Portrait, Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(), Copies: 2, Collate: true, Duplex: true, CopiesByDriver: false));

        Assert.Equal(new[] { 0, 1, 2, -1, 0, 1, 2 }, plan.Sides.Select(s => s.IsBlank ? -1 : s.Pages[0].Position));
        Assert.Equal(4, plan.Sheets);
        Assert.False(plan.CopiesByDriver);
    }

    [Fact]
    public void Software_copies_uncollated()
    {
        var plan = Build(new[] { Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(), Copies: 3, Collate: false, CopiesByDriver: false));

        Assert.Equal(new[] { 0, 0, 0, 1, 1, 1 }, plan.Sides.Select(s => s.Pages[0].Position));
        Assert.Equal("6 Seiten auf 6 Blatt", plan.Summary);
    }

    [Fact]
    public void One_page_summary_is_singular() =>
        Assert.Equal("1 Seite auf 1 Blatt", Build(new[] { Portrait }, new PrintPlanOptions(new PrintLayoutOptions())).Summary);

    [Theory]
    [InlineData(2, 3, 2)]
    [InlineData(4, 5, 2)]
    [InlineData(6, 6, 1)]
    [InlineData(9, 10, 2)]
    public void N_up_groups_pages_per_side(int perSheet, int pages, int expectedSides)
    {
        var plan = Build(Enumerable.Repeat(Portrait, pages).ToList(), new PrintPlanOptions(new PrintLayoutOptions(), PagesPerSheet: perSheet));

        Assert.Equal(expectedSides, plan.Sides.Count);
        Assert.Equal(pages, plan.Sides.Sum(s => s.Pages.Count));
        Assert.Equal(Enumerable.Range(0, pages), plan.Sides.SelectMany(s => s.Pages).Select(p => p.Position));
        Assert.Equal($"{pages} Seiten auf {expectedSides} Blatt", plan.Summary);
    }

    [Fact]
    public void N_up_with_duplex_counts_two_sides_per_sheet()
    {
        var plan = Build(Enumerable.Repeat(Portrait, 8).ToList(), new PrintPlanOptions(new PrintLayoutOptions(), Duplex: true, PagesPerSheet: 2));

        Assert.Equal(4, plan.Sides.Count);
        Assert.Equal(2, plan.Sheets);
    }

    [Fact]
    public void Two_portrait_pages_per_side_use_landscape_paper_side_by_side()
    {
        var plan = Build(new[] { Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(), PagesPerSheet: 2));

        var side = Assert.Single(plan.Sides);
        Assert.True(side.Landscape);
        var (a, b) = (side.Pages[0].Placement.Bounds, side.Pages[1].Placement.Bounds);
        Assert.True(b.Left >= a.Right); // left to right, no overlap
        Assert.Equal(a.Width, b.Width, 3);
    }

    [Fact]
    public void Invalid_pages_per_sheet_is_one() =>
        Assert.Equal(3, Build(new[] { Portrait, Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(), PagesPerSheet: 3)).Sides.Count);

    [Fact]
    public void A_side_is_placed_again_on_the_sheet_the_printer_reports()
    {
        var options = new PrintPlanOptions(new PrintLayoutOptions());
        var reported = new PrintSheet(new SizeD(612, 792), RectD.FromLtrb(12, 12, 600, 780)); // Letter instead of A4

        var side = PrintPlanner.PlaceSide(new[] { 0 }, new[] { Portrait }, false, reported, options);

        Assert.Equal(reported, side.Sheet);
        var bounds = side.Pages[0].Placement.Bounds;
        Assert.True(bounds.Left >= 12 - 1e-6 && bounds.Right <= 600 + 1e-6 && bounds.Bottom <= 780 + 1e-6);
    }

    [Fact]
    public void N_up_never_lets_pages_overlap_even_at_actual_size()
    {
        var plan = Build(new[] { Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(PrintScaleMode.ActualSize), PagesPerSheet: 2));

        var pages = plan.Sides[0].Pages;
        Assert.False(pages[0].Placement.Bounds.IntersectsWith(pages[1].Placement.Bounds));
        Assert.All(pages, p => Assert.False(p.Placement.Overflows));
    }

    [Fact]
    public void Frames_flag_reaches_the_sides() =>
        Assert.True(Build(new[] { Portrait, Portrait }, new PrintPlanOptions(new PrintLayoutOptions(), PagesPerSheet: 2, NUp: new NUpOptions(Frames: true))).Sides[0].Frames);
}
