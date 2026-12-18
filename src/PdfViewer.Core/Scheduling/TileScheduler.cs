using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Core.Scheduling;

/// <summary>
/// Schedules tile renders. The work function receives the <see cref="TileSpec"/> (source rect and
/// pixel size) and produces the bitmap type of the host (frozen BitmapSource in the app).
/// </summary>
public sealed class TileScheduler<TBitmap> : JobScheduler<TileKey, TileSpec, TBitmap>
{
    public TileScheduler(
        Func<TileSpec, CancellationToken, TBitmap> render,
        Action<TileKey, TBitmap> completed,
        int maxConcurrency = 2,
        Action<TileKey, Exception>? failed = null)
        : base(render, completed, maxConcurrency, failed)
    {
    }

    /// <summary>Makes the scheduler work on exactly these tiles (in priority order); everything else is canceled.</summary>
    public void Update(IEnumerable<TileRequest> requests) =>
        SetWanted(requests.Select(r => (r.Tile.Key, r.Tile, r.Priority)));
}
