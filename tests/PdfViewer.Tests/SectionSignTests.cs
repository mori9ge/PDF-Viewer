using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// Misread section signs of scanned pages (decisions 156, 157): which words <see cref="SectionSignRules"/> corrects and
/// which stay, with and without the shape of the ink, and that selection, copying and search see the same text.
/// </summary>
public class SectionSignTests
{
    private const double Char = 6;
    private const double Digit = 8; // height of a digit or capital letter in the ink boxes
    private const double Space = 4;

    // ------------------------------------------------------------------ text layer: only the reference decides

    [Theory]
    [InlineData("Nach S 1 Satz 2 gilt", "Nach § 1 Satz 2 gilt")]
    [InlineData("Nach S I Satz 2 gilt", "Nach § 1 Satz 2 gilt")]
    [InlineData("Die SS 3 ff. sind", "Die §§ 3 ff. sind")]
    [InlineData("aus S 433 Abs. 1 BGB folgt", "aus § 433 Abs. 1 BGB folgt")]
    [InlineData("aus S 433 I BGB folgt", "aus § 433 I BGB folgt")]
    [InlineData("aus S 433 I 1 BGB folgt", "aus § 433 I 1 BGB folgt")]
    [InlineData("Vgl. SS 280, 281 BGB und S 8 StVO.", "Vgl. §§ 280, 281 BGB und § 8 StVO.")]
    [InlineData("Nach S 242 StGB und SS 929 ff. BGB.", "Nach § 242 StGB und §§ 929 ff. BGB.")]
    [InlineData("Gem. S 5 Abs. 2 S. 1 EStG ist", "Gem. § 5 Abs. 2 S. 1 EStG ist")]
    [InlineData("nach S 433 und S 434 BGB", "nach § 433 und § 434 BGB")]
    [InlineData("(S 263a StGB)", "(§ 263a StGB)")]
    [InlineData("siehe S433 BGB", "siehe §433 BGB")]
    [InlineData("die ss 929ff. BGB", "die §§ 929ff. BGB")]
    [InlineData("die ssss 929 ff. BGB", "die §§ 929 ff. BGB")] // two letters for each sign
    [InlineData("im S 1 Nr. 3 steht", "im § 1 Nr. 3 steht")]
    [InlineData("nach S 12 lit. a VwGO", "nach § 12 lit. a VwGO")]
    [InlineData("SS 1922 ff. BGB regeln", "§§ 1922 ff. BGB regeln")] // reads like a year, but the reference is complete
    [InlineData("in S 2032 Abs. 1 BGB", "in § 2032 Abs. 1 BGB")]
    [InlineData("aus 5 433 Abs. 1 BGB", "aus § 433 Abs. 1 BGB")]
    [InlineData("Die 55 3 ff. sind", "Die §§ 3 ff. sind")]
    [InlineData("und 5 8 StVO", "und § 8 StVO")]
    [InlineData("nach 8 433 BGB", "nach § 433 BGB")]
    [InlineData("(Fischer, 6 242 StGB)", "(Fischer, § 242 StGB)")]
    [InlineData("nach $ 12 geht", "nach § 12 geht")]
    [InlineData("Abs. 3, g 12 geht", "Abs. 3, § 12 geht")]
    [InlineData("im BGB 2002 $ 5 Abs. 2", "im BGB 2002 § 5 Abs. 2")]
    [InlineData("nach $$ 12, 13 geht", "nach §§ 12, 13 geht")]
    [InlineData("nach § I Satz 2", "nach § 1 Satz 2")]
    public void Misread_signs_with_a_clear_reference_are_corrected(string layer, string expected)
    {
        Assert.Equal(expected, Copied(Corrected(layer)));
    }

    [Theory]
    [InlineData("Vorlesung im SS 2026 und WS 2025.")]
    [InlineData("SS 2026 BGB AT")] // a course, not a section
    [InlineData("im SS 2026 ff.")]
    [InlineData("im SS 2026, § 433 Abs. 1 BGB")]
    [InlineData("Siehe dazu S. 12 im Skript.")]
    [InlineData("Palandt, S. 12 Abs. 2")]
    [InlineData("vgl. S. 12 ff. und S. 14 BGB-Kommentar")]
    [InlineData("vgl. SS. 12 ff.")]
    [InlineData("auf S 12 steht")]
    [InlineData("auf S 12 ff. steht")] // a page whose dot is missing
    [InlineData("auf S 12, § 433 BGB")]
    [InlineData("Linie S 8 nach Erding")]
    [InlineData("Linien S 1 und S 8")]
    [InlineData("Galaxy S 8 128 GB")]
    [InlineData("Die SS 3 sind")]
    [InlineData("SSL und SSD 433 Satz")]
    [InlineData("nach 10 s 3 Satz")]
    [InlineData("kostet 5 433 Euro")]
    [InlineData("kostet 55 000 BGB")]
    [InlineData("Seite 5 8 StVO")]
    [InlineData("Rn. 5 433 BGB")]
    [InlineData("Rn. 12, 55 3 ff.")]
    [InlineData("Abs. 5 8 BGB")]
    [InlineData("5 433 Abs. 1 BGB")] // at the start of a line: a margin number
    [InlineData("in § 5 Abs. 3 und § 8 BGB")]
    [InlineData("§§ 433 und 5 8 BGB")]
    [InlineData("§ 433 I BGB")]
    [InlineData("Essen, Schluss, Masse 3 ff.")]
    [InlineData("250 g Mehl, 5 kg Salz")]
    [InlineData("250 g 3 Eier")]
    [InlineData("kostet 263 $ 12 mal")]
    [InlineData("kostet 263 $")]
    [InlineData("S 0815 BGB")]
    public void Ordinary_text_stays(string layer)
    {
        Assert.Equal(layer, Copied(Corrected(layer)));
    }

    [Fact]
    public void A_table_column_of_digits_stays()
    {
        // "Punkte 5" and "8 StVO" are two columns: a gap wider than a word space.
        var layer = new SyntheticPageBuilder().Line("Fehler 5", 50, 100).Line("8 StVO", 50 + (8 * Char) + 14, 100).Build();
        Assert.Same(Raw(layer).Text, SectionSignCorrector.Correct(Raw(layer)).Text);
    }

    [Fact]
    public void A_reference_continues_on_the_next_line()
    {
        var layer = new SyntheticPageBuilder()
            .Line("Der Anspruch ergibt sich hier aus S", 50, 100)
            .Line("433 Abs. 1 BGB, wenn", 50, 114).Build();
        Assert.Contains("aus § 433 Abs. 1 BGB", Copied(SectionSignCorrector.Correct(Raw(layer))), StringComparison.Ordinal);
    }

    [Fact]
    public void Visible_text_is_never_changed()
    {
        var layer = new SyntheticPageBuilder().Line("aus S 433 Abs. 1 BGB", 50, 100).Build();
        var raw = Raw(layer) with { IsScanWithTextLayer = false };
        Assert.Same(raw, SectionSignCorrector.Correct(raw));
    }

    [Fact]
    public void Positions_and_highlights_stay_in_place()
    {
        var layer = new SyntheticPageBuilder().Line("aus SS 433, 434 BGB", 50, 100).Build();
        var raw = Raw(layer);
        var corrected = SectionSignCorrector.Correct(raw);

        Assert.Equal(raw.Length, corrected.Length);
        Assert.Equal(raw.Boxes, corrected.Boxes);
        var hit = Assert.Single(corrected.ToSearchText(0).Find(SearchNormalizer.NormalizeQuery("§§ 433", false), false));
        var rect = Assert.Single(corrected.ToPageText().GetRangeRects(hit.Start, hit.End));
        Assert.Equal(50 + (4 * Char), rect.Left, 3);
        Assert.Equal(50 + (10 * Char), rect.Right, 3);
    }

    [Fact]
    public void Several_letters_for_one_sign_share_their_place()
    {
        var layer = new SyntheticPageBuilder().Line("die ssss 929 ff. BGB", 50, 100).Build();
        var corrected = SectionSignCorrector.Correct(Raw(layer));

        var first = corrected.Text.IndexOf('§', StringComparison.Ordinal);
        Assert.Equal(layer.Length - 2, corrected.Length);
        Assert.Equal(corrected.Length, corrected.Boxes.Length);
        Assert.Equal(corrected.Length, corrected.Metrics.Length);
        Assert.Equal(50 + (4 * Char), corrected.Boxes[first].Left, 3);
        Assert.Equal(50 + (6 * Char), corrected.Boxes[first].Right, 3);
        Assert.Equal(50 + (8 * Char), corrected.Boxes[first + 1].Right, 3);
    }

    [Fact]
    public void Index_and_page_text_agree_on_corrected_pages()
    {
        var layer = new SyntheticPageBuilder().Line("Nach ssss 280, 281 BGB und S 8 StVO", 50, 100).Line("aus S 433 Abs. 1 BGB", 50, 114).Build();
        var corrected = SectionSignCorrector.Correct(Raw(layer));

        var index = corrected.ToSearchText(3);
        var page = SearchablePageText.Build(3, corrected.ToPageText());
        Assert.Equal(page.Text, index.Text);
        Assert.Equal(Enumerable.Range(0, page.Text.Length).Select(page.PositionAt), Enumerable.Range(0, index.Text.Length).Select(index.PositionAt));
        Assert.Equal(3, index.Find("§ ", true).Count);
    }

    // ------------------------------------------------------------------ own OCR: the ink decides, too

    [Theory]
    [InlineData("nach S_ 12 gilt", "nach § 12 gilt")] // reaches below the baseline: no reference needed
    [InlineData("nach SS_ 12, 13 gilt", "nach §§ 12, 13 gilt")]
    [InlineData("siehe s_ 12 dort", "siehe § 12 dort")]
    [InlineData("aus 5_ 433 Abs. 1 BGB", "aus § 433 Abs. 1 BGB")]
    [InlineData("und S 8 StVO", "und § 8 StVO")] // a "§" without descender, but the law follows
    [InlineData("auf S 12 Abs. 2 dort", "auf S 12 Abs. 2 dort")] // stands on the baseline: a page
    [InlineData("im SS 2026 dort", "im SS 2026 dort")]
    [InlineData("im SS_ 2026 dort", "im SS_ 2026 dort")] // a speck below a year decides nothing
    [InlineData("die SS 3 ff. dort", "die SS 3 ff. dort")]
    [InlineData("aus 5 433 Abs. 1 BGB", "aus 5 433 Abs. 1 BGB")]
    [InlineData("aus 5_ 433 Euro", "aus 5_ 433 Euro")] // old-style figures reach below the baseline, too
    public void The_ink_of_an_ocr_word_decides(string marked, string expected)
    {
        var words = SectionSignCorrector.Correct(OcrLine(marked));
        Assert.Equal(expected.Replace("_", string.Empty, StringComparison.Ordinal), string.Join(' ', words.Select(w => w.Text)));
    }

    [Fact]
    public void One_narrow_mark_read_as_two_letters_is_one_sign()
    {
        var words = OcrLine("nach SS_ 5 Abs. 2").ToArray();
        words[1] = words[1] with { Box = new RectD(words[1].Box.Left + (2 * Char) - (0.7 * Digit), words[1].Box.Top, 0.7 * Digit, words[1].Box.Height) };
        Assert.Equal("§", SectionSignCorrector.Correct(words)[1].Text);
    }

    [Fact]
    public void Unread_ink_becomes_a_sign_or_disappears()
    {
        var unread = SectionSignRules.Unread;
        Assert.Equal("nach § 12 gilt", string.Join(' ', SectionSignCorrector.Correct(OcrLine($"nach {unread}_ 12 gilt")).Select(w => w.Text)));
        Assert.Equal("die §§ 3 ff.", string.Join(' ', SectionSignCorrector.Correct(OcrLine($"die {unread}{unread} 3 ff.")).Select(w => w.Text)));
        Assert.Equal("nach 12 gilt", string.Join(' ', SectionSignCorrector.Correct(OcrLine($"nach {unread} 12 gilt")).Select(w => w.Text)));
    }

    [Fact]
    public void The_section_sign_of_the_layer_wins_over_the_look_alike_of_the_ocr()
    {
        var layer = new SyntheticPageBuilder().Line("siehe § 12 dort", 50, 100).Build();
        var x = 50.0;
        var words = new List<OcrWord>();
        foreach (var t in new[] { "siehe", "S", "12", "dort" })
        {
            words.Add(new OcrWord(t, new RectD(x, 100, t.Length * Char, 12), 0));
            x += (t.Length + 1) * Char;
        }

        var merged = OcrTextMerger.Merge(layer, new SizeD(600, 800), words);
        Assert.Equal("siehe § 12 dort", merged.GetText(0, merged.ExcludedStart));
    }

    [Fact]
    public void A_misread_sign_only_the_layer_has_gets_its_reference_from_the_ocr()
    {
        // The OCR skipped the sign, the layer reads "S" and garbles the law.
        var layer = new SyntheticPageBuilder().Line("aus S 433 BCB.", 50, 100).Build();
        var words = new[]
        {
            new OcrWord("aus", new RectD(50, 100, 3 * Char, 12), 0),
            new OcrWord("433", new RectD(50 + (6 * Char), 100, 3 * Char, 12), 0),
            new OcrWord("BGB.", new RectD(50 + (10 * Char), 100, 4 * Char, 12), 0),
        };

        var merged = OcrTextMerger.Merge(layer, new SizeD(600, 800), words);
        Assert.Equal("aus § 433 BGB.", merged.GetText(0, merged.ExcludedStart));
        var sign = merged.Boxes[merged.Text.IndexOf('§', StringComparison.Ordinal)];
        Assert.Equal(50 + (4 * Char), sign.Left, 3);
    }

    // ------------------------------------------------------------------ ink the OCR left out

    [Theory]
    [InlineData(6, 0, 10, 1)] // one upright mark
    [InlineData(6, 7, 10, 2)] // two marks
    [InlineData(2, 0, 10, 0)] // too narrow: a bar
    [InlineData(6, 0, 4, 0)] // too low: a dash or bullet
    public void Upright_marks_before_a_number_are_found(int markWidth, int secondAt, int markHeight, int expected)
    {
        const int width = 200, height = 60;
        var image = new byte[width * height * 4];
        Array.Fill(image, (byte)255);
        void Fill(int x, int y, int w, int h)
        {
            for (var row = y; row < y + h; row++)
            {
                image.AsSpan(((row * width) + x) * 4, w * 4).Clear();
            }
        }

        var words = new[] { new OcrWord("aus", new RectD(20, 20, 20, 8), 0), new OcrWord("433", new RectD(65, 20, 18, 8), 0) };
        Fill(65, 20, 18, 8);
        Fill(46, 20, markWidth, markHeight);
        if (secondAt > 0)
        {
            Fill(46 + secondAt, 20, markWidth, markHeight);
        }

        var found = UnreadSignFinder.Find(words, image, width, height, 1);
        if (expected == 0)
        {
            Assert.Empty(found);
            return;
        }

        var sign = Assert.Single(found);
        Assert.Equal(new string(SectionSignRules.Unread, expected), sign.Text);
        Assert.Equal(46, sign.Box.Left, 3);
        Assert.Equal(30, sign.Box.Bottom, 3);
    }

    [Fact]
    public void An_empty_gap_and_gray_paper_give_no_sign()
    {
        var image = new byte[200 * 60 * 4];
        Array.Fill(image, (byte)190); // the same gray everywhere: no ink
        var words = new[] { new OcrWord("aus", new RectD(20, 20, 20, 8), 0), new OcrWord("433", new RectD(65, 20, 18, 8), 0) };
        Assert.Empty(UnreadSignFinder.Find(words, image, 200, 60, 1));
    }

    private static RawPageText Raw(PageText text) => new(0, text.Text, text.Boxes, text.Metrics, IsScanWithTextLayer: true);

    private static RawPageText Corrected(string line) => SectionSignCorrector.Correct(Raw(new SyntheticPageBuilder().Line(line, 50, 100).Build()));

    private static string Copied(RawPageText raw)
    {
        var text = raw.ToPageText();
        return text.GetText(0, text.ExcludedStart);
    }

    /// <summary>
    /// OCR words of one line with ink boxes: all stand on the baseline, "_" behind a word lets it reach 30 % below like a
    /// section sign (and is not part of its text).
    /// </summary>
    private static List<OcrWord> OcrLine(string marked)
    {
        var words = new List<OcrWord>();
        var x = 50.0;
        foreach (var token in marked.Split(' '))
        {
            var text = token.TrimEnd('_');
            var descent = text.Length < token.Length ? 0.3 * Digit : 0;
            words.Add(new OcrWord(text, new RectD(x, 100, text.Length * Char, Digit + descent), 0));
            x += (text.Length * Char) + Space;
        }

        return words;
    }
}
