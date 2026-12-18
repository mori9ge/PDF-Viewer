using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Tests;

/// <summary>
/// L1/L2: search hits are multiplied into a copy of the tile pixels they cover (<see cref="SearchHighlight"/>): black text
/// stays black, white paper takes the marker color, nothing outside the hit changes (no frame, nothing of the letter
/// before), and the patch lies exactly on the tile's pixel grid at any scale.
/// </summary>
public class SearchHighlightTests
{
    // The app takes its colors from its design tokens; any two distinct marker colors do here.
    private static readonly AnnotationColor Yellow = new(255, 228, 92);
    private static readonly AnnotationColor Orange = new(255, 160, 64);

    [Fact]
    public void Black_stays_black_and_white_takes_the_marker_color()
    {
        var tile = new RectD(0, 0, 100, 100);
        var patch = SearchHighlight.GetPatch(tile, 100, 100, new RectD(10, 10, 20, 10))!.Value;
        var pixels = Fill(patch, 255);
        Set(pixels, patch, 15 - patch.X, 15 - patch.Y, 0); // a black text pixel

        SearchHighlight.Apply(pixels, patch.Width * 4, patch, Yellow);

        Assert.Equal((0, 0, 0), Get(pixels, patch, 15 - patch.X, 15 - patch.Y));
        var c = Yellow;
        Assert.Equal((c.B, c.G, c.R), Get(pixels, patch, 20 - patch.X, 12 - patch.Y));
    }

    [Fact]
    public void The_current_hit_differs_only_by_its_color()
    {
        var tile = new RectD(0, 0, 100, 100);
        var patch = SearchHighlight.GetPatch(tile, 100, 100, new RectD(10.5, 10.25, 20, 10))!.Value;
        var normal = Fill(patch, 255);
        var current = Fill(patch, 255);

        SearchHighlight.Apply(normal, patch.Width * 4, patch, Yellow);
        SearchHighlight.Apply(current, patch.Width * 4, patch, Orange);

        Assert.NotEqual(Yellow, Orange);
        for (var y = 0; y < patch.Height; y++)
        {
            for (var x = 0; x < patch.Width; x++)
            {
                var touched = x + 1 > patch.Hit.Left && x < patch.Hit.Right && y + 1 > patch.Hit.Top && y < patch.Hit.Bottom;
                if (!touched)
                {
                    // Outside the hit both are untouched: no frame, no border, no inflated rectangle.
                    Assert.Equal((255, 255, 255), Get(normal, patch, x, y));
                    Assert.Equal((255, 255, 255), Get(current, patch, x, y));
                }
            }
        }
    }

    [Fact]
    public void Pixels_left_of_the_hit_are_never_changed()
    {
        // The hit starts at 40.6 px: pixel 40 is blended by coverage (0.4), pixel 39 and everything left of it stays.
        var tile = new RectD(0, 0, 200, 50);
        var patch = SearchHighlight.GetPatch(tile, 200, 50, new RectD(40.6, 5, 30, 20))!.Value;
        var pixels = Fill(patch, 255);

        SearchHighlight.Apply(pixels, patch.Width * 4, patch, Orange);

        Assert.Equal(39, patch.X); // one unchanged margin pixel
        Assert.Equal((255, 255, 255), Get(pixels, patch, 0, 10));
        var edge = Get(pixels, patch, 1, 10);
        var full = Get(pixels, patch, 5, 10);
        Assert.True(edge.B > full.B && edge.B < 255, "the edge pixel is blended by its coverage");
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void The_patch_lies_on_the_tile_pixels_at_every_scale(double pixelsPerUnit)
    {
        // A tile of 256 units drawn at (300, 120) in the view, with 256 × scale pixels (DPI, render level).
        var tile = new RectD(300, 120, 256, 256);
        var size = (int)Math.Round(256 * pixelsPerUnit);
        var hit = new RectD(333.3, 150.7, 47.9, 11.2);

        var patch = SearchHighlight.GetPatch(tile, size, size, hit)!.Value;
        var view = SearchHighlight.PatchView(tile, size, size, patch);

        // Edges on the tile's pixel grid ...
        var unit = 256.0 / size;
        Assert.Equal(0, Math.IEEERemainder((view.X - tile.X) / unit, 1), 6);
        Assert.Equal(0, Math.IEEERemainder((view.Y - tile.Y) / unit, 1), 6);
        // ... covering the hit plus at most one margin pixel on each side.
        Assert.True(view.Left <= hit.Left && view.Right >= hit.Right && view.Top <= hit.Top && view.Bottom >= hit.Bottom);
        Assert.True(hit.Left - view.Left <= (2 * unit) + 1e-9 && view.Right - hit.Right <= (2 * unit) + 1e-9);
        // The hit in patch pixels maps back to the hit in the view.
        Assert.Equal(hit.Left, view.X + (patch.Hit.X * unit), 6);
        Assert.Equal(hit.Width, patch.Hit.Width * unit, 6);
    }

    [Fact]
    public void A_hit_beyond_the_tile_is_clipped_and_one_outside_gives_no_patch()
    {
        var tile = new RectD(0, 0, 100, 100);

        var clipped = SearchHighlight.GetPatch(tile, 100, 100, new RectD(90, 10, 30, 10))!.Value;
        Assert.Equal(100, clipped.X + clipped.Width);
        Assert.Equal(10, clipped.Hit.Width, 9);

        Assert.Null(SearchHighlight.GetPatch(tile, 100, 100, new RectD(120, 10, 30, 10)));
        Assert.Null(SearchHighlight.GetPatch(tile, 100, 100, RectD.Empty));
    }

    private static byte[] Fill(TilePatch patch, byte value) => Enumerable.Repeat(value, patch.Width * patch.Height * 4).ToArray();

    private static void Set(byte[] pixels, TilePatch patch, int x, int y, byte value)
    {
        var i = ((y * patch.Width) + x) * 4;
        pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
    }

    private static (int B, int G, int R) Get(byte[] pixels, TilePatch patch, int x, int y)
    {
        var i = ((y * patch.Width) + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }
}
