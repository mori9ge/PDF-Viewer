using System.Collections.Concurrent;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>Rotating pages (E2): model operations, layout with mixed rotations, the central page transform, text cache.</summary>
public class RotationTests
{
    private static readonly SizeD A4 = new(595, 842);
    private static readonly int[] AllRotations = { 0, 90, 180, 270 };

    private static PageListModel Create(int pages = 4)
    {
        var model = new PageListModel();
        model.Reset(Enumerable.Range(0, pages).Select(i => new PageRef(1, i)));
        return model;
    }

    private static int[] Rotations(PageListModel m) => m.Pages.Select(p => p.Rotation).ToArray();

    // ---------------------------------------------------------------- model

    [Fact]
    public void Rotate_single_page_selects_it_and_sets_dirty()
    {
        var m = Create();
        PageListChangedEventArgs? last = null;
        m.Changed += (_, e) => last = e;

        Assert.True(m.Rotate(new[] { 2 }, 90));

        Assert.Equal(new[] { 0, 0, 90, 0 }, Rotations(m));
        Assert.Equal(new[] { 2 }, last!.AffectedIndices);
        Assert.Equal("Seite 3 nach rechts gedreht", last.Description);
        Assert.True(m.IsDirty);
        Assert.Equal(new[] { 0, 1, 2, 3 }, m.Pages.Select(p => p.SourcePageIndex)); // order unchanged
    }

    [Fact]
    public void Rotate_several_pages_left()
    {
        var m = Create();
        Assert.True(m.Rotate(new[] { 3, 0 }, -90));
        Assert.Equal(new[] { 270, 0, 0, 270 }, Rotations(m));
        Assert.Equal("2 Seiten nach links gedreht", m.UndoDescription);
    }

    [Fact]
    public void Rotate_all_keeps_the_selection_and_is_one_undo_step()
    {
        var m = Create();
        PageListChangedEventArgs? last = null;
        m.Changed += (_, e) => last = e;

        Assert.True(m.RotateAll(-90));

        Assert.Equal(new[] { 270, 270, 270, 270 }, Rotations(m));
        Assert.Empty(last!.AffectedIndices); // the sidebar keeps its selection
        Assert.Equal("Alle Seiten nach links gedreht", last.Description);
        Assert.True(m.Undo());
        Assert.Equal(new[] { 0, 0, 0, 0 }, Rotations(m));
        Assert.False(m.CanUndo);
    }

    [Fact]
    public void Rotate_180_and_mixed_rotations_add_up()
    {
        var m = Create(3);
        m.Rotate(new[] { 0 }, 90);
        m.Rotate(new[] { 0, 1 }, 180);
        Assert.Equal(new[] { 270, 180, 0 }, Rotations(m));
        Assert.Equal("2 Seiten um 180° gedreht", m.UndoDescription);
    }

    [Fact]
    public void Four_right_rotations_are_the_identity()
    {
        var m = Create();
        var original = m.Pages.ToArray();
        for (var i = 0; i < 4; i++)
        {
            Assert.True(m.RotateAll(90));
        }

        Assert.Equal(original, m.Pages);
        for (var i = 0; i < 4; i++)
        {
            Assert.True(m.Rotate(new[] { 1 }, 90));
        }

        Assert.Equal(original, m.Pages);
    }

    [Fact]
    public void Undo_and_redo_of_rotations()
    {
        var m = Create();
        m.Rotate(new[] { 1 }, 90);
        m.RotateAll(180);

        Assert.Equal(new[] { 180, 270, 180, 180 }, Rotations(m));
        m.Undo();
        Assert.Equal(new[] { 0, 90, 0, 0 }, Rotations(m));
        m.Undo();
        Assert.Equal(new[] { 0, 0, 0, 0 }, Rotations(m));
        Assert.False(m.IsDirty);
        m.Redo();
        m.Redo();
        Assert.Equal(new[] { 180, 270, 180, 180 }, Rotations(m));
        Assert.True(m.IsDirty);
    }

    [Fact]
    public void Zero_rotation_and_empty_selection_are_no_ops()
    {
        var m = Create();
        Assert.False(m.Rotate(new[] { 0 }, 360));
        Assert.False(m.Rotate(Array.Empty<int>(), 90));
        Assert.False(m.RotateAll(0));
        Assert.False(m.CanUndo);
        Assert.False(m.IsDirty);
    }

    // ---------------------------------------------------------------- layout

    [Fact]
    public void Layout_swaps_width_and_height_for_mixed_rotations()
    {
        var refs = new[] { new PageRef(1, 0), new PageRef(1, 1, 90), new PageRef(1, 2, 180), new PageRef(1, 3, 270) };
        var layout = new DocumentLayout(refs.Select(r => r.Apply(A4)).ToArray(), 1, pageGap: 10, margin: 5, rotations: refs.Select(r => r.Rotation).ToArray());
        var s = DocumentLayout.DipsPerPoint;

        Assert.Equal(842 * s, layout.GetPageRect(1).Width, 6);
        Assert.Equal(595 * s, layout.GetPageRect(1).Height, 6);
        Assert.Equal(595 * s, layout.GetPageRect(2).Width, 6);
        Assert.Equal(842 * s, layout.GetPageRect(3).Width, 6);
        Assert.Equal(842 * s, layout.TotalWidth - 10, 6); // widest page plus margins
        Assert.Equal(5 + (((842 * 2) + (595 * 2)) * s) + 30 + 5, layout.TotalHeight, 6);
        Assert.Equal(new[] { 0, 90, 180, 270 }, Enumerable.Range(0, 4).Select(layout.GetPageRotation));
    }

    [Fact]
    public void Layout_page_points_are_unrotated_and_tiles_stay_in_display_points()
    {
        var layout = new DocumentLayout(new[] { new PageRef(1, 0, 90).Apply(A4) }, 1.5, rotations: new[] { 90 });
        var page = layout.GetPageRect(0);

        // The top-left corner of the unrotated page is the top-right corner on screen (clockwise).
        var corner = layout.ToLayoutPoint(0, new PointD(0, 0));
        Assert.Equal(page.Right, corner.X, 6);
        Assert.Equal(page.Top, corner.Y, 6);

        // A tile rectangle (display points) is only scaled and offset.
        var tile = layout.DisplayToLayoutRect(0, new RectD(0, 0, 100, 50));
        Assert.Equal(new RectD(page.X, page.Y, 100 * layout.Scale, 50 * layout.Scale), tile);

        // A text line at the top of the unrotated page appears as a vertical strip at the right edge.
        var line = layout.ToLayoutRect(0, new RectD(50, 20, 300, 12));
        Assert.True(line.Height > line.Width);
        Assert.Equal(page.Right - (32 * layout.Scale), line.Left, 6);
    }

    [Fact]
    public void Layout_without_rotations_behaves_as_before()
    {
        var layout = new DocumentLayout(new[] { A4, A4 }, 2);
        var p = new PointD(100, 200);
        var l = layout.ToLayoutPoint(1, p);
        var r = layout.GetPageRect(1);
        Assert.Equal(r.X + (100 * layout.Scale), l.X, 9);
        Assert.Equal(r.Y + (200 * layout.Scale), l.Y, 9);
        var text = layout.ToLayoutRect(1, new RectD(1, 2, 3, 4));
        var tile = layout.DisplayToLayoutRect(1, new RectD(1, 2, 3, 4));
        Assert.Equal(tile.X, text.X, 9);
        Assert.Equal(tile.Y, text.Y, 9);
        Assert.Equal(tile.Width, text.Width, 9);
        Assert.Equal(tile.Height, text.Height, 9);
    }

    [Fact]
    public void Layout_rejects_a_wrong_number_of_rotations() =>
        Assert.Throws<ArgumentException>(() => new DocumentLayout(new[] { A4, A4 }, 1, rotations: new[] { 90 }));

    // ---------------------------------------------------------------- page transform

    public static IEnumerable<object[]> TransformCases()
    {
        foreach (var rotation in AllRotations)
        {
            yield return new object[] { rotation, 0.0, 0.0 };
            yield return new object[] { rotation, 40.0, 60.0 }; // CropBox offset
        }
    }

    [Theory]
    [MemberData(nameof(TransformCases))]
    public void Roundtrip_view_to_page_is_the_identity(int rotation, double boxX, double boxY)
    {
        var t = new PageTransform(new RectD(boxX, boxY, 520, 700), rotation, 1.37, new PointD(33.5, 1234.25));
        var random = new Random(rotation + (int)boxX);
        for (var i = 0; i < 200; i++)
        {
            var page = new PointD(boxX + (random.NextDouble() * 520), boxY + (random.NextDouble() * 700));
            var back = t.ToPage(t.ToView(page));
            Assert.Equal(page.X, back.X, 9);
            Assert.Equal(page.Y, back.Y, 9);

            var view = new PointD(33.5 + (random.NextDouble() * 900), 1234.25 + (random.NextDouble() * 900));
            var again = t.ToView(t.ToPage(view));
            Assert.Equal(view.X, again.X, 9);
            Assert.Equal(view.Y, again.Y, 9);
        }

        var rect = new RectD(boxX + 10, boxY + 20, 300, 12);
        var r = t.ToPage(t.ToView(rect));
        Assert.Equal(rect.X, r.X, 9);
        Assert.Equal(rect.Y, r.Y, 9);
        Assert.Equal(rect.Width, r.Width, 9);
        Assert.Equal(rect.Height, r.Height, 9);
    }

    [Theory]
    [MemberData(nameof(TransformCases))]
    public void Page_box_maps_onto_the_displayed_page(int rotation, double boxX, double boxY)
    {
        var box = new RectD(boxX, boxY, 520, 700);
        var t = new PageTransform(box, rotation, 2, new PointD(10, 20));
        var view = t.ToView(box);
        var display = t.DisplaySize;

        Assert.Equal(10, view.X, 9);
        Assert.Equal(20, view.Y, 9);
        Assert.Equal(display.Width * 2, view.Width, 9);
        Assert.Equal(display.Height * 2, view.Height, 9);
        Assert.Equal(rotation is 90 or 270 ? 700 : 520, display.Width);
    }

    [Theory]
    [InlineData(0, 10, 20)]
    [InlineData(90, 680, 10)]
    [InlineData(180, 510, 680)]
    [InlineData(270, 20, 510)]
    public void Rotation_is_clockwise(int rotation, double expectedX, double expectedY)
    {
        // Point 10 pt from the left and 20 pt from the top of a 520 x 700 page.
        var t = new PageTransform(new RectD(0, 0, 520, 700), rotation, 1, default);
        var v = t.ToView(new PointD(10, 20));
        Assert.Equal(expectedX, v.X, 9);
        Assert.Equal(expectedY, v.Y, 9);
    }

    [Theory]
    [MemberData(nameof(TransformCases))]
    public void Matrix_equals_the_point_mapping(int rotation, double boxX, double boxY)
    {
        var t = new PageTransform(new RectD(boxX, boxY, 520, 700), rotation, 1.5, new PointD(7, 9));
        var m = t.ToViewMatrix();
        foreach (var p in new[] { new PointD(boxX, boxY), new PointD(100, 300), new PointD(boxX + 520, boxY + 700) })
        {
            var v = t.ToView(p);
            Assert.Equal(v.X, (p.X * m.M11) + (p.Y * m.M21) + m.OffsetX, 9);
            Assert.Equal(v.Y, (p.X * m.M12) + (p.Y * m.M22) + m.OffsetY, 9);
        }
    }

    [Theory]
    [InlineData(0, 90)]
    [InlineData(90, 0)]
    [InlineData(90, 270)]
    [InlineData(180, 90)]
    [InlineData(270, 0)]
    public void Display_rects_map_between_rotations(int from, int to)
    {
        // A tile of the old rotation is drawn at the rect it covers in the new rotation, and back again.
        var tile = new RectD(64, 128, 256, 256);
        var mapped = PageTransform.RotateDisplayRect(tile, A4, from, to);
        var back = PageTransform.RotateDisplayRect(mapped, A4, to, from);
        Assert.Equal(tile.X, back.X, 9);
        Assert.Equal(tile.Y, back.Y, 9);
        Assert.Equal(tile.Width, back.Width, 9);
        Assert.Equal(tile.Height, back.Height, 9);

        // The whole display area maps onto the whole display area of the other rotation.
        var fromSize = new PageRef(0, 0, from).Apply(A4);
        var whole = PageTransform.RotateDisplayRect(new RectD(0, 0, fromSize.Width, fromSize.Height), A4, from, to);
        var toSize = new PageRef(0, 0, to).Apply(A4);
        Assert.Equal(new RectD(0, 0, toSize.Width, toSize.Height), whole);
    }

    // ---------------------------------------------------------------- text cache

    private sealed class CountingProvider : IPageTextProvider
    {
        public ConcurrentBag<PageRef> Requests { get; } = new();

        public PageText GetPageText(PageRef page, CancellationToken cancellationToken)
        {
            Requests.Add(page);
            return SyntheticPage.Build(new[] { "Text der Seite" }, page: page.SourcePageIndex);
        }
    }

    [Fact]
    public async Task Text_cache_stays_valid_when_a_page_is_rotated()
    {
        var provider = new CountingProvider();
        using var cache = new PageTextCache(provider);
        var page = new PageRef(1, 3);

        var upright = await cache.GetAsync(page);
        foreach (var rotation in AllRotations)
        {
            Assert.True(cache.TryGet(page with { Rotation = rotation }, out var text));
            Assert.Same(upright, text);
            Assert.Same(upright, await cache.GetAsync(page with { Rotation = rotation }));
        }

        // Only one load, always for rotation 0 (page coordinates).
        Assert.Equal(new[] { page }, provider.Requests);
    }

    [Fact]
    public async Task Text_of_a_rotated_page_is_loaded_in_page_coordinates()
    {
        var provider = new CountingProvider();
        using var cache = new PageTextCache(provider);

        await cache.GetAsync(new PageRef(2, 0, 270));

        Assert.Equal(new[] { new PageRef(2, 0) }, provider.Requests);
        Assert.True(cache.TryGet(new PageRef(2, 0, 90), out _));
    }
}
