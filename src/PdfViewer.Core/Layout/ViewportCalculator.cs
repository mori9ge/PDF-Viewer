using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Layout;

/// <summary>A tile that should be present, with its position in layout units and its priority (lower = sooner).</summary>
public readonly record struct TileRequest(TileSpec Tile, RectD LayoutRect, double Priority, bool IsVisible);

/// <summary>
/// Determines which tiles are needed for a viewport: all visible tiles plus a prefetch margin above and
/// below. Visible tiles come first, ordered by distance to the viewport center; prefetch tiles follow.
/// Only pages intersecting the extended viewport are touched (binary search), independent of page count.
/// </summary>
public static class ViewportCalculator
{
    private const double PrefetchPriorityOffset = 1e9;

    /// <param name="layout">Current layout (exact zoom).</param>
    /// <param name="viewport">Visible region in layout units.</param>
    /// <param name="grid">Tile grid of the quantized render level.</param>
    /// <param name="pageAt">Maps a displayed page index to its source page (tile keys use source pages).</param>
    /// <param name="prefetchFactor">Extra margin above and below, as a fraction of the viewport height.</param>
    /// <param name="revisionAt">Highlight revision of a displayed page (part of the tile key); null = 0.</param>
    public static List<TileRequest> Calculate(DocumentLayout layout, RectD viewport, TileGrid grid, Func<int, PageRef> pageAt, double prefetchFactor = 0.5, Func<int, long>? revisionAt = null)
    {
        var result = new List<TileRequest>();
        if (layout.PageCount == 0 || viewport.IsEmpty)
        {
            return result;
        }

        var margin = viewport.Height * Math.Max(0, prefetchFactor);
        var extended = RectD.FromLtrb(viewport.Left, viewport.Top - margin, viewport.Right, viewport.Bottom + margin);
        var center = viewport.Center;

        var (first, last) = layout.GetPagesInRange(extended.Top, extended.Bottom);
        for (var page = first; page <= last; page++)
        {
            var pageRect = layout.GetPageRect(page);
            var region = pageRect.Intersect(extended);
            if (region.IsEmpty)
            {
                continue;
            }

            var pageSize = layout.GetPageSizeInPoints(page);
            var pageRef = pageAt(page);
            var revision = revisionAt?.Invoke(page) ?? 0;
            var regionPts = new RectD(
                (region.X - pageRect.X) / layout.Scale,
                (region.Y - pageRect.Y) / layout.Scale,
                region.Width / layout.Scale,
                region.Height / layout.Scale);

            var (c0, c1, r0, r1) = grid.GetTileRange(regionPts, pageSize);
            for (var row = r0; row <= r1; row++)
            {
                for (var col = c0; col <= c1; col++)
                {
                    var tile = grid.GetTile(pageRef, col, row, pageSize, revision);
                    var layoutRect = layout.DisplayToLayoutRect(page, tile.SourceRect);
                    var visible = layoutRect.IntersectsWith(viewport);
                    var distance = layoutRect.DistanceTo(center);
                    var priority = visible ? distance : PrefetchPriorityOffset + distance;
                    result.Add(new TileRequest(tile, layoutRect, priority, visible));
                }
            }
        }

        result.Sort(static (a, b) => a.Priority.CompareTo(b.Priority));
        return result;
    }
}
