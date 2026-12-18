using PdfViewer.Core.Documents;
using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class PrintSelectionTests
{
    private static readonly int[] NoSelection = Array.Empty<int>();

    [Fact]
    public void All_pages_in_document_order() =>
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, new PrintSelection().Resolve(5, 2, NoSelection).PageIndices);

    [Fact]
    public void Current_page() =>
        Assert.Equal(new[] { 2 }, new PrintSelection(PrintRangeKind.CurrentPage).Resolve(5, 2, NoSelection).PageIndices);

    [Fact]
    public void Current_page_out_of_range_is_clamped() =>
        Assert.Equal(new[] { 4 }, new PrintSelection(PrintRangeKind.CurrentPage).Resolve(5, 9, NoSelection).PageIndices);

    [Fact]
    public void Selected_pages_of_the_sidebar_in_document_order()
    {
        var result = new PrintSelection(PrintRangeKind.SelectedPages).Resolve(6, 0, new[] { 4, 1, 3, 1, 9 });

        Assert.True(result.IsValid);
        Assert.Equal(new[] { 1, 3, 4 }, result.PageIndices); // sorted, duplicates and invalid indices dropped
    }

    [Fact]
    public void Selected_pages_without_a_selection_is_an_error()
    {
        var result = new PrintSelection(PrintRangeKind.SelectedPages).Resolve(6, 0, NoSelection);

        Assert.False(result.IsValid);
        Assert.Contains("keine Seiten ausgewählt", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Custom_ranges_through_the_parser()
    {
        var result = new PrintSelection(PrintRangeKind.Custom, "3-5, 1").Resolve(6, 0, NoSelection);

        Assert.Equal(new[] { 2, 3, 4, 0 }, result.PageIndices);
        Assert.Equal(new[] { 3, 4, 5, 1 }, result.PageNumbers);
    }

    [Fact]
    public void Custom_range_errors_keep_their_position()
    {
        var result = new PrintSelection(PrintRangeKind.Custom, "1-3, x").Resolve(6, 0, NoSelection);

        Assert.False(result.IsValid);
        Assert.Equal(6, result.ErrorPosition);
        Assert.Empty(result.PageIndices);
    }

    [Theory]
    [InlineData(PageParity.Odd, new[] { 0, 2, 4 })]
    [InlineData(PageParity.Even, new[] { 1, 3, 5 })]
    public void Odd_and_even_by_page_number(PageParity parity, int[] expected) =>
        Assert.Equal(expected, new PrintSelection(Parity: parity).Resolve(6, 0, NoSelection).PageIndices);

    [Fact]
    public void Odd_pages_of_a_custom_range_use_the_document_page_numbers() =>
        Assert.Equal(new[] { 2, 4 }, new PrintSelection(PrintRangeKind.Custom, "2-5", PageParity.Odd).Resolve(6, 0, NoSelection).PageIndices); // pages 3 and 5

    [Fact]
    public void Reverse_after_odd_even() =>
        Assert.Equal(new[] { 4, 2, 0 }, new PrintSelection(Parity: PageParity.Odd, Reverse: true).Resolve(6, 0, NoSelection).PageIndices);

    [Fact]
    public void Reverse_keeps_duplicates_of_a_custom_range() =>
        Assert.Equal(new[] { 1, 2, 1, 0 }, new PrintSelection(PrintRangeKind.Custom, "1-2, 3, 2", Reverse: true).Resolve(6, 0, NoSelection).PageIndices);

    [Fact]
    public void Merge_mode_for_custom_ranges() =>
        Assert.Equal(new[] { 0, 1, 2 }, new PrintSelection(PrintRangeKind.Custom, "1-2, 3, 2", Duplicates: DuplicateMode.Merge).Resolve(6, 0, NoSelection).PageIndices);

    [Fact]
    public void No_even_pages_in_a_one_page_range_is_an_error()
    {
        var result = new PrintSelection(PrintRangeKind.CurrentPage, Parity: PageParity.Even).Resolve(6, 0, NoSelection);

        Assert.False(result.IsValid);
        Assert.Contains("keine geraden Seiten", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Page_refs_of_the_page_list_snapshot()
    {
        var pages = new[] { new PageRef(1, 0), new PageRef(1, 1, 90), new PageRef(2, 0) };

        var refs = new PrintSelection(PrintRangeKind.Custom, "3, 2").Resolve(3, 0, NoSelection).ToPageRefs(pages);

        Assert.Equal(new[] { new PageRef(2, 0), new PageRef(1, 1, 90) }, refs);
    }

    [Fact]
    public void An_empty_document_is_an_error() =>
        Assert.False(new PrintSelection().Resolve(0, 0, NoSelection).IsValid);
}
