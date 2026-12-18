using System.Diagnostics;
using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

public class PageTextTests
{
    private static readonly string[] ThreeLines = { "Hello world", "second line", "end" };

    [Fact]
    public void Lines_are_detected_in_reading_order()
    {
        var text = SyntheticPage.Build(ThreeLines);

        Assert.Equal(TextOrientation.Normal, text.Orientation);
        Assert.Equal(3, text.Lines.Count);
        Assert.True(text.HasText);
        Assert.Equal("Hello world", text.GetText(text.Lines[0].Start, text.Lines[0].End));
        Assert.Equal("second line", text.GetText(text.Lines[1].Start, text.Lines[1].End));
        Assert.Equal("end", text.GetText(text.Lines[2].Start, text.Lines[2].End));
    }

    [Fact]
    public void Characters_without_box_stay_attached_to_their_line()
    {
        var text = SyntheticPage.Build(ThreeLines);

        // "\r\n" follows the last char of line 0 in reading order and belongs to line 0.
        var line0 = text.Lines[0];
        Assert.Equal('\r', text.Text[text.CharAt(line0.End - 2)]);
        Assert.Equal('\n', text.Text[text.CharAt(line0.End - 1)]);
        Assert.Equal(line0.End, text.Lines[1].Start);
        Assert.Equal(text.Length, text.Lines[^1].End);
    }

    [Fact]
    public void Content_order_differing_from_visual_order_is_sorted()
    {
        // Line 2 comes first in the content stream, and words within line 1 are reversed.
        var boxes = new List<CharBox>();
        var chars = new List<char>();
        void Add(string s, double x, double y)
        {
            foreach (var c in s)
            {
                chars.Add(c);
                boxes.Add(CharBox.FromRect(new RectD(x, y, 6, 12)));
                x += 6;
            }
        }

        Add("bottom", 50, 100);
        Add("right", 50 + (6 * 6), 50);
        Add("left ", 50, 50);
        var text = new PageText(0, new string(chars.ToArray()), boxes.ToArray());

        Assert.Equal(2, text.Lines.Count);
        Assert.Equal("left right" + Environment.NewLine + "bottom", text.GetText(0, text.Length));
    }

    [Fact]
    public void Superscript_and_mixed_heights_stay_on_one_line()
    {
        var boxes = new[]
        {
            CharBox.FromRect(new RectD(50, 50, 6, 12)),
            CharBox.FromRect(new RectD(56, 50, 6, 12)),
            CharBox.FromRect(new RectD(62, 46, 4, 8)), // superscript, overlaps 4 of its 8 units
            CharBox.FromRect(new RectD(70, 44, 10, 20)), // large letter
        };
        var text = new PageText(0, "ab2X", boxes);

        Assert.Single(text.Lines);
    }

    [Fact]
    public void HitTest_finds_character_and_caret_side()
    {
        var text = SyntheticPage.Build(ThreeLines);

        var left = text.HitTest(SyntheticPage.CharCenter(1, 3, fraction: 0.2))!.Value;
        var right = text.HitTest(SyntheticPage.CharCenter(1, 3, fraction: 0.8))!.Value;

        Assert.Equal('o', text.Text[left.CharIndex]); // "second" -> index 3 = 'o'
        Assert.Equal(0, left.Distance);
        Assert.Equal(1, left.LineIndex);
        Assert.Equal(left.Caret + 1, right.Caret);
    }

    [Fact]
    public void HitTest_between_lines_picks_the_nearer_line()
    {
        var text = SyntheticPage.Build(ThreeLines);
        // Line 0 spans y 50..62, line 1 spans 66..78.
        var nearFirst = text.HitTest(new PointD(70, 63))!.Value;
        var nearSecond = text.HitTest(new PointD(70, 65))!.Value;

        Assert.Equal(0, nearFirst.LineIndex);
        Assert.Equal(1, nearSecond.LineIndex);
    }

    [Fact]
    public void HitTest_beyond_line_end_clamps_to_last_character()
    {
        var text = SyntheticPage.Build(ThreeLines);

        var hit = text.HitTest(new PointD(500, 56))!.Value;

        Assert.Equal('d', text.Text[hit.CharIndex]);
        Assert.Equal(text.ReadingPositionOf(hit.CharIndex) + 1, hit.Caret);
        Assert.True(hit.Distance > 300);
    }

    [Fact]
    public void HitTest_respects_tolerance()
    {
        var text = SyntheticPage.Build(ThreeLines);

        Assert.NotNull(text.HitTest(new PointD(52, 49), maxDistance: 2));
        Assert.Null(text.HitTest(new PointD(52, 40), maxDistance: 2));
        Assert.Null(text.HitTest(new PointD(400, 400), maxDistance: 2));
    }

    [Fact]
    public void HitTest_in_word_gap_hits_space()
    {
        var text = SyntheticPage.Build(new[] { "ab|cd" });

        var hit = text.HitTest(new PointD(SyntheticPage.X0 + 12 + 15, 56))!.Value;

        Assert.Equal('b', text.Text[hit.CharIndex]);
    }

    [Theory]
    [InlineData(90, TextOrientation.Rotated90)]
    [InlineData(180, TextOrientation.Rotated180)]
    [InlineData(270, TextOrientation.Rotated270)]
    [InlineData(0, TextOrientation.Normal)]
    public void Rotated_pages_detect_orientation_lines_and_hits(int rotation, TextOrientation expected)
    {
        var text = SyntheticPage.Build(ThreeLines, rotation);

        Assert.Equal(expected, text.Orientation);
        Assert.Equal(3, text.Lines.Count);
        Assert.Equal("Hello world second line end", text.GetText(0, text.Length)); // one paragraph

        var hit = text.HitTest(SyntheticPage.CharCenter(1, 2, rotation, 0.25))!.Value;
        Assert.Equal('c', text.Text[hit.CharIndex]);
        Assert.Equal(1, hit.LineIndex);

        var after = text.HitTest(SyntheticPage.CharCenter(1, 2, rotation, 0.75))!.Value;
        Assert.Equal(hit.Caret + 1, after.Caret);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Range_rects_cover_exactly_the_selected_characters(int rotation)
    {
        var text = SyntheticPage.Build(ThreeLines, rotation);
        var line1 = text.Lines[1];

        // "cond" = chars 2..5 of "second line"
        var rects = text.GetRangeRects(line1.Start + 2, line1.Start + 6);

        var expected = SyntheticPage.Rotate(new RectD(SyntheticPage.X0 + 12, SyntheticPage.Y0 + 16, 24, 12), rotation);
        var r = Assert.Single(rects);
        Assert.Equal(expected.Left, r.Left, 3);
        Assert.Equal(expected.Top, r.Top, 3);
        Assert.Equal(expected.Right, r.Right, 3);
        Assert.Equal(expected.Bottom, r.Bottom, 3);
    }

    [Fact]
    public void Empty_page_has_no_lines_and_no_hits()
    {
        var empty = PageText.Empty(3);

        Assert.False(empty.HasText);
        Assert.Empty(empty.Lines);
        Assert.Null(empty.HitTest(new PointD(10, 10)));
        Assert.Empty(empty.GetRangeRects(0, 10));
        Assert.Equal(string.Empty, empty.GetText(0, 10));
    }

    [Fact]
    public void Page_with_only_unpositioned_characters_offers_no_text()
    {
        var text = new PageText(0, "\r\n ", new[] { CharBox.None, CharBox.None, CharBox.None });

        Assert.False(text.HasText);
        Assert.Null(text.HitTest(new PointD(0, 0)));
    }

    [Fact]
    public void Word_and_line_ranges()
    {
        var text = SyntheticPage.Build(ThreeLines);
        var pos = text.ReadingPositionOf(text.Text.IndexOf("world", StringComparison.Ordinal) + 2);

        var (ws, we) = text.GetWordRange(pos);
        var (ls, le) = text.GetLineRange(pos);

        Assert.Equal("world", text.GetText(ws, we));
        Assert.Equal("Hello world", text.GetText(ls, le));
    }

    [Fact]
    public void Word_gaps_without_space_character_become_spaces()
    {
        // 8 pt gap (< 3 x line height): a word gap within the line.
        var text = new SyntheticPageBuilder().Line("ab", 50, 50).Line("cd", 50 + 12 + 8, 50).Build();

        Assert.Equal("ab cd", text.GetText(0, text.Length));
        Assert.Single(text.Lines);
    }

    [Fact]
    public void Very_large_gaps_split_a_row_into_lines_that_copy_with_a_tab()
    {
        // '|' is a 60 pt gap (5 x line height): two lines of the same row, joined by a tab when copied.
        var text = SyntheticPage.Build(new[] { "ab|cd", "next" });

        Assert.Equal(3, text.Lines.Count);
        Assert.Equal(text.Lines[0].Row, text.Lines[1].Row);
        Assert.Equal("ab\tcd" + Environment.NewLine + "next", text.GetText(0, text.Length));
        Assert.Equal("cd", text.GetText(text.Lines[1].Start, text.Lines[1].End));
    }

    [Fact]
    public void Generated_spaces_without_box_are_kept_once()
    {
        var text = SyntheticPage.Build(new[] { "two words" }, spacesHaveBoxes: false);

        Assert.Equal("two words", text.GetText(0, text.Length));
    }

    [Theory]
    [InlineData("Silben-", "trennung", "Silbentrennung")] // hyphenation: removed
    [InlineData("im SB-", "Markt", "im SB-Markt")] // compound with uppercase part: hyphen stays
    [InlineData("die Sach-", "und", "die Sach- und")] // elided part before a conjunction
    [InlineData("Seite 12 -", "Ende", "Seite 12 - Ende")] // a dash, not a hyphen
    public void Hyphen_at_the_end_of_a_joined_line(string first, string second, string expected)
    {
        var text = SyntheticPage.Build(new[] { first, second });

        Assert.Equal(expected, text.GetText(0, text.Length));
    }

    [Fact]
    public void Lines_of_a_paragraph_join_and_paragraph_ends_break()
    {
        var text = SyntheticPage.Build(new[]
        {
            "Ueberschrift", // short line followed by a full one: heading
            "Ein Absatz mit zwei Zeilen geht hier",
            "weiter bis zum Ende.", // short: last line of the paragraph
            "Der naechste Absatz faengt hier an und",
            "  eingerueckt beginnt ein neuer Absatz", // indented by two characters < 1 line height: continues
            "hat noch eine Zeile.",
        });

        Assert.Equal(
            string.Join(Environment.NewLine, "Ueberschrift", "Ein Absatz mit zwei Zeilen geht hier weiter bis zum Ende.", "Der naechste Absatz faengt hier an und eingerueckt beginnt ein neuer Absatz hat noch eine Zeile."),
            text.GetText(0, text.Length));
    }

    [Fact]
    public void A_line_after_a_margin_label_continues_below_but_a_label_row_starts_a_new_line()
    {
        var b = new SyntheticPageBuilder();
        b.Line("Problem:", 10, 100).Line("Einverstaendnis in den Gewahrsams-", 150, 100);
        b.Line("wechsel und noch etwas mehr Text bis zum", 150, 114);
        b.Line("Beispiel:", 10, 128).Line("Rand des Absatzes hier ganz am Ende.", 150, 128);
        var text = b.Build();

        Assert.Equal(
            "Problem:\tEinverstaendnis in den Gewahrsamswechsel und noch etwas mehr Text bis zum" + Environment.NewLine + "Beispiel:\tRand des Absatzes hier ganz am Ende.",
            text.GetText(0, text.ExcludedStart));
    }

    [Fact]
    public void Extra_vertical_space_or_indent_starts_a_new_paragraph()
    {
        var b = new SyntheticPageBuilder();
        b.Line("Erster Absatz mit einer vollen Zeile hier", 50, 100).Line("und noch einer vollen Zeile darunter", 50, 114);
        b.Line("Zweiter Absatz nach einer Leerzeile hier", 50, 142); // 28 pt instead of 14 pt pitch
        b.Line("Eingerueckt: dritter Absatz", 80, 156); // indented by 30 pt
        var text = b.Build();

        Assert.Equal(
            string.Join(Environment.NewLine, "Erster Absatz mit einer vollen Zeile hier und noch einer vollen Zeile darunter", "Zweiter Absatz nach einer Leerzeile hier", "Eingerueckt: dritter Absatz"),
            text.GetText(0, text.ExcludedStart));
    }

    [Fact]
    public void Large_gap_splits_highlight_into_segments()
    {
        // 10 chars gap > 1.5 * line height => separate rectangles (two columns).
        var text = SyntheticPage.Build(new[] { "left|right" });

        var rects = text.GetRangeRects(0, text.Length);

        Assert.Equal(2, rects.Count);
    }

    [Fact]
    public void HitTest_is_fast_on_dense_pages()
    {
        var lines = Enumerable.Range(0, 60).Select(i => new string('x', 120)).ToArray();
        var text = SyntheticPage.Build(lines);
        var rnd = new Random(1);

        var sw = Stopwatch.StartNew();
        const int n = 100_000;
        for (var i = 0; i < n; i++)
        {
            text.HitTest(new PointD(rnd.NextDouble() * 800, rnd.NextDouble() * 1100));
        }

        sw.Stop();
        var perHitMicroseconds = sw.Elapsed.TotalMilliseconds * 1000 / n;
        Assert.True(perHitMicroseconds < 50, $"{perHitMicroseconds:F2} µs per hit test");
    }
}
