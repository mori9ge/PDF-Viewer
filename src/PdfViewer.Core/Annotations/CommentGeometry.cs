using PdfViewer.Core.Layout;

namespace PdfViewer.Core.Annotations;

/// <summary>
/// Where the parts of a comment are (pure, tested): the area drawn with the mouse in page coordinates; the sign at the mark and the
/// card with the text in view coordinates (DIPs, they never grow with the zoom).
/// </summary>
public static class CommentGeometry
{
    /// <summary>Smallest side of an area, in points; less is a click.</summary>
    public const double MinAreaSide = 5;

    /// <summary>Width and height of the sign.</summary>
    public const double SignSize = 16;

    /// <summary>Distance between mark and card, and between card and the edge of the view.</summary>
    public const double Gap = 8;

    /// <summary>The area between two points of a drag, limited to the page; null for a click.</summary>
    public static RectD? AreaFromDrag(PointD start, PointD end, RectD pageBox)
    {
        var area = RectD.FromLtrb(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y)).Intersect(pageBox);
        return area.Width < MinAreaSide || area.Height < MinAreaSide ? null : area;
    }

    /// <summary>The whole mark in the view, whatever the rotation of the page.</summary>
    public static RectD Anchor(Annotation annotation, PageTransform toView)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return toView.ToView(annotation.Bounds);
    }

    /// <summary>
    /// The sign: on the upper right corner of the first marked line as seen on screen, always completely on the page. Null if the
    /// annotation has no comment or already looks like one.
    /// </summary>
    public static RectD? Sign(Annotation annotation, PageTransform toView)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        if (!annotation.HasComment || annotation is ForeignComment { HasIcon: true })
        {
            return null;
        }

        var first = annotation switch
        {
            HighlightAnnotation { Quads.Count: > 0 } h => h.Quads[0].Bounds,
            ForeignComment { Quads.Count: > 0 } f => f.Quads[0].Bounds,
            _ => annotation.Bounds,
        };
        var corner = toView.ToView(first);
        return MoveInto(new RectD(corner.Right - (SignSize / 4), corner.Top - (SignSize * 3 / 4), SignSize, SignSize), toView.ToView(toView.PageBox));
    }

    /// <summary>
    /// Upper left corner of the card: right of the mark, else left, below or above of it, always completely inside
    /// <paramref name="area"/>. If the mark fills the view, the card lies on it at the lower right.
    /// </summary>
    /// <param name="card">Its size; at most that of the area (<see cref="Fit"/>).</param>
    /// <param name="area">The visible part of the view.</param>
    public static PointD PlaceCard(RectD anchor, SizeD card, RectD area)
    {
        var inner = area.Inflate(-Gap, -Gap);
        PointD At(double x, double y)
        {
            var r = MoveInto(new RectD(x, y, card.Width, card.Height), inner);
            return new PointD(r.X, r.Y);
        }

        if (anchor.Right + Gap + card.Width <= inner.Right)
        {
            return At(anchor.Right + Gap, anchor.Top);
        }

        if (anchor.Left - Gap - card.Width >= inner.Left)
        {
            return At(anchor.Left - Gap - card.Width, anchor.Top);
        }

        if (anchor.Bottom + Gap + card.Height <= inner.Bottom)
        {
            return At(anchor.Left, anchor.Bottom + Gap);
        }

        return anchor.Top - Gap - card.Height >= inner.Top
            ? At(anchor.Left, anchor.Top - Gap - card.Height)
            : At(inner.Right - card.Width, inner.Bottom - card.Height);
    }

    /// <summary>The largest card for this view, at most <paramref name="wanted"/>.</summary>
    public static SizeD Fit(SizeD wanted, RectD area) =>
        new(Math.Max(0, Math.Min(wanted.Width, area.Width - (2 * Gap))), Math.Max(0, Math.Min(wanted.Height, area.Height - (2 * Gap))));

    /// <summary>Moved as little as possible to lie inside; larger than the area: its upper left corner.</summary>
    private static RectD MoveInto(RectD rect, RectD area) => new(
        Math.Max(area.Left, Math.Min(rect.X, area.Right - rect.Width)),
        Math.Max(area.Top, Math.Min(rect.Y, area.Bottom - rect.Height)),
        rect.Width,
        rect.Height);
}
