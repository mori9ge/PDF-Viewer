using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>Character formats in text boxes: styled text operations, mixed-style layout, paths per color, runs format.</summary>
public class StyledTextTests
{
    private static readonly TextStyle Normal = new(12, TextBoxFont.Helvetica, new AnnotationColor(0, 0, 0));
    private static readonly TextStyle Bold = Normal with { Font = TextBoxFont.HelveticaBold };
    private static readonly TextStyle RedBig = new(24, TextBoxFont.Helvetica, new AnnotationColor(255, 0, 0));

    [Fact]
    public void Style_changes_only_the_selected_passage()
    {
        var text = StyledText.Plain("Normal fett Rest", Normal);
        Assert.True(text.IsUniform);
        var styled = text.ApplyStyle(7, 11, s => s.With(bold: true));
        Assert.Equal(new[] { 7, 4, 5 }, styled.Runs.Select(r => r.Length));
        Assert.Equal(Bold, styled.StyleAt(8));
        Assert.Equal(Normal, styled.StyleAt(6));
        Assert.Equal(Normal, styled.StyleAt(11));
        Assert.Equal(TextBoxFont.HelveticaBoldOblique, styled.ApplyStyle(0, 16, s => s.With(italic: true)).StyleAt(8).Font);
        Assert.Equal(TextBoxFont.HelveticaOblique, styled.ApplyStyle(0, 16, s => s.With(italic: true)).StyleAt(0).Font);

        // Taking the format back merges the runs again.
        Assert.True(styled.ApplyStyle(7, 11, s => s.With(bold: false)).IsUniform);
    }

    [Fact]
    public void Inserted_text_takes_the_given_style_and_removal_keeps_the_rest()
    {
        var styled = StyledText.Plain("ab", Normal).ApplyStyle(1, 2, _ => Bold);
        var typed = styled.Replace(2, 0, "cd", styled.StyleBefore(2));
        Assert.Equal("abcd", typed.Text);
        Assert.Equal(Bold, typed.StyleAt(3)); // continues the bold passage
        var replaced = typed.Replace(1, 2, "X", RedBig);
        Assert.Equal("aXd", replaced.Text);
        Assert.Equal(new[] { Normal, RedBig, Bold }, Enumerable.Range(0, 3).Select(replaced.StyleAt));
        var empty = replaced.Replace(0, 3, string.Empty, Normal);
        Assert.Equal(0, empty.Length);
        Assert.Equal(Normal, empty.FirstStyle);
        Assert.Equal(Bold, empty.ApplyStyle(0, 0, _ => Bold).FirstStyle); // the style of what will be typed
        Assert.Equal(Normal, StyledText.Plain("x", Normal).StyleBefore(0));
    }

    [Fact]
    public void Line_breaks_convert_with_their_styles()
    {
        var text = StyledText.Plain("a\nb", Normal).ApplyStyle(2, 3, _ => Bold);
        var crlf = text.ToCrLf();
        Assert.Equal("a\r\nb", crlf.Text);
        Assert.Equal(Bold, crlf.StyleAt(3));
        Assert.Equal(text, crlf.NormalizeNewlines());
        Assert.Equal("a\nb\nc", StyledText.Plain("a\rb\r\nc", Normal).NormalizeNewlines().Text);
        Assert.Same(text, text.NormalizeNewlines());
    }

    [Fact]
    public void Runs_survive_serialization()
    {
        var text = StyledText.Plain("Grüße fett €", Normal).ApplyStyle(6, 10, _ => Bold).ApplyStyle(11, 12, _ => RedBig);
        var serialized = text.SerializeRuns();
        Assert.Equal("6,12,0,000000;4,12,1,000000;1,12,0,000000;1,24,0,FF0000", serialized);
        Assert.Equal(text, StyledText.ParseRuns(text.Text, serialized, Normal));
        Assert.Null(StyledText.ParseRuns("kurz", serialized, Normal)); // lengths do not match
        Assert.Null(StyledText.ParseRuns(text.Text, "x,y", Normal));
        Assert.Equal(StyledText.Create("abc", new[] { new TextRun(1, Bold) }, Normal), StyledText.Create("abc", new[] { new TextRun(3, Bold) }, Normal));
    }

    [Fact]
    public void Lines_get_the_height_of_their_largest_size()
    {
        // "klein GROSS" on one line, "klein" on the next: line 1 is 24 pt high, line 2 12 pt.
        var text = StyledText.Plain("klein GROSS\nklein", Normal).ApplyStyle(6, 11, _ => RedBig);
        var layout = TextBoxLayout.Create(text, 400);
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(24 * TextBoxLayout.LineHeightFactor, layout.Lines[0].Height, 6);
        Assert.Equal(12 * TextBoxLayout.LineHeightFactor, layout.Lines[1].Height, 6);
        Assert.Equal(layout.Lines[0].Bottom, layout.Lines[1].Top, 6);
        Assert.Equal(layout.LineTop(0) + (24 * StandardFontMetrics.Ascent / 1000), layout.Baseline(0), 6);
        Assert.Equal((2 * TextBoxLayout.Padding) + ((24 + 12) * TextBoxLayout.LineHeightFactor), layout.ContentHeight, 6);
        var widthNormal = "klein ".Sum(c => StandardFontMetrics.Width(c, TextBoxFont.Helvetica)) * 12 / 1000.0;
        Assert.Equal(TextBoxLayout.Padding + widthNormal, layout.CaretX(6), 6);

        // Hit test and caret use the line heights.
        Assert.Equal(1, layout.LineOf(layout.HitTest(new PointD(10, layout.Lines[1].Top + 1))));
        Assert.Equal(layout.Lines[1].Height, layout.CaretRect(13).Height, 6);

        // Glyphs carry their style.
        var glyphs = layout.Glyphs().ToList();
        Assert.Equal(RedBig, glyphs.First(g => g.Char == 'G').Style);
        Assert.Equal(Normal, glyphs.First(g => g.Char == 'k').Style);
    }

    [Fact]
    public void Paths_are_grouped_by_color_and_sized_per_glyph()
    {
        var square = new GlyphOutline(new[] { new PathCommand(PathVerb.MoveTo, new PointD(0, 0)), new PathCommand(PathVerb.LineTo, new PointD(0, 1)), new PathCommand(PathVerb.Close, default) });
        var outlines = new GlyphOutlineSet(Enum.GetValues<TextBoxFont>().SelectMany(f => new[] { 'a', 'b' }.Select(c => (f, c))).ToDictionary(k => k, _ => square));
        var content = StyledText.Plain("aab", Normal).ApplyStyle(2, 3, _ => RedBig);
        var box = new TextBoxAnnotation(1, Normal.Color, new RectD(0, 0, 200, 80), "aab", 12).WithContent(content);
        var groups = TextBoxPaths.Build(box, outlines);
        Assert.Equal(new[] { Normal.Color, RedBig.Color }, groups.Select(g => g.Color));
        Assert.Equal(6, groups[0].Commands.Count);
        var smallHeight = groups[0].Commands[0].P1.Y - groups[0].Commands[1].P1.Y;
        var bigHeight = groups[1].Commands[0].P1.Y - groups[1].Commands[1].P1.Y;
        Assert.Equal(12, smallHeight, 6);
        Assert.Equal(24, bigHeight, 6);
    }

    [Fact]
    public void Box_keeps_formats_and_whole_box_changes_reach_every_passage()
    {
        var content = StyledText.Plain("ab", Normal).ApplyStyle(1, 2, _ => RedBig);
        var box = new TextBoxAnnotation(1, default, new RectD(0, 0, 100, 40), string.Empty, 18).WithContent(content);
        Assert.True(box.HasMixedStyles);
        Assert.Equal(content, box.Content);
        Assert.Equal(12, box.FontSize); // base style = first character
        var bold = box.WithStyle(s => s.With(bold: true));
        Assert.All(bold.Content.Runs, r => Assert.True(r.Style.IsBold));
        Assert.Equal(24, bold.Content.StyleAt(1).FontSize); // sizes kept
        var red = (TextBoxAnnotation)box.WithColor(RedBig.Color);
        Assert.True(red.Content.Runs.All(r => r.Style.Color == RedBig.Color));
        Assert.False(box.WithText("neu").HasMixedStyles);
        Assert.Equal(box, new TextBoxAnnotation(1, default, new RectD(0, 0, 100, 40), string.Empty, 18).WithContent(content)); // value equality
    }
}
