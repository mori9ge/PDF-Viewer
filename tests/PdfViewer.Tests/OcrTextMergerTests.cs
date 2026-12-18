using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// Scanned pages: the PDF's OCR layer is incomplete and full of misreadings, an own OCR pass delivers word boxes on
/// the upright page and <see cref="OcrTextMerger"/> builds the text from them, keeping only layer words the OCR missed.
/// </summary>
public class OcrTextMergerTests
{
    private const double Char = 6; // SyntheticPageBuilder: 10 pt text, 6 pt wide, 12 pt high boxes
    private static readonly SizeD Page = new(600, 800);

    private static OcrWord Word(string text, double x, double y, int line = 0) => new(text, new RectD(x, y, text.Length * Char, 12), line);

    private static string AllText(PageText text) => text.GetText(0, text.ExcludedStart);

    [Fact]
    public void Ocr_words_fill_the_gap_of_their_line()
    {
        // Layer: "Wird " ... gap of two words ... "versteckt"
        var layer = new SyntheticPageBuilder().Line("Wird ", 50, 100).Line("versteckt", 50 + (17 * Char), 100).Build();
        var words = new[] { Word("Wird", 50, 100), Word("dagegen", 50 + (5 * Char), 100), Word("der", 50 + (13 * Char), 100), Word("versteckt", 50 + (17 * Char), 100) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal(4, merged.OcrWordCount);
        var line = Assert.Single(merged.Lines);
        Assert.Equal("Wird dagegen der versteckt", merged.GetText(line.Start, line.End));
        Assert.Single(merged.GetRangeRects(line.Start, line.End)); // one highlight without holes
    }

    [Fact]
    public void Misread_layer_words_are_replaced_by_the_ocr_reading()
    {
        var layer = new SyntheticPageBuilder().Line("Gewalrsam des Tä+er", 50, 100).Build();
        var words = new[] { Word("Gewahrsam", 50, 100), Word("des", 50 + (10 * Char), 100), Word("Täters", 50 + (14 * Char), 100) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal("Gewahrsam des Täters", AllText(merged));
    }

    [Fact]
    public void A_layer_word_the_ocr_skipped_within_a_line_is_kept()
    {
        // OCR missed "Rn" between "373/14" and "4,".
        var layer = new SyntheticPageBuilder().Line("StR 373114 Rn 4,", 50, 100).Build();
        var words = new[] { Word("StR", 50, 100), Word("373/14", 50 + (4 * Char), 100), Word("4,", 50 + (14 * Char), 100) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal("StR 373/14 Rn 4,", AllText(merged));
    }

    [Fact]
    public void Isolated_layer_noise_far_from_ocr_text_is_dropped()
    {
        // The scanner's OCR read a rotated margin note as stray characters at x = 8.
        var layer = new SyntheticPageBuilder().Line("€", 8, 100).Line("Text der Zeile", 150, 100).Line("{}", 8, 130).Build();
        var words = new[] { Word("Text", 150, 100), Word("der", 150 + (5 * Char), 100), Word("Zeile", 150 + (9 * Char), 100) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal("Text der Zeile", AllText(merged));
    }

    [Fact]
    public void A_partly_overlapping_layer_word_is_not_duplicated()
    {
        // OCR reads "2015," where the layer only has "5," (the "201" lay under the watermark).
        var layer = new SyntheticPageBuilder().Line("JuS ", 50, 100).Line("5, 78", 50 + (7 * Char), 100).Build();
        var words = new[] { Word("JuS", 50, 100), new OcrWord("2015,", new RectD(50 + (4 * Char), 100, 5 * Char, 12), 0), Word("78", 50 + (10 * Char), 100) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal("JuS 2015, 78", AllText(merged));
    }

    [Fact]
    public void A_line_consisting_of_one_stray_character_is_dropped()
    {
        var layer = new SyntheticPageBuilder().Line("Seite", 50, 100).Build();
        var words = new[] { Word("Seite", 50, 100, line: 0), Word("O", 6, 300, line: 1), Word("12", 300, 700, line: 2) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal(string.Join(Environment.NewLine, "Seite", "12"), AllText(merged));
    }

    [Theory]
    [InlineData(new[] { "zu", "$", "263." }, "zu § 263.")] // separate "$" before a number
    [InlineData(new[] { "zu", "$$", "242,", "246" }, "zu §§ 242, 246")]
    [InlineData(new[] { "nach", "$263" }, "nach §263")]
    [InlineData(new[] { "kostet", "263", "$" }, "kostet 263 $")] // after the number: a currency, unchanged
    [InlineData(new[] { "Variable", "$x" }, "Variable $x")]
    [InlineData(new[] { "BT", "I,", "g", "2", "Rn" }, "BT I, § 2 Rn")] // "§" read as "g"
    [InlineData(new[] { "und", "gg", "102,", "103" }, "und §§ 102, 103")]
    [InlineData(new[] { "250", "g", "Mehl" }, "250 g Mehl")] // a unit before a word stays
    [InlineData(new[] { "Variante", "g2" }, "Variante g2")]
    public void A_dollar_sign_before_a_number_is_a_misread_section_sign(string[] tokens, string expected)
    {
        var layer = new SyntheticPageBuilder().Line("xxxxxx", 50, 300).Build();
        var words = new List<OcrWord>();
        var x = 50.0;
        foreach (var t in tokens)
        {
            words.Add(Word(t, x, 100));
            x += (t.Length + 1) * Char;
        }

        var merged = OcrTextMerger.Merge(layer, Page, words);

        Assert.Equal(expected, merged.GetText(merged.Lines[0].Start, merged.Lines[0].End));
    }

    [Fact]
    public void Ocr_words_of_a_rotated_page_are_mapped_from_the_upright_image()
    {
        // Text reading top to bottom at x = 300 (content turned 90° clockwise). OCR saw the page turned upright
        // (270° more): there the column lies at y' = 600 - 312, reading along x' = y.
        var layer = new SyntheticPageBuilder().Vertical("Anfang ", 300, 100, reading: 90).Vertical("Ende", 300, 100 + (13 * Char), reading: 90).Build();
        Assert.Equal(TextOrientation.Rotated90, layer.Orientation);
        Assert.Equal(270, OcrTextMerger.UprightRotation(layer));

        var merged = OcrTextMerger.Merge(layer, Page, new[] { Word("Mitte", 100 + (7 * Char), 600 - 312) });

        Assert.Equal(1, merged.OcrWordCount);
        Assert.Equal("Anfang Mitte Ende", AllText(merged)); // layer words next to the OCR word stay
        var added = merged.Boxes[merged.Text.IndexOf('M', StringComparison.Ordinal)];
        Assert.Equal(300, added.Left, 3);
        Assert.Equal(100 + (7 * Char), added.Top, 3);
    }

    [Fact]
    public void Without_usable_ocr_words_the_layer_stays()
    {
        var layer = new PageText(0, "abc", new SyntheticPageBuilder().Line("abc", 50, 100).Build().Boxes) { IsScanWithTextLayer = true };

        Assert.Same(layer, OcrTextMerger.Merge(layer, Page, Array.Empty<OcrWord>()));
        Assert.Same(layer, OcrTextMerger.Merge(layer, Page, new[] { Word("·", 6, 300) }));

        var merged = OcrTextMerger.Merge(layer, Page, new[] { Word("neu", 50, 200) });
        Assert.True(merged.IsScanWithTextLayer);
        Assert.Equal(1, merged.OcrWordCount);
    }

    [Fact]
    public void A_layer_line_the_ocr_could_not_read_at_all_is_kept_with_its_neighbours()
    {
        // A faded header: OCR read only "Standort.", the layer has a (poor) reading of the rest, far to the right.
        var layer = new SyntheticPageBuilder().Line("Sianrior", 50, 100).Line("3irafrcciri / BT i Dicbsiahi", 150, 100).Build();
        var words = new[] { Word("Standort.", 50, 100) };

        var merged = OcrTextMerger.Merge(layer, Page, words);

        // Not a hole in the selection: "/", "BT" and "i" join the real words next to them.
        Assert.Equal("Standort.\t3irafrcciri / BT i Dicbsiahi", AllText(merged));
    }
}
