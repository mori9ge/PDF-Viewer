using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Core.Layout;

/// <summary>One tile: its key, the page region it covers (points) and its bitmap size (device pixels).</summary>
public readonly record struct TileSpec(TileKey Key, RectD SourceRect, int PixelWidth, int PixelHeight)
{
    public long ByteSize => (long)PixelWidth * PixelHeight * 4;
}

/// <summary>
/// Pixel-aligned tile grid of a page for one zoom level and DPI. Tiles are square with
/// <see cref="TilePixelSize"/> device pixels; edge tiles are cut to the page size.
/// </summary>
public sealed class TileGrid
{
    /// <summary>Tile edge length at 96 DPI. Scaled with DPI and clamped to 256..512 px.</summary>
    public const int BaseTileSize = 256;
    public const int MaxTileSize = 512;

    public TileGrid(int zoomLevelPercent, double dpiScale)
        : this(zoomLevelPercent, dpiScale, TileSizeForDpi(dpiScale))
    {
    }

    public TileGrid(int zoomLevelPercent, double dpiScale, int tilePixelSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(zoomLevelPercent);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpiScale);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tilePixelSize);
        ZoomLevel = zoomLevelPercent;
        DpiScale = dpiScale;
        TilePixelSize = tilePixelSize;
        RenderScale = zoomLevelPercent / 100.0 * DocumentLayout.DipsPerPoint * dpiScale;
        TileSizeInPoints = tilePixelSize / RenderScale;
    }

    public int ZoomLevel { get; }
    public double DpiScale { get; }
    public int TilePixelSize { get; }

    /// <summary>Device pixels per PDF point.</summary>
    public double RenderScale { get; }

    public double TileSizeInPoints { get; }

    public static int TileSizeForDpi(double dpiScale) =>
        Math.Clamp((int)Math.Round(BaseTileSize * dpiScale), BaseTileSize, MaxTileSize);

    /// <summary>Full page size in device pixels at this level.</summary>
    public (int Width, int Height) GetPagePixelSize(SizeD pageSizeInPoints) =>
        (PixelCeiling(pageSizeInPoints.Width * RenderScale), PixelCeiling(pageSizeInPoints.Height * RenderScale));

    public (int Cols, int Rows) GetGridSize(SizeD pageSizeInPoints)
    {
        var (w, h) = GetPagePixelSize(pageSizeInPoints);
        return ((w + TilePixelSize - 1) / TilePixelSize, (h + TilePixelSize - 1) / TilePixelSize);
    }

    /// <param name="annotationRevision">Highlight revision of the page (part of the key, see <see cref="TileKey"/>).</param>
    public TileSpec GetTile(PageRef page, int col, int row, SizeD pageSizeInPoints, long annotationRevision = 0)
    {
        var (pw, ph) = GetPagePixelSize(pageSizeInPoints);
        var x = col * TilePixelSize;
        var y = row * TilePixelSize;
        var w = Math.Min(TilePixelSize, pw - x);
        var h = Math.Min(TilePixelSize, ph - y);
        if (w <= 0 || h <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(col), $"Tile {col}/{row} is outside page {page}.");
        }

        var source = new RectD(x / RenderScale, y / RenderScale, w / RenderScale, h / RenderScale);
        return new TileSpec(new TileKey(page, col, row, ZoomLevel, annotationRevision), source, w, h);
    }

    /// <summary>Inclusive col/row ranges of tiles intersecting a page region given in points.</summary>
    public (int Col0, int Col1, int Row0, int Row1) GetTileRange(RectD pageRegionInPoints, SizeD pageSizeInPoints)
    {
        var (cols, rows) = GetGridSize(pageSizeInPoints);
        var t = TileSizeInPoints;
        var c0 = Math.Clamp((int)Math.Floor(pageRegionInPoints.Left / t), 0, cols - 1);
        var c1 = Math.Clamp((int)Math.Ceiling(pageRegionInPoints.Right / t) - 1, 0, cols - 1);
        var r0 = Math.Clamp((int)Math.Floor(pageRegionInPoints.Top / t), 0, rows - 1);
        var r1 = Math.Clamp((int)Math.Ceiling(pageRegionInPoints.Bottom / t) - 1, 0, rows - 1);
        return (c0, Math.Max(c0, c1), r0, Math.Max(r0, r1));
    }

    // Tolerates floating point noise (e.g. 1000.0000001 -> 1000).
    private static int PixelCeiling(double value) => Math.Max(1, (int)Math.Ceiling(value - 1e-6));
}
