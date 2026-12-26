using PdfViewer.Core.Search;
using PdfViewer.Core.Selection;

namespace PdfViewer.Core.Sessions;

/// <summary>
/// Where the main view of a document stood when its tab was left: zoom, scroll offsets (layout units of the main view)
/// and the page being read. Restored when the tab is activated again; <see cref="IsSet"/> is false for a document that
/// was never shown (it opens at the top, horizontally centered).
/// </summary>
public sealed record ViewState(double Zoom, double OffsetX, double OffsetY, int CurrentPage)
{
    public static ViewState Initial { get; } = new(1, double.NaN, 0, 0);

    /// <summary>False for <see cref="Initial"/>: the view chooses its start position itself.</summary>
    public bool IsSet => !double.IsNaN(OffsetX);

    /// <summary>
    /// The document point at the top center of the viewport when the state was captured (page and page coordinates),
    /// or null. Restoring into a viewport of another size (the tab moved into another window, another monitor scaling)
    /// puts this point back at the top center instead of reusing the offsets (decision 88, <see cref="ViewAnchoring"/>).
    /// </summary>
    public ViewAnchor? Anchor { get; init; }

    /// <summary>Size of the viewport when the state was captured (DIP); empty when unknown.</summary>
    public SizeD Viewport { get; init; }
}

/// <summary>A document point in page coordinates: displayed page index and the point on that page (display points).</summary>
public readonly record struct ViewAnchor(int Page, PointD PagePoint);

/// <summary>Sidebar of a document: selected pages (with anchor and focus for Shift ranges) and scroll position.</summary>
public sealed record SidebarState(IReadOnlyList<int> SelectedPages, int Anchor, int Focus, double OffsetY)
{
    public static SidebarState Initial { get; } = new(Array.Empty<int>(), -1, -1, 0);

    /// <summary>
    /// The page at the top when the state was captured, or null: the sidebar may have another width (and thumbnails of another
    /// height) when the tab is shown again, then <see cref="OffsetY"/> would be a different page.
    /// </summary>
    public Layout.ThumbnailAnchor? Top { get; init; }
}

/// <summary>
/// Search of a document: the query, the hits found so far and the current hit. A search that was still running when
/// the tab was left is not <see cref="Complete"/>: it runs again when the tab is activated with the search popup open.
/// A complete search for the window's current query and case option is shown again without searching (decision 67).
/// </summary>
public sealed record SearchState(string Query, IReadOnlyList<SearchHit> Hits, int CurrentHit, bool Complete, bool MatchCase = false, bool LimitReached = false)
{
    public static SearchState Empty { get; } = new(string.Empty, Array.Empty<SearchHit>(), -1, true);

    public bool IsEmpty => Query.Length == 0;
}

/// <summary>Text selection of a document (anchor, focus and text stream of the <see cref="SelectionModel"/>).</summary>
public sealed record SelectionSnapshot(TextPosition? Anchor, TextPosition? Focus, int Stream)
{
    public static SelectionSnapshot Empty { get; } = new(null, null, 0);
}
