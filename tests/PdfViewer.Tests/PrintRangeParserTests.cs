using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class PrintRangeParserTests
{
    [Theory]
    [InlineData("1-3, 5, 8-", 10, new[] { 1, 2, 3, 5, 8, 9, 10 })]
    [InlineData("-4", 10, new[] { 1, 2, 3, 4 })]
    [InlineData("2;4", 10, new[] { 2, 4 })]
    [InlineData("  7  ", 10, new[] { 7 })]
    [InlineData("1 - 3", 10, new[] { 1, 2, 3 })]
    [InlineData("1–3", 10, new[] { 1, 2, 3 })] // en dash
    [InlineData("3-1", 10, new[] { 3, 2, 1 })] // backwards
    [InlineData("1-3, 2", 10, new[] { 1, 2, 3, 2 })] // duplicates kept by default, in input order
    [InlineData("5,1", 10, new[] { 5, 1 })]
    [InlineData("1,,3,", 10, new[] { 1, 3 })] // empty items are tolerated
    [InlineData(";2", 10, new[] { 2 })]
    [InlineData("8-", 8, new[] { 8 })]
    [InlineData("1-", 1, new[] { 1 })]
    public void Valid_ranges(string input, int pageCount, int[] expected)
    {
        var result = PrintRangeParser.Parse(input, pageCount);

        Assert.True(result.IsValid, result.Error);
        Assert.Equal(expected, result.Pages);
        Assert.Equal(0, result.ErrorPosition);
    }

    [Theory]
    [InlineData("3-100", 5, new[] { 3, 4, 5 })]
    [InlineData("-12", 5, new[] { 1, 2, 3, 4, 5 })]
    [InlineData("4-99999999999999999999", 5, new[] { 4, 5 })] // overflow is clamped too
    public void Ranges_past_the_last_page_are_clamped(string input, int pageCount, int[] expected) =>
        Assert.Equal(expected, PrintRangeParser.Parse(input, pageCount).Pages);

    [Fact]
    public void Merge_mode_prints_every_page_once_in_ascending_order() =>
        Assert.Equal(new[] { 1, 2, 3, 5 }, PrintRangeParser.Parse("5, 3, 1-3, 2", 10, DuplicateMode.Merge).Pages);

    [Theory]
    [InlineData("", 1)]
    [InlineData("   ", 1)]
    [InlineData(",", 1)]
    [InlineData(null, 1)]
    public void Empty_input_is_an_error(string? input, int position)
    {
        var result = PrintRangeParser.Parse(input, 10);

        Assert.False(result.IsValid);
        Assert.Contains("Bitte Seiten angeben", result.Error, StringComparison.Ordinal);
        Assert.Equal(position, result.ErrorPosition);
        Assert.Empty(result.Pages);
    }

    [Theory]
    [InlineData("1-3, x", 5, "„x“", 6)]
    [InlineData("1.5", 5, "„.“", 2)]
    [InlineData("1-2-3", 5, "nur einen Bindestrich", 4)]
    [InlineData("1, -", 5, "„-“ allein", 4)]
    [InlineData("0", 5, "Seite 0", 1)]
    [InlineData("2-0", 5, "Seite 0", 3)]
    [InlineData("12", 5, "Seite 12 gibt es nicht; das Dokument hat 5 Seiten", 1)]
    [InlineData("1, 8-", 5, "Seite 8 gibt es nicht", 4)]
    [InlineData("2", 1, "hat nur 1 Seite", 1)]
    [InlineData("3 4", 5, "„4“", 3)]
    public void Errors_name_the_problem_and_its_position(string input, int pageCount, string expectedText, int expectedPosition)
    {
        var result = PrintRangeParser.Parse(input, pageCount);

        Assert.False(result.IsValid);
        Assert.Contains(expectedText, result.Error, StringComparison.Ordinal);
        Assert.Equal(expectedPosition, result.ErrorPosition);
        Assert.Contains($"Position {expectedPosition}", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_document_without_pages_is_an_error() =>
        Assert.False(PrintRangeParser.Parse("1", 0).IsValid);
}
