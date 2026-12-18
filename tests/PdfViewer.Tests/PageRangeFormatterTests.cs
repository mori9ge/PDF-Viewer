using PdfViewer.Core.Documents;

namespace PdfViewer.Tests;

public class PageRangeFormatterTests
{
    [Theory]
    [InlineData(new[] { 3, 4, 5 }, "Bericht_Seiten_3-5.pdf")]
    [InlineData(new[] { 7 }, "Bericht_Seite_7.pdf")]
    [InlineData(new[] { 8, 3, 4, 5, 3 }, "Bericht_Seiten_3-5,8.pdf")]
    [InlineData(new[] { 1, 3 }, "Bericht_Seiten_1,3.pdf")]
    [InlineData(new[] { 1, 2, 4, 6, 9, 10, 11, 20 }, "Bericht_Seiten_1-2,4,6_und_4_weitere.pdf")]
    public void Export_file_names_merge_ranges_and_shorten(int[] pages, string expected) =>
        Assert.Equal(expected, PageRangeFormatter.ExportFileName("Bericht", pages));

    [Fact]
    public void Ranges_are_sorted_and_merged()
    {
        Assert.Equal("1-3,5,7-8", PageRangeFormatter.FormatRanges(new[] { 8, 7, 5, 3, 2, 1 }));
        Assert.Equal("1-500", PageRangeFormatter.FormatRanges(Enumerable.Range(1, 500)));
        Assert.Equal(string.Empty, PageRangeFormatter.FormatRanges(Array.Empty<int>()));
    }
}
