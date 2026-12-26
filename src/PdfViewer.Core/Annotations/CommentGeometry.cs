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
    public const double SignSize = 20;

    /// <summary>Distance of the signs from the edge of the page and from each other.</summary>
    public const double SignMargin = 4;

    /// <summary>A sign stands beside the middle of its mark, but never further below its top than this.</summary>
    private const double SignDepth = 60;

    /// <summary>Height of the card at which its connecting line ends: the name of the author.</summary>
    private const double LineDepth = 60;

    /// <summary>Distance between mark and card, and between card and the edge of the view.</summary>
    public const double Gap = 8;

    /// <summary>Length of the line between sign and card where there is room.</summary>
    public const double LineLength = 24;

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

    /// <summary>The annotation has a comment and does not look like one by itself.</summary>
    public static bool HasSign(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation.HasComment && annotation is not ForeignComment { HasIcon: true };
    }

    /// <summary>
    /// The signs of a page (decision 186): one below the other at the right edge of the page as seen on screen, each at the height of
    /// its mark. If the page is wider than the view, they stand at the edge of the view. Signs that would overlap move down, at the
    /// lower end of the page up.
    /// </summary>
    /// <param name="annotations">The annotations of the page; those without a sign are skipped.</param>
    /// <param name="viewRight">Right edge of the view.</param>
    public static IReadOnlyList<(Annotation Annotation, RectD Sign)> Signs(IReadOnlyList<Annotation> annotations, PageTransform toView, double viewRight)
    {
        ArgumentNullException.ThrowIfNull(annotations);
        var signs = annotations.Where(HasSign).Select(a => (Annotation: a, Sign: SignPlace(a, toView, viewRight))).OrderBy(s => s.Sign.Y).ToArray();
        const double step = SignSize + SignMargin;
        for (var i = 1; i < signs.Length; i++)
        {
            signs[i].Sign = signs[i].Sign with { Y = Math.Max(signs[i].Sign.Y, signs[i - 1].Sign.Y + step) };
        }

        var page = toView.ToView(toView.PageBox);
        var lowest = page.Bottom - SignSize;
        for (var i = signs.Length - 1; i >= 0 && signs[i].Sign.Y > lowest; i--, lowest -= step)
        {
            signs[i].Sign = signs[i].Sign with { Y = Math.Max(page.Top, lowest) };
        }

        return signs;
    }

    /// <summary>Where the sign of a mark stands if it is the only one, also for a comment that is still being written.</summary>
    public static RectD SignPlace(Annotation annotation, PageTransform toView, double viewRight)
    {
        var mark = Anchor(annotation, toView);
        var page = toView.ToView(toView.PageBox);
        return MoveInto(
            new RectD(Math.Min(page.Right, viewRight) - SignMargin - SignSize, mark.Top + Math.Min(mark.Height / 2, SignDepth) - (SignSize / 2), SignSize, SignSize), page);
    }

    /// <summary>
    /// Upper left corner of the card: right of the sign, else between mark and sign, else beside the mark over the sign, else below, above or left
    /// of the mark; always completely inside <paramref name="area"/>. If the mark fills the view, the card lies on it at the lower right.
    /// </summary>
    /// <param name="sign">The sign, or where it will be; its middle is the height of the card.</param>
    /// <param name="card">Its size; at most that of the area (<see cref="Fit"/>).</param>
    /// <param name="area">The visible part of the view.</param>
    public static PointD PlaceCard(RectD mark, RectD sign, SizeD card, RectD area)
    {
        var inner = area.Inflate(-Gap, -Gap);
        PointD At(double x, double y)
        {
            var r = MoveInto(new RectD(x, y, card.Width, card.Height), inner);
            return new PointD(r.X, r.Y);
        }

        var beside = sign.Center.Y - LineDepth;
        var right = inner.Right - card.Width;
        if (Math.Max(sign.Right, mark.Right) + LineLength <= right)
        {
            return At(Math.Max(sign.Right, mark.Right) + LineLength, beside);
        }

        var beforeSign = sign.Left - Gap - card.Width;
        if (mark.Right + Gap <= beforeSign && beforeSign <= right)
        {
            return At(beforeSign, beside);
        }

        if (mark.Right + Gap <= right)
        {
            return At(right, beside) with { X = Math.Min(Math.Max(right, sign.Right - card.Width), area.Right - card.Width) }; // over all of the sign
        }

        // The sign stays visible above or below the card.
        if (Math.Max(mark.Bottom, sign.Bottom) + Gap + card.Height <= inner.Bottom)
        {
            return At(right, Math.Max(mark.Bottom, sign.Bottom) + Gap);
        }

        if (Math.Min(mark.Top, sign.Top) - Gap - card.Height >= inner.Top)
        {
            return At(right, Math.Min(mark.Top, sign.Top) - Gap - card.Height);
        }

        return mark.Left - Gap - card.Width >= inner.Left ? At(mark.Left - Gap - card.Width, beside) : At(right, inner.Bottom - card.Height);
    }

    /// <summary>
    /// The line from the sign to the card, or from the mark while there is no sign or the card covers it; null if the card does not
    /// stand to the right.
    /// </summary>
    /// <param name="sign">Null for a comment that is still being written.</param>
    public static (PointD From, PointD To)? Connector(RectD mark, RectD? sign, RectD card)
    {
        var from = sign is { } s && s.Right <= card.Left ? new PointD(s.Right, s.Center.Y) : new PointD(mark.Right, mark.Top + Math.Min(mark.Height / 2, SignDepth));
        return from.X >= card.Left ? null : (from, new PointD(card.Left, Math.Clamp(from.Y, card.Top + Math.Min(Gap, card.Height / 2), card.Bottom - Math.Min(Gap, card.Height / 2))));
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
