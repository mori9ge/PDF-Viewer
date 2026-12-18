using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Rendering;

/// <summary>
/// Identifies one tile: source page (with rotation), grid position and quantized zoom level (in percent, e.g. 150).
/// Keyed by <see cref="PageRef"/>, not by the displayed page number, so reordering pages keeps all cached tiles.
/// The tile grid depends on the render DPI as well; the tile cache is cleared when DPI changes,
/// so DPI does not need to be part of the key. <see cref="AnnotationRevision"/> is the page's
/// <see cref="Annotations.PageAnnotations.HighlightRevision"/>: highlights are multiplied into the tile, so changing them
/// needs new tiles (0 = no highlights).
/// </summary>
public readonly record struct TileKey(PageRef Page, int Col, int Row, int ZoomLevel, long AnnotationRevision = 0)
{
    public override string ToString() => AnnotationRevision == 0 ? $"{Page} c{Col} r{Row} z{ZoomLevel}" : $"{Page} c{Col} r{Row} z{ZoomLevel} a{AnnotationRevision}";
}
