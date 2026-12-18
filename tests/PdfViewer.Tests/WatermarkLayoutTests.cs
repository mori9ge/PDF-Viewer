using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// Synthetic pages with the problems of watermarked PDFs: huge diagonal watermark boxes, watermark characters in the
/// content stream between body lines, rotated margin text, pseudo-bold duplicates and two columns.
/// </summary>
public class WatermarkLayoutTests
{
    private const double X0 = 50;
    private const double Y0 = 80;
    private const double Advance = 14; // 10 pt text, 12 pt loose boxes, 2 pt leading

    private static readonly string[] Body = Enumerable.Range(1, 12).Select(i => $"Zeile {i:00} mit etwas Fliesstext zum Markieren").ToArray();

    /// <summary>Body lines with the watermark after <paramref name="watermarkAfterLine"/> in content order.</summary>
    private static PageText Build(int watermarkAfterLine = 5, bool margin = true, bool duplicateLine = false, bool generatedBreaks = true)
    {
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < Body.Length; i++)
        {
            b.Line(Body[i], X0, Y0 + (i * Advance));
            if (duplicateLine && i == 7)
            {
                b.Line(Body[i], X0 + 0.35, Y0 + (i * Advance));
            }

            if (generatedBreaks)
            {
                b.Break();
            }

            if (i == watermarkAfterLine)
            {
                // 90 pt diagonal watermark crossing all body lines.
                b.Diagonal("VERTRAULICH", 60, Y0 + (Body.Length * Advance) + 40, fontSize: 90);
                if (generatedBreaks)
                {
                    b.Break();
                }
            }
        }

        if (margin)
        {
            b.Vertical("Randnotiz gedreht", 560, 400, reading: 270, fontSize: 8);
        }

        return b.Build();
    }

    private static PointD LinePoint(int line, int col, double fraction = 0.5) =>
        new(X0 + ((col + fraction) * SyntheticPageBuilder.CharWidth(10)), Y0 + (line * Advance) + 6);

    private static string Drag(PageText text, PointD from, PointD to)
    {
        var model = new SelectionModel();
        var a = text.HitTest(from)!.Value;
        model.Start(new TextPosition(0, a.Caret), a.Stream);
        var f = text.HitTest(to, stream: model.Stream)!.Value;
        model.ExtendTo(new TextPosition(0, f.Caret));
        return SelectionText.Build(model, _ => text);
    }

    [Fact]
    public void Huge_watermark_boxes_do_not_merge_lines()
    {
        var text = Build();

        Assert.Equal(Body.Length + 1, text.Lines.Count); // body lines + the margin note
        Assert.Equal(Body.Length, text.Streams[0].LineCount);
        for (var i = 0; i < Body.Length; i++)
        {
            var line = text.Lines[i];
            Assert.Equal(Body[i], text.GetText(line.Start, line.End));
            Assert.InRange(line.Height, 11.9, 12.1); // band of the body text, not of the watermark
        }
    }

    [Fact]
    public void Line_selection_returns_exactly_that_line()
    {
        var text = Build();
        var model = new SelectionModel();
        var hit = text.HitTest(LinePoint(6, 3))!.Value;

        model.SelectLine(0, text, text.ReadingPositionOf(hit.CharIndex));

        Assert.Equal(Body[6], SelectionText.Build(model, _ => text));
        var rect = Assert.Single(model.GetPageRects(0, text));
        Assert.Equal(Y0 + (6 * Advance), rect.Top, 3);
        Assert.Equal(12, rect.Height, 3);
    }

    [Fact]
    public void Watermark_between_lines_in_content_order_is_not_selected()
    {
        // The watermark sits between line 5 and 6 in the content stream; drag across that boundary.
        var text = Build(watermarkAfterLine: 5);

        var copied = Drag(text, LinePoint(4, 0, 0), LinePoint(7, Body[7].Length - 1, 1));

        Assert.Equal(string.Join(" ", Body[4..8]), copied);
        Assert.DoesNotContain("VERTRAULICH", copied, StringComparison.Ordinal);
    }

    [Fact]
    public void Hit_test_on_body_text_under_the_watermark_hits_body()
    {
        var text = Build();

        // Points on body characters that lie inside watermark boxes.
        for (var line = 0; line < Body.Length; line++)
        {
            for (var col = 0; col < 40; col += 3)
            {
                var hit = text.HitTest(LinePoint(line, col), maxDistance: 0.5);
                Assert.NotNull(hit);
                Assert.Equal(CharClassification.Body, text.Classes[hit.Value.CharIndex]);
                Assert.Equal(0, hit.Value.Stream);
            }
        }
    }

    [Fact]
    public void Excluded_characters_follow_all_streams_and_mapping_is_bijective()
    {
        var text = Build(duplicateLine: true);

        Assert.True(text.ExcludedStart < text.Length);
        for (var p = 0; p < text.Length; p++)
        {
            Assert.Equal(p, text.ReadingPositionOf(text.CharAt(p)));
            var cls = text.Classes[text.CharAt(p)];
            Assert.Equal(p >= text.ExcludedStart, cls.IsExcluded());
        }

        Assert.Equal(-1, text.StreamIndexOfPosition(text.ExcludedStart));
        Assert.Equal(-1, text.LineIndexOfPosition(text.ExcludedStart));
    }

    [Fact]
    public void Rotated_margin_text_is_its_own_stream()
    {
        var text = Build();

        Assert.Equal(2, text.Streams.Count);
        var margin = text.Streams[1];
        Assert.Equal(TextOrientation.Rotated270, margin.Orientation);
        Assert.Equal(1, margin.LineCount);
        Assert.Equal("Randnotiz gedreht", text.GetText(margin.Start, margin.End));
    }

    [Fact]
    public void Main_stream_is_preferred_within_tolerance_and_margin_text_is_hit_beyond()
    {
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < 6; i++)
        {
            b.Line("body text body text", 50, 50 + (i * 14));
        }

        // Margin text 2 pt right of the body lines' end.
        var bodyRight = 50 + (19 * SyntheticPageBuilder.CharWidth(10));
        b.Vertical("note", bodyRight + 2, 120, reading: 270);
        var text = b.Build();

        var between = text.HitTest(new PointD(bodyRight + 1, 55))!.Value;
        Assert.Equal(0, between.Stream); // main stream char is within 3 pt

        var onNote = text.HitTest(new PointD(bodyRight + 2 + 6, 110))!.Value;
        Assert.Equal(1, onNote.Stream); // no main stream char within 3 pt
    }

    [Fact]
    public void Drag_from_body_into_margin_text_stays_in_body()
    {
        var text = Build();

        var copied = Drag(text, LinePoint(2, 0, 0), new PointD(565, 300));

        Assert.DoesNotContain("Randnotiz", copied, StringComparison.Ordinal);
        Assert.StartsWith(Body[2], copied, StringComparison.Ordinal);
    }

    [Fact]
    public void Drag_inside_margin_text_stays_in_margin_text()
    {
        var text = Build();

        // Start on the margin note (reads bottom to top from y = 400), drag far into the body.
        var copied = Drag(text, new PointD(564, 398), LinePoint(3, 10));

        Assert.False(string.IsNullOrEmpty(copied));
        Assert.StartsWith("Rand", copied, StringComparison.Ordinal);
        Assert.DoesNotContain("Zeile", copied, StringComparison.Ordinal);
    }

    [Fact]
    public void Pseudo_bold_duplicates_are_copied_once()
    {
        var text = Build(duplicateLine: true);
        var model = new SelectionModel();
        var hit = text.HitTest(LinePoint(7, 2))!.Value;

        model.SelectLine(0, text, text.ReadingPositionOf(hit.CharIndex));

        Assert.Equal(Body[7], SelectionText.Build(model, _ => text));
        Assert.Equal(Body.Length + 1, text.Lines.Count);
    }

    [Fact]
    public void Select_all_copies_body_in_order_without_watermark_or_margin_text()
    {
        var text = Build(duplicateLine: true);
        var model = new SelectionModel();

        model.SelectAll(1);

        Assert.Equal(string.Join(" ", Body), SelectionText.Build(model, _ => text)); // equal lines: one paragraph
    }

    [Fact]
    public void Search_does_not_find_watermark_text()
    {
        var text = Build();

        Assert.Empty(TextSearch.FindInPage(0, text, "VERTRAULICH"));
        Assert.Single(TextSearch.FindInPage(0, text, "Zeile 07"));
        Assert.Single(TextSearch.FindInPage(0, text, "Randnotiz"));
    }

    [Fact]
    public void Two_columns_with_watermark_keep_rows_and_split_highlights_at_the_gap()
    {
        var b = new SyntheticPageBuilder();
        for (var i = 0; i < 10; i++)
        {
            b.Line($"links {i} text", 50, 80 + (i * 14));
            b.Line($"rechts {i} text", 320, 80 + (i * 14));
            if (i == 4)
            {
                b.Diagonal("ENTWURF", 80, 300, fontSize: 100);
            }
        }

        var text = b.Build();

        // The wide gutter splits every row into a left and a right line (same row, same band).
        Assert.Equal(20, text.Lines.Count);
        var left = text.Lines[6];
        var right = text.Lines[7];
        Assert.Equal("links 3 text", text.GetText(left.Start, left.End));
        Assert.Equal("rechts 3 text", text.GetText(right.Start, right.End));
        Assert.Equal(left.Row, right.Row);
        Assert.Equal("links 3 text\trechts 3 text", text.GetText(left.Start, right.End));
        Assert.Equal(2, text.GetRangeRects(left.Start, right.End).Count);

        // Hit testing picks the line under the pointer, not the first line of the row.
        var hit = text.HitTest(new PointD(330, 80 + (3 * 14) + 6))!.Value;
        Assert.Equal(7, hit.LineIndex);
    }

    [Fact]
    public void Line_bands_use_median_edges_and_never_overlap()
    {
        // OCR-like: every word with its own font size; line pitch 13 pt at about 9-11 pt text.
        var b = new SyntheticPageBuilder();
        var sizes = new[] { 9.0, 9.5, 11.0, 8.5 };
        for (var i = 0; i < 8; i++)
        {
            var x = 50.0;
            for (var w = 0; w < 4; w++)
            {
                var fs = sizes[(i + w) % sizes.Length];
                var word = $"wort{w} ";
                var top = 80 + (i * 13) + (10 - fs); // common baseline
                b.Line(word, x, top, fs);
                x += word.Length * SyntheticPageBuilder.CharWidth(fs);
            }
        }

        var text = b.Build();

        Assert.Equal(8, text.Lines.Count);
        for (var i = 1; i < text.Lines.Count; i++)
        {
            Assert.True(text.Lines[i].V0 >= text.Lines[i - 1].V1 - 1e-9, $"line {i} overlaps line {i - 1}");
        }
    }

    [Fact]
    public void Superscripts_and_mixed_sizes_stay_on_their_line_next_to_a_watermark()
    {
        var b = new SyntheticPageBuilder()
            .Line("Formel E = mc", 50, 100)
            .Line("2", 50 + (13 * 6), 96, fontSize: 6) // superscript
            .Line(" und Text", 50 + (14 * 6), 100)
            .Line("naechste Zeile", 50, 114)
            .Line("dritte Zeile hier", 50, 128)
            .Diagonal("MUSTER", 40, 200, fontSize: 80);
        var text = b.Build();

        Assert.Equal(3, text.Lines.Count);
        Assert.Equal("Formel E = mc2 und Text", text.GetText(text.Lines[0].Start, text.Lines[0].End));
    }
}
