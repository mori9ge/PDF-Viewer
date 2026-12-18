using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>Second OCR pass: lines with holes are found and the words read in the line crop fill the holes.</summary>
public class OcrGapFinderTests
{
    private const double Char = 6;
    private static readonly SizeD Page = new(600, 800);

    /// <summary>Words of one line at y, each "text@column".</summary>
    private static IEnumerable<OcrWord> Line(int line, double y, params (string Text, int Column)[] words) =>
        words.Select(w => new OcrWord(w.Text, new RectD(50 + (w.Column * Char), y, w.Text.Length * Char, 10), line));

    [Fact]
    public void A_hole_in_the_middle_of_a_line_is_found()
    {
        var words = Line(0, 100, ("„reiner", 0), ("ist,", 16), ("wenn", 21)).ToList(); // "Versuch"" missing at 8..15

        var gap = Assert.Single(OcrGapFinder.FindGaps(words, Page));

        Assert.Equal(0, gap.Line);
        Assert.True(gap.Region.Left <= 50 && gap.Region.Right >= 50 + (25 * Char), "the crop covers the whole line");
        Assert.True(gap.Region.Top < 100 && gap.Region.Bottom > 110);
    }

    [Fact]
    public void A_line_starting_later_than_its_neighbours_is_found()
    {
        var words = Line(0, 100, ("Erste", 0), ("Zeile", 6), ("voll", 12))
            .Concat(Line(1, 112, ("fehlt", 10), ("vorne", 16))) // first words missing
            .Concat(Line(2, 124, ("Dritte", 0), ("Zeile", 7)))
            .ToList();

        var gap = Assert.Single(OcrGapFinder.FindGaps(words, Page));

        Assert.Equal(1, gap.Line);
        Assert.True(gap.Region.Left < 50, "the crop starts at the block's left edge");
    }

    [Fact]
    public void Normal_word_spacing_and_lone_lines_give_no_gaps()
    {
        var words = Line(0, 100, ("Ein", 0), ("ganz", 4), ("normaler", 9), ("Satz.", 18))
            .Concat(Line(1, 300, ("Seite", 40), ("12", 46))) // far away from other lines: no neighbours
            .ToList();

        Assert.Empty(OcrGapFinder.FindGaps(words, Page));
    }

    [Fact]
    public void Only_crop_words_in_the_holes_of_the_line_are_added()
    {
        var words = Line(0, 100, ("„reiner", 0), ("ist,", 16)).ToList();
        var gap = Assert.Single(OcrGapFinder.FindGaps(words, Page));
        var crop = Line(9, 100.5, ("„reiner", 0), ("Versuch\"", 8), ("ist,", 16))
            .Append(new OcrWord("Nachbar", new RectD(50, 88, 42, 10), 10)) // the line above, cut by the crop
            .ToList();

        var added = OcrGapFinder.FillGaps(words, gap, crop);

        Assert.Equal(1, added);
        var word = Assert.Single(words, w => w.Text == "Versuch\"");
        Assert.Equal(0, word.Line);
    }
}
