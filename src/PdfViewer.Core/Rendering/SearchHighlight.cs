using PdfViewer.Core.Annotations;

namespace PdfViewer.Core.Rendering;

/// <summary>The part of a tile a search hit covers, in the tile's own pixels.</summary>
/// <param name="X">Left pixel of the patch in the tile (inclusive).</param>
/// <param name="Y">Top pixel of the patch in the tile (inclusive).</param>
/// <param name="Width">Width of the patch in pixels.</param>
/// <param name="Height">Height of the patch in pixels.</param>
/// <param name="Hit">The hit rectangle relative to the patch, in (fractional) pixels: the area to multiply.</param>
public readonly record struct TilePatch(int X, int Y, int Width, int Height, RectD Hit);

/// <summary>
/// Search hits as a highlighter (L1, decision 91): the hit is multiplied into the pixels of the page as displayed
/// (<c>result = pixel × color / 255</c>, the same blend as <see cref="HighlightCompositor"/>), so black text stays black
/// and sharp and only the paper takes the color. Unlike text highlights, search hits are not rendered into the cached
/// tiles: the view copies the covered part of a drawn tile, multiplies it and draws that patch over the tile. Closing the
/// search therefore leaves no trace, and the tiles are never rendered again for a search.
/// <para>
/// All geometry is in the tile's own pixel grid, so the patch lies exactly on the tile pixels it replaces at every zoom
/// level, DPI and page rotation (the hit rectangle is already mapped to the view through the page transform). The hit's
/// edges are blended by covered area; nothing outside the hit rectangle changes (no frame, nothing of the letter before).
/// </para>
/// </summary>
public static class SearchHighlight
{
    /// <summary>
    /// Unchanged pixels kept around the multiplied area: when the view draws the tile scaled (zoom between two render
    /// levels), the edge of the patch is filtered like the tile beneath it.
    /// </summary>
    public const int Margin = 1;

    /// <summary>
    /// The patch of a tile for a hit. <paramref name="tileView"/> is where the tile is drawn (any units, e.g. DIP), with
    /// <paramref name="tileWidth"/> × <paramref name="tileHeight"/> pixels; <paramref name="hitView"/> the hit rectangle
    /// in the same units. Null when the hit does not touch the tile.
    /// </summary>
    public static TilePatch? GetPatch(RectD tileView, int tileWidth, int tileHeight, RectD hitView)
    {
        if (tileWidth <= 0 || tileHeight <= 0 || tileView.IsEmpty || hitView.IsEmpty)
        {
            return null;
        }

        var sx = tileWidth / tileView.Width;
        var sy = tileHeight / tileView.Height;
        var hit = new RectD((hitView.X - tileView.X) * sx, (hitView.Y - tileView.Y) * sy, hitView.Width * sx, hitView.Height * sy)
            .Intersect(new RectD(0, 0, tileWidth, tileHeight));
        if (hit.IsEmpty || hit.Width < 1e-6 || hit.Height < 1e-6)
        {
            return null;
        }

        var x0 = Math.Max(0, (int)Math.Floor(hit.Left) - Margin);
        var y0 = Math.Max(0, (int)Math.Floor(hit.Top) - Margin);
        var x1 = Math.Min(tileWidth, (int)Math.Ceiling(hit.Right) + Margin);
        var y1 = Math.Min(tileHeight, (int)Math.Ceiling(hit.Bottom) + Margin);
        return new TilePatch(x0, y0, x1 - x0, y1 - y0, new RectD(hit.X - x0, hit.Y - y0, hit.Width, hit.Height));
    }

    /// <summary>The patch in the units of <paramref name="tileView"/> (where to draw it).</summary>
    public static RectD PatchView(RectD tileView, int tileWidth, int tileHeight, TilePatch patch)
    {
        var sx = tileView.Width / tileWidth;
        var sy = tileView.Height / tileHeight;
        return new RectD(tileView.X + (patch.X * sx), tileView.Y + (patch.Y * sy), patch.Width * sx, patch.Height * sy);
    }

    /// <summary>
    /// Multiplies the hit area of a patch (BGRA/BGR32 pixels as copied from the tile, <paramref name="stride"/> bytes per
    /// row) with the marker color <paramref name="color"/> (the app's design tokens: yellow, orange for the current hit);
    /// edge pixels by their covered area.
    /// </summary>
    public static void Apply(byte[] pixels, int stride, TilePatch patch, AnnotationColor color)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        HighlightCompositor.Multiply(new PixelBuffer(patch.Width, patch.Height, stride, pixels), patch.Hit, color);
    }
}
