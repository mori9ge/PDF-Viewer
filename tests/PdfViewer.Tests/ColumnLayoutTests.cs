using PdfViewer.Core;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>Column detection (decision 102): lines, selection and copying follow text columns instead of running across them.</summary>
public class ColumnLayoutTests
{
    private static readonly string[] OtherColumnWords = { "Raub", "Mittaeter", "Anstifter", "Gehilfe", "Dietrich", "Uebersicht", "Hinweis" };

    [Fact]
    public void Copying_the_page_gives_the_columns_one_after_the_other()
    {
        var text = ColumnPage.Build().Build();

        Assert.Equal(ColumnPage.ExpectedText, text.GetText(0, text.ExcludedStart));
        Assert.Single(text.Streams);
        Assert.Equal(7, text.Streams[0].BlockCount); // heading, five columns, footer
    }

    [Fact]
    public void Every_line_stays_in_its_column()
    {
        var text = ColumnPage.Build().Build();

        for (var c = 0; c < ColumnPage.Paragraphs.Length; c++)
        {
            var expected = ColumnPage.ColumnLines(c);
            var lines = text.Lines.Where(l => l.Bounds.Left >= ColumnPage.ColumnLeft(c) - 1 && l.Bounds.Right <= ColumnPage.ColumnRight(c) + 1).ToList();
            Assert.Equal(expected, lines.Select(l => text.GetText(l.Start, l.End)));
        }
    }

    [Fact]
    public void Dragging_from_column_one_into_column_two_selects_the_rest_of_one_and_the_start_of_two()
    {
        var text = ColumnPage.Build().Build();
        var anchor = text.HitTest(ColumnPage.CharCenter(0, 2, 0))!.Value; // start of the third line of column 1
        var focus = text.HitTest(ColumnPage.CharCenter(1, 1, 17))!.Value; // end of the second line of column 2

        var selected = text.GetText(Math.Min(anchor.Caret, focus.Caret), Math.Max(anchor.Caret, focus.Caret));

        var col1 = ColumnPage.ColumnLines(0);
        var col2 = ColumnPage.ColumnLines(1);
        Assert.StartsWith(col1[2], selected, StringComparison.Ordinal);
        Assert.Contains(ColumnPage.Paragraphs[0][1], selected, StringComparison.Ordinal);
        Assert.EndsWith(col2[0] + " " + col2[1], selected, StringComparison.Ordinal);
        Assert.All(OtherColumnWords, w => Assert.DoesNotContain(w, selected, StringComparison.Ordinal));

        // The highlight covers only the two columns.
        var rects = text.GetRangeRects(Math.Min(anchor.Caret, focus.Caret), Math.Max(anchor.Caret, focus.Caret));
        Assert.All(rects, r => Assert.True(r.Right <= ColumnPage.ColumnRight(1) + 1, $"{r} reaches beyond column 2"));
        Assert.Contains(rects, r => r.Left >= ColumnPage.ColumnLeft(1) - 1);
    }

    [Fact]
    public void Hit_test_finds_the_column_under_the_pointer()
    {
        var text = ColumnPage.Build().Build();

        // Same height in every column: the line of the column under the pointer.
        for (var c = 0; c < ColumnPage.Paragraphs.Length; c++)
        {
            var hit = text.HitTest(ColumnPage.CharCenter(c, 1, 3))!.Value;
            Assert.Equal(ColumnPage.ColumnLines(c)[1], text.GetText(text.Lines[hit.LineIndex].Start, text.Lines[hit.LineIndex].End));
        }

        // In the gutter: the nearer column.
        var gutterNearTwo = ColumnPage.CharCenter(1, 1, 0) with { X = ColumnPage.ColumnLeft(1) - 3 };
        var near = text.HitTest(gutterNearTwo)!.Value;
        Assert.Equal(ColumnPage.ColumnLines(1)[1], text.GetText(text.Lines[near.LineIndex].Start, text.Lines[near.LineIndex].End));
    }

    [Fact]
    public void Columns_of_a_scan_with_shifted_baselines_and_word_sizes_stay_apart()
    {
        // OCR text layer: every column slightly lower than the previous one, every word with its own font size.
        var b = new SyntheticPageBuilder();
        var sizes = new[] { 9.0, 10.5, 9.5, 11.0, 10.0 };
        var columnWords = new List<string>[ColumnPage.Paragraphs.Length];
        for (var c = 0; c < ColumnPage.Paragraphs.Length; c++)
        {
            columnWords[c] = new List<string>();
            var y = 100 + (c * 4.3);
            var n = 0;
            foreach (var line in ColumnPage.ColumnLines(c))
            {
                var x = ColumnPage.ColumnLeft(c);
                foreach (var word in line.Split(' '))
                {
                    var fs = sizes[n++ % sizes.Length];
                    b.Line(word + " ", x, y + (10 - fs), fs);
                    x += (word.Length + 1) * SyntheticPageBuilder.CharWidth(10);
                    columnWords[c].Add(word);
                }

                y += ColumnPage.Pitch;
            }
        }

        var text = b.Build();
        var copied = text.GetText(0, text.ExcludedStart).Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(columnWords.SelectMany(w => w), copied);
    }

    [Fact]
    public void Column_heads_reaching_into_the_gutter_stay_with_their_columns()
    {
        // Heads as wide as the column, above a rule gap: wider than the text below, so they reach into its gutters.
        var heads = new[] { "Unmittelbarer Tat", "Mittelbarer Taeter", "Mittaeterschaft ab", "Anstiftung zur Tat", "Beihilfe zur Tat" };
        var b = new SyntheticPageBuilder();
        for (var c = 0; c < heads.Length; c++)
        {
            b.Line(heads[c], ColumnPage.ColumnLeft(c), 76);
            var y = ColumnPage.Top;
            foreach (var paragraph in ColumnPage.Paragraphs[c])
            {
                foreach (var line in ColumnPage.Wrap(paragraph, ColumnPage.Width))
                {
                    b.Line(line, ColumnPage.ColumnLeft(c), y);
                    y += ColumnPage.Pitch;
                }

                y += ColumnPage.Pitch;
            }
        }

        var text = b.Build();

        var expected = string.Join(Environment.NewLine, Enumerable.Range(0, heads.Length).SelectMany(c => ColumnPage.Paragraphs[c].Prepend(heads[c])));
        Assert.Equal(expected, text.GetText(0, text.ExcludedStart));
    }

    [Fact]
    public void Narrow_justified_column_with_wide_word_gaps_stays_one_column()
    {
        // Two columns whose word gaps (up to 3 line heights) differ from line to line.
        var b = new SyntheticPageBuilder();
        var rnd = new Random(7);
        var expected = new List<string>[2];
        for (var c = 0; c < 2; c++)
        {
            expected[c] = new List<string>();
            for (var i = 0; i < 12; i++)
            {
                var x = 50 + (c * 260);
                foreach (var word in new[] { $"w{c}a{i}", $"w{c}b{i}", $"w{c}c{i}" })
                {
                    b.Line(word, x, 100 + (i * 14));
                    expected[c].Add(word);
                    x += (word.Length * 6) + 6 + rnd.Next(0, 30);
                }

                b.Line("end", 50 + (c * 260) + 180, 100 + (i * 14)); // justified right edge
                expected[c].Add("end");
            }
        }

        var text = b.Build();
        var copied = text.GetText(0, text.ExcludedStart).Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(expected[0].Concat(expected[1]), copied);
        Assert.Equal(2, text.Streams[0].BlockCount);
    }

    [Fact]
    public void A_table_of_single_line_cells_keeps_its_rows()
    {
        // Label | description: wide enough for columns, but one entry per line (most lines end early).
        var labels = new[] { "Ein sehr langer Begriff", "Kurz", "Name", "Ort", "Datum", "Ein weiterer Begriff", "Rolle", "Akte" };
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < labels.Length; i++)
        {
            b.Line(labels[i], 50, 100 + (i * 14)).Line($"Wert {i} der Zeile", 260, 100 + (i * 14));
        }

        var text = b.Build();

        Assert.Equal(1, text.Streams[0].BlockCount);
        Assert.StartsWith("Ein sehr langer Begriff\tWert 0 der Zeile" + Environment.NewLine + "Kurz\tWert 1", text.GetText(0, text.ExcludedStart), StringComparison.Ordinal);
    }

    [Fact]
    public void Single_column_text_has_one_block_and_the_same_layout_as_without_detection()
    {
        var b = new SyntheticPageBuilder();
        b.Line("Ueberschrift", 50, 60);
        for (var i = 0; i < 20; i++)
        {
            b.Line($"Zeile {i} eines Absatzes mit etwas Text und noch mehr Woertern", 50, 100 + (i * 14) + (i / 5 * 14));
        }

        var with = b.Build();
        var without = b.Build(TextLayoutOptions.Default with { ColumnMinChars = 0 });

        Assert.Equal(1, with.Streams[0].BlockCount);
        Assert.Equal(without.GetText(0, without.ExcludedStart), with.GetText(0, with.ExcludedStart));
        Assert.Equal(Enumerable.Range(0, without.Length).Select(without.CharAt), Enumerable.Range(0, with.Length).Select(with.CharAt));
    }

    [Fact]
    public void Detection_can_be_turned_off()
    {
        var text = ColumnPage.Build().Build(TextLayoutOptions.Default with { ColumnMinChars = 0 });

        Assert.Equal(1, text.Streams[0].BlockCount);
        Assert.NotEqual(ColumnPage.ExpectedText, text.GetText(0, text.ExcludedStart));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Columns_on_a_rotated_page(int rotation)
    {
        var upright = ColumnPage.Build().Build();
        var boxes = upright.Boxes.Select(box => box.HasBox ? CharBox.FromRect(SyntheticPage.Rotate(box.ToRect(), rotation)) : box).ToArray();
        var rotated = new PageText(0, upright.Text, boxes);

        Assert.Equal(ColumnPage.ExpectedText, rotated.GetText(0, rotated.ExcludedStart));
    }

    [Fact]
    public void Table_rule_glyphs_in_the_gutter_do_not_join_the_columns()
    {
        // An OCR layer that read the vertical table rules as '|' on every line.
        var b = ColumnPage.Build();
        for (var i = 0; i < 8; i++)
        {
            b.Line("|", ColumnPage.ColumnRight(0) + 9, ColumnPage.Top + (i * ColumnPage.Pitch));
        }

        var text = b.Build();
        var copied = text.GetText(0, text.ExcludedStart);

        Assert.Equal(ColumnPage.ExpectedText, copied);
        Assert.Equal(8, text.Classes.Count(c => c == CharClassification.TableRule));
    }
}
