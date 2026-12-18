using PdfViewer.Core.Layout;
using PdfViewer.Core.Scrolling;

namespace PdfViewer.Core.Sessions;

/// <summary>
/// The scroll position of a document in page coordinates (decision 88): when a tab moves into a window of another size or
/// onto a monitor with another scaling, the offsets of the old viewport would show another part of the document (the
/// horizontal centering and the page "being read" depend on the viewport). The view therefore also remembers the page
/// point at the top center of its viewport and, restored into a viewport of another size, puts that point back at the
/// top center (horizontally clamped, or centered when the document is narrower than the viewport). Restored into a
/// viewport of the same size, the offsets are reused exactly, so a plain tab switch stays pixel-identical.
/// </summary>
public static class ViewAnchoring
{
    /// <summary>Viewports differing by less than this (DIP) count as the same size.</summary>
    private const double SameSizeTolerance = 0.5;

    /// <summary>The view state of a view with the given layout, offsets (layout units) and viewport (DIP).</summary>
    public static ViewState Capture(DocumentLayout layout, double offsetX, double offsetY, SizeD viewport, int currentPage)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var state = new ViewState(layout.Zoom, offsetX, offsetY, currentPage) { Viewport = viewport };
        if (layout.PageCount == 0 || viewport.Width <= 0 || viewport.Height <= 0)
        {
            return state;
        }

        var layoutPoint = TopCenter(layout, offsetX, offsetY, viewport);
        var page = layout.GetPageIndexAt(layoutPoint.Y);
        return page < 0 ? state : state with { Anchor = new ViewAnchor(page, layout.ToPagePoint(page, layoutPoint)) };
    }

    /// <summary>
    /// Offsets (layout units, not clamped vertically) that show <paramref name="view"/> in a viewport of
    /// <paramref name="viewport"/> with <paramref name="layout"/> (built with the view's zoom): the stored offsets for the
    /// same viewport size, else the anchor at the top center.
    /// </summary>
    public static PointD Restore(ViewState view, DocumentLayout layout, SizeD viewport)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(layout);
        var stored = new PointD(view.OffsetX, view.OffsetY);
        if (view.Anchor is not { } anchor || anchor.Page < 0 || anchor.Page >= layout.PageCount || viewport.Width <= 0 || viewport.Height <= 0
            || IsSameSize(view.Viewport, viewport))
        {
            return stored;
        }

        var point = layout.ToLayoutPoint(anchor.Page, anchor.PagePoint);
        return new PointD(HorizontalScroll.AnchoredOffset(point.X, viewport.Width / 2, layout.TotalWidth, viewport.Width), point.Y);
    }

    /// <summary>The layout point at the top center of the viewport.</summary>
    public static PointD TopCenter(DocumentLayout layout, double offsetX, double offsetY, SizeD viewport)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new PointD(HorizontalScroll.ViewToLayout(viewport.Width / 2, offsetX, layout.TotalWidth, viewport.Width), offsetY);
    }

    private static bool IsSameSize(SizeD a, SizeD b) =>
        Math.Abs(a.Width - b.Width) < SameSizeTolerance && Math.Abs(a.Height - b.Height) < SameSizeTolerance;
}
