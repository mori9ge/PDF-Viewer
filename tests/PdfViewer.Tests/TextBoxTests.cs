using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>G4: text box layout (the one shared logic), metrics, geometry, grips, rotation, tool modes, undo.</summary>
public class TextBoxTests
{
    private static readonly RectD Page = new(0, 0, 595, 842);

    // ---------------------------------------------------------------- metrics

    [Fact]
    public void Metrics_cover_the_WinAnsi_characters()
    {
        Assert.Equal(218, StandardFontMetrics.Characters.Length);
        Assert.Equal(218, StandardFontMetrics.Characters.Distinct().Count());
        Assert.Equal(667, StandardFontMetrics.Width('A', TextBoxFont.Helvetica));
        Assert.Equal(722, StandardFontMetrics.Width('A', TextBoxFont.HelveticaBold));
        Assert.Equal(556, StandardFontMetrics.Width('ä', TextBoxFont.Helvetica));
        Assert.Equal(611, StandardFontMetrics.Width('ß', TextBoxFont.Helvetica));
        Assert.Equal(556, StandardFontMetrics.Width('€', TextBoxFont.Helvetica));
        Assert.Equal(278, StandardFontMetrics.Width(' ', TextBoxFont.Helvetica));
        Assert.Equal(StandardFontMetrics.Width('W', TextBoxFont.Helvetica), StandardFontMetrics.Width('W', TextBoxFont.HelveticaOblique));
        Assert.True(StandardFontMetrics.IsSupported('“'));
        Assert.False(StandardFontMetrics.IsSupported('ő'));
        Assert.Equal(new[] { 'ő', '✓' }, StandardFontMetrics.Unsupported("Grüße ő ✓ ő\nß €"));
    }

    [Fact]
    public void Font_names_map_to_variants()
    {
        Assert.Equal(TextBoxFont.HelveticaBoldOblique, StandardFontMetrics.FontOf(bold: true, italic: true));
        Assert.Equal(TextBoxFont.HelveticaBold, StandardFontMetrics.FromName("HeBo"));
        Assert.Equal(TextBoxFont.HelveticaOblique, StandardFontMetrics.FromName("Helvetica-Oblique"));
        Assert.Equal(TextBoxFont.Helvetica, StandardFontMetrics.FromName("Helv"));
        Assert.Equal(TextBoxFont.HelveticaBold, StandardFontMetrics.FromName("Arial,Bold"));
        foreach (var f in Enum.GetValues<TextBoxFont>())
        {
            Assert.Equal(f, StandardFontMetrics.FromName(StandardFontMetrics.ResourceName(f)));
        }
    }

    // ---------------------------------------------------------------- layout

    [Fact]
    public void Empty_text_has_one_empty_line()
    {
        var layout = TextBoxLayout.Create(string.Empty, 12, TextBoxFont.Helvetica, 200);
        Assert.Single(layout.Lines);
        Assert.Equal(0, layout.Lines[0].Length);
        Assert.Equal(TextBoxLayout.Padding, layout.CaretX(0));
        Assert.Empty(layout.Glyphs());
        Assert.Equal((2 * TextBoxLayout.Padding) + (12 * TextBoxLayout.LineHeightFactor), layout.ContentHeight, 6);
    }

    [Fact]
    public void Words_wrap_at_spaces_and_spaces_hang()
    {
        // "aaaa" = 4 x 556 / 1000 x 10 pt = 22.24 pt; a space 2.78 pt; frame 60 pt = 56 pt available.
        var layout = TextBoxLayout.Create("aaaa aaaa aaaa", 10, TextBoxFont.Helvetica, 60);
        Assert.Equal(new[] { (0, 10), (10, 4) }, layout.Lines.Select(l => (l.Start, l.Length)));
        Assert.Equal(2 * 22.24 + 2.78, layout.Lines[0].Width, 3); // the hanging space at the end does not count
        Assert.Equal(TextBoxLayout.Padding, layout.Lines[1].X);
        Assert.Equal(1, layout.LineOf(10)); // the caret at a soft break belongs to the next line
    }

    [Fact]
    public void Umlauts_use_their_widths()
    {
        var a = TextBoxLayout.Create("Grüße €", 12, TextBoxFont.Helvetica, 500);
        var expected = "Grüße €".Sum(c => StandardFontMetrics.Width(c, TextBoxFont.Helvetica)) * 12 / 1000.0;
        Assert.Equal(expected, a.Lines[0].Width, 6);
        Assert.Equal(TextBoxLayout.Padding + expected, a.CaretX(7), 6);
        Assert.Equal(6, a.Glyphs().Count()); // the space has no glyph
    }

    [Fact]
    public void Long_words_break_between_characters()
    {
        var word = new string('W', 30); // 30 x 9.44 pt = 283 pt
        var layout = TextBoxLayout.Create(word, 10, TextBoxFont.Helvetica, 100);
        Assert.True(layout.Lines.Count >= 3);
        Assert.All(layout.Lines, l => Assert.True(l.Width <= 96 + 1e-6));
        Assert.Equal(30, layout.Lines.Sum(l => l.Length));

        // Even a frame narrower than one character keeps one character per line (no endless loop, nothing lost).
        var narrow = TextBoxLayout.Create("WWW", 10, TextBoxFont.Helvetica, 3);
        Assert.Equal(3, narrow.Lines.Count);
    }

    [Fact]
    public void Paragraphs_break_at_newlines_of_any_kind()
    {
        var layout = TextBoxLayout.Create("eins\r\nzwei\nfünf\rsechs\n", 12, TextBoxFont.Helvetica, 400);
        Assert.Equal(5, layout.Lines.Count);
        Assert.Equal(new[] { 0, 6, 11, 16, 22 }, layout.Lines.Select(l => l.Start));
        Assert.Equal(0, layout.Lines[^1].Length); // a final newline starts an empty line
        Assert.Equal(4, layout.LineOf(22));
    }

    [Fact]
    public void Alignment_moves_lines()
    {
        var left = TextBoxLayout.Create("ab", 10, TextBoxFont.Helvetica, 100, TextBoxAlignment.Left);
        var center = TextBoxLayout.Create("ab", 10, TextBoxFont.Helvetica, 100, TextBoxAlignment.Center);
        var right = TextBoxLayout.Create("ab", 10, TextBoxFont.Helvetica, 100, TextBoxAlignment.Right);
        var width = left.Lines[0].Width;
        Assert.Equal(TextBoxLayout.Padding, left.Lines[0].X);
        Assert.Equal(TextBoxLayout.Padding + ((96 - width) / 2), center.Lines[0].X, 6);
        Assert.Equal(100 - TextBoxLayout.Padding - width, right.Lines[0].X, 6);
    }

    [Fact]
    public void Caret_hit_test_and_selection()
    {
        var layout = TextBoxLayout.Create("Hallo Welt\nzwei", 10, TextBoxFont.Helvetica, 300);
        Assert.Equal(0, layout.HitTest(new PointD(0, 3)));
        var afterH = layout.CaretX(1);
        Assert.Equal(1, layout.HitTest(new PointD(afterH + 0.5, 3)));
        Assert.Equal(10, layout.HitTest(new PointD(299, 3))); // end of line 1
        Assert.Equal(15, layout.HitTest(new PointD(299, 100))); // below the text: last line
        Assert.Equal(1, layout.LineOf(11));
        var rects = layout.SelectionRects(6, 13).ToList();
        Assert.Equal(2, rects.Count);
        Assert.Equal(layout.LineTop(1), rects[1].Y);
        Assert.Empty(layout.SelectionRects(4, 4));
        Assert.Equal((6, 10), layout.WordAt(8));
        Assert.Equal(layout.Baseline(0) + layout.LineHeight, layout.Baseline(1), 6);
    }

    // ---------------------------------------------------------------- geometry

    [Theory]
    [InlineData(100, 100, 300, 200)]
    [InlineData(300, 200, 100, 100)]
    [InlineData(300, 100, 100, 200)]
    [InlineData(100, 200, 300, 100)]
    public void Drag_is_normalized_in_every_direction(double x1, double y1, double x2, double y2)
    {
        var r = TextBoxGeometry.FromDrag(new PointD(x1, y1), new PointD(x2, y2), Page);
        Assert.Equal(new RectD(100, 100, 200, 100), r);
    }

    [Fact]
    public void Click_and_tiny_drags_get_default_or_minimum_size()
    {
        var click = TextBoxGeometry.FromDrag(new PointD(100, 100), new PointD(101, 101), Page);
        Assert.Equal(new RectD(100, 100, 200, 40), click);

        var thin = TextBoxGeometry.FromDrag(new PointD(100, 100), new PointD(300, 105), Page);
        Assert.Equal(new RectD(100, 100, 200, TextBoxGeometry.MinHeight), thin);

        // On a page shown rotated by 90 degrees the default box grows right and down on screen: -y and +x on the page.
        var rotated = TextBoxGeometry.FromDrag(new PointD(100, 300), new PointD(100, 300), Page, rotation: 90);
        Assert.Equal(new RectD(100, 100, 40, 200), rotated);
        var upsideDown = TextBoxGeometry.FromDrag(new PointD(300, 300), new PointD(300, 300), Page, rotation: 180);
        Assert.Equal(new RectD(100, 260, 200, 40), upsideDown);
        var left = TextBoxGeometry.FromDrag(new PointD(300, 300), new PointD(300, 300), Page, rotation: 270);
        Assert.Equal(new RectD(260, 300, 40, 200), left);
    }

    [Fact]
    public void Boxes_stay_on_their_page()
    {
        var beyond = TextBoxGeometry.FromDrag(new PointD(500, 800), new PointD(900, 1200), Page);
        Assert.Equal(RectD.FromLtrb(500, 800, 595, 842), beyond);
        var clickAtEdge = TextBoxGeometry.FromDrag(new PointD(590, 830), new PointD(590, 830), Page);
        Assert.Equal(new RectD(395, 802, 200, 40), clickAtEdge);
        Assert.Equal(new RectD(0, 0, 595, 842), TextBoxGeometry.KeepOnPage(new RectD(-10, -10, 2000, 2000), Page));
    }

    [Fact]
    public void Move_and_resize_are_limited()
    {
        var box = new RectD(100, 100, 200, 100);
        Assert.Equal(new RectD(150, 120, 200, 100), TextBoxGeometry.Move(box, 50, 20, Page));
        Assert.Equal(new RectD(395, 0, 200, 100), TextBoxGeometry.Move(box, 1000, -1000, Page));

        Assert.Equal(RectD.FromLtrb(100, 100, 350, 250), TextBoxGeometry.Resize(box, TextBoxHandle.BottomRight, 50, 50, Page));
        Assert.Equal(RectD.FromLtrb(300 - TextBoxGeometry.MinWidth, 100, 300, 200), TextBoxGeometry.Resize(box, TextBoxHandle.Left, 500, 0, Page));
        Assert.Equal(RectD.FromLtrb(100, 0, 300, 200), TextBoxGeometry.Resize(box, TextBoxHandle.Top, 0, -500, Page));
        Assert.Equal(RectD.FromLtrb(100, 100, 595, 200), TextBoxGeometry.Resize(box, TextBoxHandle.Right, 5000, 0, Page));
        Assert.Equal(RectD.FromLtrb(100, 100, 300, 100 + TextBoxGeometry.MinHeight), TextBoxGeometry.Resize(box, TextBoxHandle.Bottom, 0, -500, Page));
        Assert.Equal(TextBoxGeometry.Move(box, 5, 5, Page), TextBoxGeometry.Resize(box, TextBoxHandle.Body, 5, 5, Page));
    }

    [Fact]
    public void Grips_and_body_are_hit()
    {
        var box = new RectD(100, 100, 200, 100);
        Assert.Equal(TextBoxHandle.TopLeft, TextBoxGeometry.HitHandle(box, new PointD(98, 102), 4));
        Assert.Equal(TextBoxHandle.BottomRight, TextBoxGeometry.HitHandle(box, new PointD(300, 200), 4));
        Assert.Equal(TextBoxHandle.Top, TextBoxGeometry.HitHandle(box, new PointD(200, 97), 4));
        Assert.Equal(TextBoxHandle.Right, TextBoxGeometry.HitHandle(box, new PointD(303, 150), 4));
        Assert.Equal(TextBoxHandle.Body, TextBoxGeometry.HitHandle(box, new PointD(150, 150), 4));
        Assert.Equal(TextBoxHandle.None, TextBoxGeometry.HitHandle(box, new PointD(50, 50), 4));
        Assert.Equal(8, TextBoxGeometry.Handles(box).Count());
        var annotation = new TextBoxAnnotation(1, default, box, "x", 12);
        Assert.True(annotation.HitTest(new PointD(299, 199), 0));
        Assert.False(annotation.HitTest(new PointD(305, 150), 0));
        Assert.True(annotation.HitTest(new PointD(305, 150), 6));
    }

    // ---------------------------------------------------------------- rotation

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Frame_maps_into_the_box_and_back(int rotation)
    {
        var box = new TextBoxAnnotation(1, default, new RectD(100, 200, 160, 60), "Text", 12, Rotation: rotation);
        var frame = box.Frame;
        var size = box.FrameSize;
        Assert.Equal(rotation is 90 or 270 ? new SizeD(60, 160) : new SizeD(160, 60), size);
        foreach (var p in new[] { new PointD(0, 0), new PointD(size.Width, 0), new PointD(size.Width, size.Height), new PointD(3, 7) })
        {
            var page = frame.ToView(p);
            Assert.True(box.Rect.Inflate(1e-9, 1e-9).Contains(page));
            var back = frame.ToPage(page);
            Assert.Equal(p.X, back.X, 9);
            Assert.Equal(p.Y, back.Y, 9);
        }

        // Text direction: x along the text goes right (0), down (90), left (180), up (270) in page coordinates.
        var a = frame.ToView(new PointD(10, 10));
        var b = frame.ToView(new PointD(20, 10));
        var direction = (Math.Sign(Math.Round(b.X - a.X)), Math.Sign(Math.Round(b.Y - a.Y)));
        Assert.Equal(rotation switch { 90 => (0, 1), 180 => (-1, 0), 270 => (0, -1), _ => (1, 0) }, direction);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void View_and_page_coordinates_round_trip_with_cropbox_offset(int rotation)
    {
        var transform = new PageTransform(new RectD(50, 80, 400, 600), rotation, 1.75, new PointD(12, 34));
        foreach (var p in new[] { new PointD(50, 80), new PointD(450, 680), new PointD(123.5, 456.25) })
        {
            var view = transform.ToView(p);
            var back = transform.ToPage(view);
            Assert.Equal(p.X, back.X, 9);
            Assert.Equal(p.Y, back.Y, 9);
        }

        // A box drawn on the rotated view is stored with the opposite text rotation: upright on screen.
        var textRotation = PageRef.NormalizeRotation(-rotation);
        Assert.Equal(0, PageRef.NormalizeRotation(textRotation + rotation));
    }

    [Fact]
    public void Paths_are_placed_at_the_layout_positions_in_page_coordinates()
    {
        // A fake outline: a unit square from (0,0) to (0.5,0.5) em.
        var square = new GlyphOutline(new[]
        {
            new PathCommand(PathVerb.MoveTo, new PointD(0, 0)), new PathCommand(PathVerb.LineTo, new PointD(0.5, 0)),
            new PathCommand(PathVerb.LineTo, new PointD(0.5, 0.5)), new PathCommand(PathVerb.Close, default),
        });
        var outlines = new GlyphOutlineSet(new Dictionary<(TextBoxFont, char), GlyphOutline> { [(TextBoxFont.Helvetica, 'x')] = square });
        var box = new TextBoxAnnotation(1, default, new RectD(100, 200, 100, 50), "x x", 10);
        var paths = TextBoxPaths.Build(box, outlines).SelectMany(g => g.Commands).ToList();
        Assert.Equal(8, paths.Count); // two glyphs, the space has none
        var first = paths[0].P1;
        Assert.Equal(100 + TextBoxLayout.Padding, first.X, 9);
        Assert.Equal(200 + box.Layout.Baseline(0), first.Y, 9);
        Assert.Equal(first.Y - 5, paths[2].P1.Y, 9); // em y up = page y down

        var rotated = box with { Rotation = 90, Rect = new RectD(100, 200, 50, 100) };
        var p = TextBoxPaths.Build(rotated, outlines)[0].Commands[0].P1;
        Assert.True(rotated.Rect.Contains(p));
        Assert.Equal(100 + 50 - rotated.Layout.Baseline(0), p.X, 9); // baseline runs vertically from the right edge
    }

    // ---------------------------------------------------------------- tool modes and undo

    [Fact]
    public void Text_box_mode_is_exclusive()
    {
        var tools = new ToolModeState();
        tools.Set(ToolMode.Pen);
        tools.Toggle(ToolMode.TextBox);
        Assert.Equal(ToolMode.TextBox, tools.Mode);
        Assert.True(tools.CapturesPointer);
        Assert.False(tools.AllowsTextSelection);
        tools.Set(ToolMode.Highlighter);
        Assert.Equal(ToolMode.Highlighter, tools.Mode);
        tools.Toggle(ToolMode.TextBox);
        tools.Toggle(ToolMode.TextBox);
        Assert.Equal(ToolMode.Select, tools.Mode);
        tools.Set(ToolMode.TextBox);
        Assert.True(tools.Escape());
        Assert.Equal(ToolMode.Select, tools.Mode);
        Assert.False(tools.Escape());
    }

    [Fact]
    public void Every_text_box_change_is_an_undo_step()
    {
        var model = new PageListModel();
        var page = new PageRef(1, 0);
        model.Reset(new[] { page });
        var box = new TextBoxAnnotation(AnnotationIds.Next(), new AnnotationColor(255, 0, 0), new RectD(10, 10, 200, 40), "Hallo", 18);
        Assert.True(model.AddAnnotations(new[] { (page, (Annotation)box) }));
        Assert.Equal("Textfeld eingefügt", model.UndoDescription);

        Assert.True(model.ReplaceAnnotation(page, box.WithText("Grüße"), "Text geändert"));
        Assert.True(model.ReplaceAnnotation(page, box.WithText("Grüße").WithRect(new RectD(50, 50, 200, 40)), "Textfeld verschoben"));
        Assert.False(model.ReplaceAnnotation(page, box.WithText("Grüße").WithRect(new RectD(50, 50, 200, 40)), "nichts")); // unchanged
        Assert.True(model.ReplaceAnnotation(page, box.WithText("Grüße").WithRect(new RectD(50, 50, 200, 40)).WithFormat(24, TextBoxFont.HelveticaBold, TextBoxAlignment.Center), "Textformat geändert"));
        Assert.True(model.RemoveAnnotation(page, box.Id));
        Assert.Equal("Textfeld gelöscht", model.UndoDescription);

        Assert.True(model.Undo());
        var restored = (TextBoxAnnotation)model.GetAnnotations(page).Find(box.Id)!;
        Assert.Equal(24, restored.FontSize);
        Assert.True(model.Undo());
        Assert.True(model.Undo());
        Assert.True(model.Undo());
        Assert.Equal("Hallo", ((TextBoxAnnotation)model.GetAnnotations(page).Find(box.Id)!).Text);
        Assert.True(model.Undo());
        Assert.Null(model.GetAnnotations(page).Find(box.Id));
        Assert.False(model.IsDirty);

        // Text boxes never change the highlight revision (they are not in the tiles).
        Assert.True(model.Redo());
        Assert.Equal(0, model.GetAnnotations(page).HighlightRevision);
        Assert.Equal(TextBoxAnnotation.MaxFontSize, TextBoxAnnotation.ClampFontSize(500));
        Assert.Equal(TextBoxAnnotation.MinFontSize, TextBoxAnnotation.ClampFontSize(1));
    }
}
