namespace PdfViewer.Core.Layout;

/// <summary>
/// Tiles are only rendered at a few quantized zoom levels. Any zoom in between is displayed by scaling
/// the tiles of the next higher level, so continuous zooming never invalidates the cache.
/// </summary>
public static class ZoomLevels
{
    /// <summary>Render levels in percent, ascending.</summary>
    public static IReadOnlyList<int> Percents { get; } = new[] { 25, 50, 75, 100, 150, 200, 300, 400, 600, 800 };

    public const double MinZoom = 0.1;
    public const double MaxZoom = 8.0;

    public static double Clamp(double zoom) => Math.Clamp(zoom, MinZoom, MaxZoom);

    /// <summary>
    /// The smallest render level that is at least as large as <paramref name="zoom"/>, so tiles are only
    /// ever scaled down (sharp). Zooms above the largest level use the largest level.
    /// </summary>
    public static int Quantize(double zoom)
    {
        var percent = zoom * 100;
        foreach (var level in Percents)
        {
            if (level >= percent - 0.5)
            {
                return level;
            }
        }

        return Percents[^1];
    }

    /// <summary>Next zoom step for the +/- buttons (direction &gt; 0 zooms in).</summary>
    public static double Step(double zoom, int direction)
    {
        var percent = zoom * 100;
        if (direction > 0)
        {
            foreach (var level in Percents)
            {
                if (level > percent + 0.5)
                {
                    return level / 100.0;
                }
            }

            return MaxZoom;
        }

        for (var i = Percents.Count - 1; i >= 0; i--)
        {
            if (Percents[i] < percent - 0.5)
            {
                return Percents[i] / 100.0;
            }
        }

        return MinZoom;
    }
}
