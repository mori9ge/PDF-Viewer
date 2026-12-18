using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Tests;

/// <summary>Annotation model (E3): store, shared undo history with page operations, hit testing, quads, compositor.</summary>
public class AnnotationStoreTests
{
    private static readonly AnnotationColor Yellow = AnnotationPalette.DefaultHighlight;
    private static readonly AnnotationColor Blue = new(0x9F, 0xD4, 0xFF);

    private static PageListModel Create(int pages = 3, IAnnotationSource? source = null)
    {
        var model = new PageListModel { AnnotationSource = source };
        model.Reset(Enumerable.Range(0, pages).Select(i => new PageRef(1, i)));
        return model;
    }

    private static HighlightAnnotation Highlight(params RectD[] lines) =>
        new(AnnotationIds.Next(), Yellow, lines.Select(Quad.FromRect).ToList());

    private static InkAnnotation Ink(double width, params PointD[] points) =>
        new(AnnotationIds.Next(), AnnotationPalette.DefaultPen, width, new[] { (IReadOnlyList<PointD>)points });

    private sealed class FakeSource : IAnnotationSource
    {
        public Dictionary<PageRef, PageAnnotations> Imported { get; } = new();
        public int ForcedLoads { get; private set; }

        public PageAnnotations? TryGetImported(PageRef page) => Imported.GetValueOrDefault(page);

        public PageAnnotations GetImported(PageRef page)
        {
            ForcedLoads++;
            return Imported.GetValueOrDefault(page) ?? PageAnnotations.Empty;
        }
    }

    [Fact]
    public void Add_remove_and_undo_redo_share_the_page_history_and_dirty_flag()
    {
        var m = Create();
        AnnotationsChangedEventArgs? last = null;
        var pageChanges = 0;
        m.AnnotationsChanged += (_, e) => last = e;
        m.Changed += (_, _) => pageChanges++;
        var h = Highlight(new RectD(10, 10, 100, 12));

        Assert.True(m.AddAnnotations(new[] { (m[1], (Annotation)h) }));
        Assert.True(m.IsDirty);
        Assert.Equal("Text markiert", m.UndoDescription);
        Assert.Equal(new[] { new PageRef(1, 1) }, last!.Pages);
        Assert.Equal(0, pageChanges); // annotation steps do not rebuild the page layout

        m.Rotate(new[] { 0 }, 90); // a page operation in between
        Assert.True(m.RemoveAnnotation(m[1], h.Id));
        Assert.Equal(0, m.GetAnnotations(m[1]).Count);

        m.Undo(); // removal undone
        Assert.Same(h, m.GetAnnotations(m[1]).Find(h.Id));
        m.Undo(); // rotation undone
        Assert.Equal(0, m[0].Rotation);
        Assert.Same(h, m.GetAnnotations(m[1]).Find(h.Id));
        m.Undo(); // adding undone
        Assert.Equal(0, m.GetAnnotations(m[1]).Count);
        Assert.False(m.IsDirty);

        m.Redo();
        Assert.Same(h, m.GetAnnotations(m[1]).Find(h.Id));
        Assert.True(m.IsDirty);
    }

    [Fact]
    public void Annotations_survive_reordering_and_rotating_because_they_are_keyed_by_source_page()
    {
        var m = Create();
        var h = Highlight(new RectD(10, 10, 100, 12));
        m.AddAnnotations(new[] { (m[2], (Annotation)h) });

        m.Move(new[] { 2 }, 0);
        m.Rotate(new[] { 0 }, 270);

        Assert.Equal(new PageRef(1, 2, 270), m[0]);
        Assert.Same(h, m.GetAnnotations(m[0]).Find(h.Id));
        Assert.Equal(0, m.GetAnnotations(m[1]).Count);
    }

    [Fact]
    public void Set_color_keeps_geometry_and_is_undoable()
    {
        var m = Create();
        var h = Highlight(new RectD(10, 10, 100, 12));
        m.AddAnnotations(new[] { (m[0], (Annotation)h) });

        Assert.True(m.SetAnnotationColor(m[0], h.Id, Blue));
        Assert.False(m.SetAnnotationColor(m[0], h.Id, Blue)); // no-op: no history entry
        var recolored = (HighlightAnnotation)m.GetAnnotations(m[0]).Find(h.Id)!;
        Assert.Equal(Blue, recolored.Color);
        Assert.Same(h.Quads, recolored.Quads);
        Assert.Equal("Farbe geändert", m.UndoDescription);
        m.Undo();
        Assert.Equal(Yellow, m.GetAnnotations(m[0]).Find(h.Id)!.Color);
    }

    [Fact]
    public void Highlight_across_pages_is_one_undo_step()
    {
        var m = Create();
        m.AddAnnotations(new[] { (m[0], (Annotation)Highlight(new RectD(0, 800, 50, 12))), (m[1], (Annotation)Highlight(new RectD(0, 20, 50, 12))) });
        Assert.Equal(1, m.GetAnnotations(m[0]).Count);
        Assert.Equal(1, m.GetAnnotations(m[1]).Count);
        m.Undo();
        Assert.Equal(0, m.GetAnnotations(m[0]).Count + m.GetAnnotations(m[1]).Count);
        Assert.False(m.CanUndo);
    }

    [Fact]
    public void Removing_an_unknown_annotation_is_a_no_op()
    {
        var m = Create();
        Assert.False(m.RemoveAnnotation(m[0], 123456789));
        Assert.False(m.AddAnnotations(Array.Empty<(PageRef, Annotation)>()));
        Assert.False(m.CanUndo);
    }

    [Fact]
    public void File_annotations_are_the_base_and_editing_starts_from_them()
    {
        var source = new FakeSource();
        var fromFile = Highlight(new RectD(5, 5, 50, 10));
        source.Imported[new PageRef(1, 0)] = PageAnnotations.Create(new[] { fromFile });
        var m = Create(source: source);

        Assert.Same(fromFile, m.GetAnnotations(m[0]).Find(fromFile.Id));
        Assert.Null(m.GetManagedAnnotations(m.Annotations, m[1])); // never loaded: untouched in the file

        // Editing a page that was not read yet reads it first, so nothing of the file gets lost.
        var ink = Ink(2, new PointD(1, 1), new PointD(20, 20));
        m.AddAnnotations(new[] { (m[1], (Annotation)ink) });
        Assert.Equal(1, source.ForcedLoads);

        m.AddAnnotations(new[] { (m[0], (Annotation)Highlight(new RectD(5, 30, 50, 10))) });
        Assert.Equal(2, m.GetAnnotations(m[0]).Count);
        Assert.Same(fromFile, m.GetAnnotations(m[0]).Items[0]);

        m.Undo();
        Assert.Equal(1, m.GetAnnotations(m[0]).Count); // back to the file's state
    }

    [Fact]
    public void Reset_clears_edited_annotations()
    {
        var m = Create();
        m.AddAnnotations(new[] { (m[0], (Annotation)Highlight(new RectD(0, 0, 10, 10))) });
        m.Reset(new[] { new PageRef(2, 0) });
        Assert.Empty(m.Annotations.EditedPages);
        Assert.False(m.CanUndo);
    }

    [Fact]
    public void Highlight_revision_changes_only_with_highlights()
    {
        var p = PageAnnotations.Empty;
        Assert.Equal(0, p.HighlightRevision);
        var withInk = p.Add(Ink(2, new PointD(0, 0), new PointD(1, 1)));
        Assert.Equal(0, withInk.HighlightRevision); // tiles stay valid when drawing
        var h = Highlight(new RectD(0, 0, 10, 10));
        var withHighlight = withInk.Add(h);
        Assert.NotEqual(0, withHighlight.HighlightRevision);
        var moreInk = withHighlight.Add(Ink(1, new PointD(5, 5), new PointD(6, 6)));
        Assert.Equal(withHighlight.HighlightRevision, moreInk.HighlightRevision);
        Assert.NotEqual(withHighlight.Revision, moreInk.Revision);
        var recolored = moreInk.Replace(h.WithColor(Blue));
        Assert.NotEqual(moreInk.HighlightRevision, recolored.HighlightRevision);
        Assert.Equal(0, recolored.Remove(h.Id).HighlightRevision);
    }

    [Fact]
    public void Hit_test_returns_the_topmost_annotation()
    {
        var lower = Highlight(new RectD(0, 0, 100, 20));
        var upper = Highlight(new RectD(50, 0, 100, 20));
        var page = PageAnnotations.Create(new Annotation[] { lower, upper });

        Assert.Same(upper, page.HitTest(new PointD(60, 10), 0));
        Assert.Same(lower, page.HitTest(new PointD(10, 10), 0));
        Assert.Null(page.HitTest(new PointD(10, 30), 0));
        Assert.Same(lower, page.HitTest(new PointD(10, 22), 3)); // tolerance
        Assert.Null(page.HitTest(new PointD(60, 10), 0, a => a is InkAnnotation));
    }

    [Theory]
    [InlineData(1, 0.4, true)]
    [InlineData(1, 0.6, false)]
    [InlineData(8, 3.9, true)]
    [InlineData(8, 4.2, false)]
    [InlineData(20, 9.9, true)]
    public void Ink_hit_test_reach_depends_on_the_stroke_width(double width, double distance, bool hit)
    {
        var ink = Ink(width, new PointD(0, 100), new PointD(200, 100));
        Assert.Equal(hit, ink.HitTest(new PointD(80, 100 + distance), 0));
        Assert.True(ink.HitTest(new PointD(80, 100 + distance), 1)); // with tolerance always
    }

    [Fact]
    public void Rect_to_quad_uses_the_viewer_order_and_round_trips()
    {
        var r = new RectD(10, 20, 30, 12);
        var q = Quad.FromRect(r);
        Assert.Equal(new PointD(10, 20), q.UpperLeft);
        Assert.Equal(new PointD(40, 20), q.UpperRight);
        Assert.Equal(new PointD(10, 32), q.LowerLeft);
        Assert.Equal(new PointD(40, 32), q.LowerRight);
        Assert.Equal(r, q.Bounds);
    }

    [Fact]
    public void Selection_rectangles_merge_into_one_quad_per_line()
    {
        var rects = new[]
        {
            new RectD(10, 100, 80, 12), new RectD(120, 100.5, 60, 11.5), // one line split at a gap
            new RectD(10, 114, 200, 12),
            new RectD(10, 128, 50, 12),
        };
        var lines = InkGeometry.MergeLines(rects);
        Assert.Equal(3, lines.Count);
        Assert.Equal(RectD.FromLtrb(10, 100, 180, 112), lines[0]);
        Assert.Equal(114, lines[1].Top);
    }

    [Fact]
    public void Vertical_text_lines_merge_along_the_column()
    {
        // Text running down the page: tall, narrow rectangles side by side.
        var rects = new[] { new RectD(100, 10, 12, 80), new RectD(100.3, 120, 11.7, 60), new RectD(114, 10, 12, 200) };
        var lines = InkGeometry.MergeLines(rects);
        Assert.Equal(2, lines.Count);
        Assert.Contains(RectD.FromLtrb(100, 10, 112, 180), lines);
    }

    [Fact]
    public void Color_hex_round_trip()
    {
        Assert.Equal("#FFF066", Yellow.ToHex());
        Assert.Equal(Yellow, AnnotationColor.ParseOrDefault("#fff066", Blue));
        Assert.Equal(Blue, AnnotationColor.ParseOrDefault("nonsense", Blue));
        Assert.Equal(Blue, AnnotationColor.ParseOrDefault(null, Blue));
    }
}

/// <summary>Multiply compositing on BGRA buffers (pure, without PDFium).</summary>
public class HighlightCompositorTests
{
    private static PixelBuffer Buffer(int w, int h, byte value)
    {
        var pixels = new byte[w * h * 4];
        Array.Fill(pixels, value);
        return new PixelBuffer(w, h, w * 4, pixels);
    }

    private static (byte B, byte G, byte R) Pixel(PixelBuffer b, int x, int y)
    {
        var i = (y * b.Stride) + (x * 4);
        return (b.Pixels[i], b.Pixels[i + 1], b.Pixels[i + 2]);
    }

    [Fact]
    public void White_becomes_the_color_black_stays_black()
    {
        var color = new AnnotationColor(0xFF, 0xF0, 0x66);
        using var white = Buffer(10, 10, 255);
        using var black = Buffer(10, 10, 0);
        HighlightCompositor.Multiply(white, new RectD(2, 2, 5, 5), color);
        HighlightCompositor.Multiply(black, new RectD(2, 2, 5, 5), color);

        Assert.Equal((color.B, color.G, color.R), Pixel(white, 3, 3));
        Assert.Equal((255, 255, 255), Pixel(white, 0, 0)); // outside unchanged
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(black, 3, 3));
    }

    [Fact]
    public void Partially_covered_pixels_are_blended_by_area()
    {
        var color = new AnnotationColor(0, 0, 0);
        using var white = Buffer(4, 1, 255);
        HighlightCompositor.Multiply(white, new RectD(0.5, 0, 2, 1), color); // pixel 0: half, 1: full, 2: half

        Assert.Equal((byte)128, Pixel(white, 0, 0).R);
        Assert.Equal((byte)0, Pixel(white, 1, 0).R);
        Assert.Equal((byte)128, Pixel(white, 2, 0).R);
        Assert.Equal((byte)255, Pixel(white, 3, 0).R);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Tile_transform_maps_quads_like_the_page_transform(int rotation)
    {
        var size = new SizeD(200, 300);
        var display = new PageRef(0, 0, rotation).Apply(size);
        var tile = new RectD(0, 0, display.Width, display.Height);
        var highlight = new HighlightAnnotation(1, new AnnotationColor(0, 0, 0), new[] { Quad.FromRect(new RectD(10, 20, 30, 5)) });
        using var buffer = Buffer((int)display.Width, (int)display.Height, 255);

        HighlightCompositor.Apply(buffer, HighlightCompositor.TileTransform(size, rotation, tile, 1), new[] { highlight });

        var expected = new PageTransform(new RectD(0, 0, 200, 300), rotation, 1, default).ToView(new RectD(10, 20, 30, 5));
        var center = expected.Center;
        Assert.Equal((byte)0, Pixel(buffer, (int)center.X, (int)center.Y).R);
        Assert.Equal((byte)255, Pixel(buffer, (int)expected.Right + 2, (int)expected.Bottom + 2).R);
    }
}

/// <summary>Freehand strokes (E5): point reduction, recording, clipping, tool modes, coordinate round trips.</summary>
public class InkTests
{
    private static readonly RectD Page = new(0, 0, 595, 842);

    [Fact]
    public void Simplify_removes_points_on_a_straight_line_and_keeps_corners()
    {
        var line = Enumerable.Range(0, 50).Select(i => new PointD(i, 2 * i)).ToList();
        Assert.Equal(2, InkGeometry.Simplify(line, 0.1).Count);

        var corner = new[] { new PointD(0, 0), new PointD(10, 0.01), new PointD(20, 0), new PointD(20, 10), new PointD(20, 20) };
        var simplified = InkGeometry.Simplify(corner, 0.1);
        Assert.Equal(new[] { new PointD(0, 0), new PointD(20, 0), new PointD(20, 20) }, simplified);
    }

    [Fact]
    public void Simplify_stays_within_the_tolerance()
    {
        var wave = Enumerable.Range(0, 400).Select(i => new PointD(i * 0.5, 20 * Math.Sin(i * 0.05))).ToList();
        var simplified = InkGeometry.Simplify(wave, 0.25);
        Assert.True(simplified.Count < wave.Count / 3);
        Assert.All(wave, p => Assert.True(InkGeometry.DistanceToPolyline(p, simplified) <= 0.25 + 1e-9));
        Assert.Equal(wave[0], simplified[0]);
        Assert.Equal(wave[^1], simplified[^1]);
    }

    [Fact]
    public void Simplify_drops_duplicate_points()
    {
        var points = new[] { new PointD(1, 1), new PointD(1, 1), new PointD(1, 1) };
        Assert.Single(InkGeometry.Simplify(points, 0.1));
    }

    [Fact]
    public void Stroke_is_clipped_at_the_page_edge_and_split_into_inside_runs()
    {
        var recorder = new StrokeRecorder(Page, 0.1);
        recorder.Add(new PointD(500, 100));
        recorder.Add(new PointD(700, 100)); // leaves the page on the right
        recorder.Add(new PointD(700, 200));
        recorder.Add(new PointD(500, 200)); // comes back

        var strokes = recorder.Finish();
        Assert.Equal(2, strokes.Count);
        Assert.Equal(new PointD(595, 100), strokes[0][^1]);
        Assert.Equal(new PointD(595, 200), strokes[1][0]);
        Assert.All(strokes.SelectMany(s => s), p => Assert.True(Page.Contains(p)));
    }

    [Fact]
    public void Stroke_starting_outside_begins_at_the_edge()
    {
        var recorder = new StrokeRecorder(Page, 0.1);
        recorder.Add(new PointD(-50, 50));
        recorder.Add(new PointD(50, 50));
        var stroke = Assert.Single(recorder.Finish());
        Assert.Equal(new PointD(0, 50), stroke[0]);
    }

    [Fact]
    public void Click_without_movement_is_a_dot_and_outside_nothing()
    {
        var recorder = new StrokeRecorder(Page, 0.1);
        recorder.Add(new PointD(100, 100));
        recorder.Add(new PointD(100, 100)); // same position again (double click)
        var dot = Assert.Single(recorder.Finish());
        Assert.Equal(2, dot.Count);
        Assert.True(InkGeometry.Distance(dot[0], dot[1]) < 0.02);

        var outside = new StrokeRecorder(Page, 0.1);
        outside.Add(new PointD(-10, -10));
        Assert.Empty(outside.Finish());
        Assert.Empty(new StrokeRecorder(Page, 0.1).Finish());
    }

    [Fact]
    public void Very_short_stroke_is_kept()
    {
        var recorder = new StrokeRecorder(Page, 0.5);
        recorder.Add(new PointD(100, 100));
        recorder.Add(new PointD(100.2, 100.1));
        var stroke = Assert.Single(recorder.Finish());
        Assert.Equal(2, stroke.Count);
    }

    [Fact]
    public void Imported_strokes_are_reduced_within_a_tiny_tolerance_and_capped()
    {
        var dense = Enumerable.Range(0, 50_000).Select(i => new PointD(i * 0.01, 50 * Math.Sin(i / 3000.0))).ToList();
        var reduced = InkGeometry.ReduceImported(dense);
        Assert.True(reduced.Count < 1000, $"points: {reduced.Count}");
        Assert.All(dense.Where((_, i) => i % 101 == 0), p => Assert.True(InkGeometry.DistanceToPolyline(p, reduced) <= InkGeometry.ImportTolerance + 1e-9));

        // Noise that RDP cannot reduce much: the cap still holds.
        var random = new Random(7);
        var noisy = Enumerable.Range(0, 20_000).Select(i => new PointD(i * 0.05, random.NextDouble() * 20)).ToList();
        Assert.True(InkGeometry.ReduceImported(noisy).Count <= InkGeometry.MaxImportedPoints);

        // Reducing twice changes nothing more: no drift when a file is saved again and again.
        Assert.Equal(reduced.Count, InkGeometry.ReduceImported(reduced).Count);
    }

    [Fact]
    public void Ink_bounds_are_computed_once_and_used_by_the_hit_test()
    {
        var points = Enumerable.Range(0, 1000).Select(i => new PointD(i, 100 + Math.Sin(i))).ToArray();
        var ink = new InkAnnotation(1, AnnotationPalette.DefaultPen, 4, new[] { (IReadOnlyList<PointD>)points });
        Assert.Equal(RectD.FromLtrb(-2, 99 - 2, 1001, 101 + 2).Left, ink.Bounds.Left, 9);
        Assert.Equal(1001, ink.Bounds.Right, 9);
        Assert.True(ink.IsSmooth); // drawn in the viewer
        Assert.False(ink.HitTest(new PointD(500, 300), 1)); // far outside the bounds
        Assert.True(ink.HitTest(new PointD(500, 100 + Math.Sin(500)), 0));
        Assert.Equal(ink.Bounds, ((InkAnnotation)ink.WithColor(new AnnotationColor(1, 2, 3))).Bounds);
    }

    [Fact]
    public void Smooth_samples_start_and_end_at_the_stroke_ends()
    {
        var points = new[] { new PointD(0, 0), new PointD(10, 10), new PointD(20, 0), new PointD(30, 10) };
        var samples = InkGeometry.SmoothSamples(points);
        Assert.Equal(points[0], samples[0]);
        Assert.Equal(points[^1], samples[^1]);
        Assert.True(samples.Count > points.Length);
        Assert.All(samples, s => Assert.InRange(s.Y, 0, 10));
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(90, 1)]
    [InlineData(180, 2.25)]
    [InlineData(270, 4)]
    public void Stroke_points_round_trip_through_zoom_and_rotation(int rotation, double zoom)
    {
        // A drag in view coordinates -> page coordinates (recorded) -> view again at another zoom and back.
        var refs = new[] { new PageRef(1, 0, rotation) };
        var layout = new DocumentLayout(refs.Select(r => r.Apply(new SizeD(595, 842))).ToArray(), zoom, rotations: new[] { rotation });
        var t = layout.GetPageTransform(0);
        var recorder = new StrokeRecorder(t.PageBox, 0.0);
        var viewPoints = Enumerable.Range(0, 20).Select(i => new PointD(layout.GetPageRect(0).X + 30 + (i * 7), layout.GetPageRect(0).Y + 40 + (i * 3))).ToList();
        foreach (var v in viewPoints)
        {
            recorder.Add(layout.ToPagePoint(0, v));
        }

        var stroke = Assert.Single(recorder.Finish());
        Assert.Equal(viewPoints.Count, stroke.Count);
        for (var i = 0; i < stroke.Count; i++)
        {
            var back = layout.ToLayoutPoint(0, stroke[i]);
            Assert.Equal(viewPoints[i].X, back.X, 9);
            Assert.Equal(viewPoints[i].Y, back.Y, 9);
        }

        // Another zoom: the same page point lands proportionally at the same place of the page.
        var other = new DocumentLayout(refs.Select(r => r.Apply(new SizeD(595, 842))).ToArray(), zoom * 2, rotations: new[] { rotation });
        var a = layout.ToLayoutPoint(0, stroke[5]);
        var b = other.ToLayoutPoint(0, stroke[5]);
        Assert.Equal((a.X - layout.GetPageRect(0).X) * 2, b.X - other.GetPageRect(0).X, 9);
        Assert.Equal((a.Y - layout.GetPageRect(0).Y) * 2, b.Y - other.GetPageRect(0).Y, 9);
    }

    [Fact]
    public void Tool_modes_are_exclusive_toggle_and_escape_to_select()
    {
        var tools = new ToolModeState();
        var changes = new List<ToolMode>();
        tools.Changed += (_, old) => changes.Add(old);

        Assert.Equal(ToolMode.Select, tools.Mode);
        Assert.True(tools.AllowsTextSelection);
        tools.Toggle(ToolMode.Pen);
        Assert.Equal(ToolMode.Pen, tools.Mode);
        Assert.False(tools.AllowsTextSelection);
        Assert.True(tools.CapturesPointer);
        tools.Toggle(ToolMode.Eraser); // switching replaces, never combines
        Assert.Equal(ToolMode.Eraser, tools.Mode);
        tools.Toggle(ToolMode.Eraser); // again: back to select
        Assert.Equal(ToolMode.Select, tools.Mode);
        tools.Toggle(ToolMode.Highlighter);
        Assert.True(tools.AllowsTextSelection);
        Assert.False(tools.CapturesPointer);
        Assert.True(tools.Escape());
        Assert.False(tools.Escape());
        tools.Set(ToolMode.Select); // no change, no event
        Assert.Equal(new[] { ToolMode.Select, ToolMode.Pen, ToolMode.Eraser, ToolMode.Select, ToolMode.Highlighter }, changes);
    }
}
