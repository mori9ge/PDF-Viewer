using PdfViewer.Core.Layout;

namespace PdfViewer.Core.Annotations;

/// <summary>
/// Where the parts of a comment are (pure, tested): the area drawn with the mouse in page coordinates; the sign at the page edge and the
/// height of the card in view coordinates (DIPs, they never grow with the zoom).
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

    /// <summary>A page up to this much wider than the view counts as seen as a whole: usually only its margins are cut off.</summary>
    private const double NearlyFits = 1.3;

    /// <summary>Smaller pages would be of no use beside the comments.</summary>
    private const double MinZoomBeside = 0.5;

    /// <summary>Distance between the card and the edges of its pane.</summary>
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
    /// Upper edge of the card in the pane beside the page (decision 188): at the height of its sign, moved only as far as needed to be
    /// completely in the pane.
    /// </summary>
    /// <param name="lineY">Middle of the sign.</param>
    /// <param name="cardHeight">At most <paramref name="paneHeight"/> without the gaps.</param>
    public static double PlaceCard(double lineY, double cardHeight, double paneHeight) =>
        Math.Max(Gap, Math.Min(lineY - LineDepth, paneHeight - Gap - cardHeight));

    /// <summary>
    /// The zoom that keeps the page readable as a whole when the pane makes the view narrower; null: the current one stays. It stays if the
    /// page still fits, and if the user has zoomed in: a page much wider than the view was not seen as a whole before either.
    /// </summary>
    /// <param name="pageWidth">Width of the shown page at <paramref name="zoom"/>.</param>
    /// <param name="margin">Margin at each side, which does not grow with the zoom.</param>
    public static double? ZoomBeside(double zoom, double pageWidth, double margin, double viewBefore, double viewAfter)
    {
        var margins = 2 * margin;
        if (pageWidth + margins <= viewAfter || pageWidth + margins > viewBefore * NearlyFits)
        {
            return null;
        }

        var fits = Math.Floor(100 * zoom * (viewAfter - margins) / pageWidth) / 100;
        return Math.Min(zoom, Math.Max(MinZoomBeside, fits));
    }

    /// <summary>The line from the sign, or from the mark while there is no sign, to the card at the right.</summary>
    /// <param name="sign">Null for a comment that is still being written.</param>
    /// <param name="viewRight">Right edge of the view: a mark that goes on behind it is left there.</param>
    public static (PointD From, PointD To) Connector(RectD mark, RectD? sign, double viewRight, RectD card)
    {
        var from = sign is { } s ? new PointD(s.Right, s.Center.Y) : new PointD(Math.Min(mark.Right, viewRight), mark.Top + Math.Min(mark.Height / 2, SignDepth));
        var margin = Math.Min(Gap, card.Height / 2);
        return (from, new PointD(card.Left, Math.Clamp(from.Y, card.Top + margin, card.Bottom - margin)));
    }

    /// <summary>Moved as little as possible to lie inside; larger than the area: its upper left corner.</summary>
    private static RectD MoveInto(RectD rect, RectD area) => new(
        Math.Max(area.Left, Math.Min(rect.X, area.Right - rect.Width)),
        Math.Max(area.Top, Math.Min(rect.Y, area.Bottom - rect.Height)),
        rect.Width,
        rect.Height);
}
