using System.Globalization;
using PdfViewer.Core.Layout;

namespace PdfViewer.Tests;

/// <summary>L6: reading the zoom and page fields of the toolbar.</summary>
public class ToolbarInputTests
{
    [Theory]
    [InlineData("125", 1.25)]
    [InlineData("125 %", 1.25)]
    [InlineData("125%", 1.25)]
    [InlineData("  200  % ", 2.0)]
    [InlineData("87,5", 0.875)]
    [InlineData("87,5 %", 0.875)]
    [InlineData("87.5", 0.875)]
    [InlineData("100 %", 1.0)]
    [InlineData("100 %", 1.0)]
    [InlineData("5", 0.1)] // below the range: limited like every zoom
    [InlineData("5000", 8.0)] // above the range
    public void Zoom_text_is_read_with_percent_sign_and_decimal_comma_or_point(string text, double expected)
    {
        Assert.True(ToolbarInput.TryParseZoom(text, out var zoom));
        Assert.Equal(expected, zoom, 9);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("%")]
    [InlineData("abc")]
    [InlineData("12a")]
    [InlineData("0")]
    [InlineData("-50")]
    [InlineData("1.250,5")]
    [InlineData("1,250.5")]
    public void Invalid_zoom_text_is_rejected(string? text)
    {
        Assert.False(ToolbarInput.TryParseZoom(text, out _));
    }

    [Fact]
    public void The_zoom_field_shows_whole_percent_with_sign()
    {
        Assert.Equal("125 %", ToolbarInput.FormatZoom(1.25, CultureInfo.GetCultureInfo("de-DE")));
        Assert.Equal("88 %", ToolbarInput.FormatZoom(0.875, CultureInfo.GetCultureInfo("de-DE")));
        Assert.True(ToolbarInput.TryParseZoom(ToolbarInput.FormatZoom(1.5, CultureInfo.GetCultureInfo("de-DE")), out var back));
        Assert.Equal(1.5, back, 9);
    }

    [Theory]
    [InlineData("125 %", 0, 3)]
    [InlineData("8 %", 0, 1)]
    [InlineData("87,5 %", 0, 4)]
    [InlineData("125%", 0, 3)]
    [InlineData(" 200 %", 1, 3)]
    [InlineData("125", 0, 3)]
    [InlineData("%", 0, 1)] // no number: all
    [InlineData("abc", 0, 3)]
    [InlineData("", 0, 0)]
    public void The_first_click_into_the_zoom_field_selects_only_the_number(string text, int start, int length)
    {
        Assert.Equal((start, length), ToolbarInput.ZoomNumberRange(text));
    }

    [Theory]
    [InlineData("1", 10, 0)]
    [InlineData(" 7 ", 10, 6)]
    [InlineData("10", 10, 9)]
    [InlineData("99", 10, 9)] // beyond the last page: the last page
    [InlineData("0", 10, 0)]
    [InlineData("-3", 10, 0)]
    public void Page_numbers_are_one_based_and_limited_to_the_document(string text, int count, int expected)
    {
        Assert.True(ToolbarInput.TryParsePage(text, count, out var index));
        Assert.Equal(expected, index);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("x", 10)]
    [InlineData("1,5", 10)]
    [InlineData("3", 0)]
    public void Invalid_page_text_is_rejected(string text, int count)
    {
        Assert.False(ToolbarInput.TryParsePage(text, count, out _));
    }
}
