namespace PdfViewer.Core.Links;

/// <summary>What a link on a page points to.</summary>
public enum PageLinkKind
{
    /// <summary>An address (URI action of a link annotation, or a URL recognized in the page text). Whether it may be
    /// opened decides <see cref="LinkPolicy"/>: only http and https.</summary>
    Uri,

    /// <summary>A place in the same document (/Dest or a GoTo action): table of contents, cross references.</summary>
    Internal,

    /// <summary>Anything else (launch a file, another PDF, JavaScript, named actions, a link without target). Never followed.</summary>
    Unsupported,
}

/// <summary>Where a link was found.</summary>
public enum PageLinkOrigin
{
    /// <summary>A /Link annotation of the page.</summary>
    Annotation,

    /// <summary>A URL written in the page text, recognized by PDFium (no annotation in the file).</summary>
    Text,
}

/// <summary>
/// Target of an internal link as the file states it: the page of the same source document and, if given, the point in
/// that page's PDF user space (/XYZ left top; /FitH top; /FitV left). The point is converted to page coordinates only
/// when the link is followed (<see cref="IPageLinkProvider.ResolveDestination"/>), because that needs the target page.
/// </summary>
/// <param name="PageIndex">0-based page index in the source document.</param>
/// <param name="UserX">Left edge in PDF user space, or null if the destination keeps the horizontal position.</param>
/// <param name="UserY">Top edge in PDF user space, or null if the destination keeps the vertical position.</param>
public readonly record struct LinkDestination(int PageIndex, double? UserX, double? UserY);

/// <summary>
/// An internal link target in page coordinates of the target page (points, origin top-left, the page's own /Rotate and
/// CropBox applied, the user rotation not applied, like text and annotations).
/// </summary>
/// <param name="SourcePageIndex">0-based page index in the source document.</param>
/// <param name="Left">Horizontal position, or null to keep the current one.</param>
/// <param name="Top">Vertical position, or null for the top of the page.</param>
public readonly record struct LinkJump(int SourcePageIndex, double? Left, double? Top);

/// <summary>
/// One link of a page. Rectangles are in page coordinates (see <see cref="Layout.PageTransform"/>), clipped to the visible
/// page (CropBox); a URL in the text spanning two lines has one rectangle per line, an annotation one per /QuadPoints quad
/// or its /Rect.
/// </summary>
/// <param name="Kind">What the link points to.</param>
/// <param name="Rects">Active areas in page coordinates (at least one).</param>
/// <param name="Target">The address as stored in the file or text (<see cref="PageLinkKind.Uri"/>), a file name or action
/// description for <see cref="PageLinkKind.Unsupported"/> links (diagnostics), otherwise null. Never opened as is: only the
/// result of <see cref="LinkPolicy.Evaluate"/> is.</param>
/// <param name="Destination">Target of an <see cref="PageLinkKind.Internal"/> link.</param>
/// <param name="Origin">Annotation or recognized text.</param>
public sealed record PageLink(PageLinkKind Kind, IReadOnlyList<RectD> Rects, string? Target, LinkDestination? Destination, PageLinkOrigin Origin)
{
    /// <summary>Union of <see cref="Rects"/>.</summary>
    public RectD Bounds { get; } = Rects.Aggregate(RectD.Empty, (a, r) => a.Union(r));

    /// <summary>
    /// The policy's verdict on <see cref="Target"/> for <see cref="PageLinkKind.Uri"/> links (computed once, on the worker
    /// that read the link), null for other kinds.
    /// </summary>
    public LinkCheck? Check { get; } = Kind == PageLinkKind.Uri ? LinkPolicy.Evaluate(Target, Origin) : null;

    /// <summary>
    /// True if a click follows the link: an address the policy allows, or an internal destination (J4.7; the view also
    /// checks that the target page is still shown). Only such links show the hand cursor, the tooltip and the context
    /// menu entries; a click on any other link shows a short status message.
    /// </summary>
    public bool CanOpen => Kind switch
    {
        PageLinkKind.Uri => Check is { IsAllowed: true },
        PageLinkKind.Internal => Destination is not null,
        _ => false,
    };

    /// <summary>True if the point (page coordinates) lies in one of the rectangles, enlarged by <paramref name="tolerance"/> points.</summary>
    public bool Contains(PointD point, double tolerance = 0)
    {
        foreach (var r in Rects)
        {
            if (r.Inflate(tolerance, tolerance).Contains(point))
            {
                return true;
            }
        }

        return false;
    }
}
