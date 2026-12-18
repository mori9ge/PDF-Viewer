using PdfViewer.Core.Annotations;
using PdfViewer.Core.Layout;

namespace PdfViewer.Core.Rendering;

/// <summary>
/// Multiplies text highlights into a rendered tile (BGRA): <c>result = pixel × color / 255</c> per channel, like a real
/// highlighter (blend mode Multiply). White paper takes the marker color, black text stays exactly black, colored
/// content is darkened like under a marker, and the text is as sharp as without the highlight because the tile itself
/// is rendered at the exact resolution. Edge pixels are blended by their covered area (no jagged edges at fractional
/// positions). Runs on the render worker after PDFium; cost is proportional to the highlighted area of the tile.
/// </summary>
public static class HighlightCompositor
{
    /// <summary>
    /// The transform from page coordinates to the pixels of a tile: rotation of the page, <paramref name="scale"/> pixels
    /// per point, origin so that <paramref name="tileSourceRect"/> (display points) starts at pixel 0,0.
    /// </summary>
    /// <param name="unrotatedPageSize">Page size at rotation 0 (points).</param>
    public static PageTransform TileTransform(SizeD unrotatedPageSize, int rotation, RectD tileSourceRect, double scale) =>
        new(new RectD(0, 0, unrotatedPageSize.Width, unrotatedPageSize.Height), rotation, scale, new PointD(-tileSourceRect.X * scale, -tileSourceRect.Y * scale));

    /// <summary>Multiplies all highlights into <paramref name="buffer"/>; returns the number of quads that touched it.</summary>
    public static int Apply(PixelBuffer buffer, PageTransform pageToPixels, IEnumerable<HighlightAnnotation> highlights)
    {
        var touched = 0;
        foreach (var highlight in highlights)
        {
            foreach (var quad in highlight.Quads)
            {
                if (Multiply(buffer, pageToPixels.ToView(quad.Bounds), highlight.Color))
                {
                    touched++;
                }
            }
        }

        return touched;
    }

    /// <summary>Multiplies one rectangle (pixel coordinates, fractional) with <paramref name="color"/>.</summary>
    public static bool Multiply(PixelBuffer buffer, RectD rect, AnnotationColor color)
    {
        var clipped = rect.Intersect(new RectD(0, 0, buffer.Width, buffer.Height));
        if (clipped.IsEmpty)
        {
            return false;
        }

        var x0 = (int)Math.Floor(clipped.Left);
        var x1 = (int)Math.Ceiling(clipped.Right);
        var y0 = (int)Math.Floor(clipped.Top);
        var y1 = (int)Math.Ceiling(clipped.Bottom);
        var pixels = buffer.Pixels;
        for (var y = y0; y < y1; y++)
        {
            var coverY = Math.Min(y + 1, clipped.Bottom) - Math.Max(y, clipped.Top);
            var row = y * buffer.Stride;
            for (var x = x0; x < x1; x++)
            {
                var coverage = coverY * (Math.Min(x + 1, clipped.Right) - Math.Max(x, clipped.Left));
                if (coverage <= 0)
                {
                    continue;
                }

                var i = row + (x * 4);
                pixels[i] = Blend(pixels[i], color.B, coverage);
                pixels[i + 1] = Blend(pixels[i + 1], color.G, coverage);
                pixels[i + 2] = Blend(pixels[i + 2], color.R, coverage);
            }
        }

        return true;
    }

    /// <summary>Multiply with partial coverage: c × (1 − a + a × k / 255).</summary>
    private static byte Blend(byte channel, byte multiplier, double coverage) =>
        (byte)Math.Round(channel * (1 - coverage + (coverage * multiplier / 255.0)));
}
