using PdfViewer.Core.Layout;

namespace PdfViewer.Core.Links;

/// <summary>
/// The links of one source page (immutable). Hit tests run on the UI thread and only compare rectangles: a page has a
/// few dozen links at most, a linear scan costs well under a microsecond per link.
/// </summary>
public sealed class PageLinks
{
    public PageLinks(IReadOnlyList<PageLink> items) => Items = items;

    /// <summary>A page without links (also the result for pages whose links could not be read).</summary>
    public static PageLinks Empty { get; } = new(Array.Empty<PageLink>());

    /// <summary>Annotation links in the file's order (later ones lie on top), then links recognized in the text.</summary>
    public IReadOnlyList<PageLink> Items { get; }

    public int Count => Items.Count;

    /// <summary>
    /// The link under a point in page coordinates: annotation links first (the topmost, i.e. the last in file order,
    /// wins), then URLs recognized in the text (an annotation over the same words is what the author placed there).
    /// </summary>
    /// <param name="tolerance">Extra reach around the rectangles in points.</param>
    public PageLink? HitTest(PointD pagePoint, double tolerance = 0)
    {
        PageLink? text = null;
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            var link = Items[i];
            if (!link.Contains(pagePoint, tolerance))
            {
                continue;
            }

            if (link.Origin == PageLinkOrigin.Annotation)
            {
                return link;
            }

            text ??= link;
        }

        return text;
    }

    /// <summary>
    /// The link under a point in view coordinates of a page shown through <paramref name="transform"/> (zoom, user
    /// rotation, CropBox offset): the view point goes through the one central transformation, the rectangles stay in page
    /// coordinates.
    /// </summary>
    /// <param name="toleranceView">Extra reach in view units (DIPs), converted with the transform's scale.</param>
    public PageLink? HitTest(PageTransform transform, PointD viewPoint, double toleranceView = 0)
    {
        var pagePoint = transform.ToPage(viewPoint);
        return transform.PageBox.Inflate(toleranceView / transform.Scale, toleranceView / transform.Scale).Contains(pagePoint)
            ? HitTest(pagePoint, toleranceView / transform.Scale)
            : null;
    }
}
