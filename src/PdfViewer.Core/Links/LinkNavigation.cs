using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Links;

/// <summary>
/// A position in a document to return to (J4.7): the source page (so it stays valid when pages are reordered), its
/// displayed index when it was recorded (to pick the right copy of a duplicated page), the distance of the viewport's
/// top from the page's top in points (zoom independent) and the horizontal scroll offset.
/// </summary>
public readonly record struct NavigationPoint(PageRef Page, int PageIndex, double TopInPage, double OffsetX);

/// <summary>
/// Back and forward through internal link jumps of one document (J4.7; held by the session, so every tab has its own).
/// A jump records where the view was; Alt+Left returns there and remembers the place left for Alt+Right. A new jump
/// clears the forward list, as in a browser. At most <see cref="MaxEntries"/> places are kept.
/// </summary>
public sealed class NavigationHistory
{
    public const int MaxEntries = 50;

    private readonly List<NavigationPoint> _back = new();
    private readonly List<NavigationPoint> _forward = new();

    public bool CanGoBack => _back.Count > 0;

    public bool CanGoForward => _forward.Count > 0;

    public int BackCount => _back.Count;

    /// <summary>A jump leaves <paramref name="current"/>: it becomes the place Alt+Left returns to.</summary>
    public void Push(NavigationPoint current)
    {
        Add(_back, current);
        _forward.Clear();
    }

    /// <summary>
    /// The place to return to (null if none); <paramref name="current"/> is kept for <see cref="Forward"/>. Places for
    /// which <paramref name="isValid"/> says no (their page was deleted) are dropped on the way.
    /// </summary>
    public NavigationPoint? Back(NavigationPoint current, Func<NavigationPoint, bool>? isValid = null) => Take(_back, _forward, current, isValid);

    /// <summary>The place left by <see cref="Back"/> (null if none); <paramref name="current"/> goes back on the back list.</summary>
    public NavigationPoint? Forward(NavigationPoint current, Func<NavigationPoint, bool>? isValid = null) => Take(_forward, _back, current, isValid);

    public void Clear()
    {
        _back.Clear();
        _forward.Clear();
    }

    private static NavigationPoint? Take(List<NavigationPoint> from, List<NavigationPoint> to, NavigationPoint current, Func<NavigationPoint, bool>? isValid)
    {
        while (from.Count > 0)
        {
            var target = from[^1];
            from.RemoveAt(from.Count - 1);
            if (isValid is null || isValid(target))
            {
                Add(to, current);
                return target;
            }
        }

        return null;
    }

    private static void Add(List<NavigationPoint> list, NavigationPoint point)
    {
        list.Add(point);
        if (list.Count > MaxEntries)
        {
            list.RemoveAt(0);
        }
    }
}

/// <summary>Where internal links lead in the displayed page list (J4.7), pure logic.</summary>
public static class LinkNavigation
{
    /// <summary>
    /// The displayed index of a source page, or -1 if it is no longer shown (deleted). A page shown several times: the
    /// copy nearest to <paramref name="near"/> (the page the link is on, or where a back position was recorded); on equal
    /// distance the later one, since links lead forward more often.
    /// </summary>
    public static int FindPage(IReadOnlyList<PageRef> pages, int sourceId, int sourcePageIndex, int near)
    {
        var best = -1;
        for (var i = 0; i < pages.Count; i++)
        {
            if (pages[i].SourceId != sourceId || pages[i].SourcePageIndex != sourcePageIndex)
            {
                continue;
            }

            if (best < 0 || Math.Abs(i - near) <= Math.Abs(best - near))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>The displayed page an internal link of displayed page <paramref name="linkPage"/> leads to, or -1.</summary>
    public static int TargetPage(IReadOnlyList<PageRef> pages, int linkPage, LinkDestination destination)
    {
        if (linkPage < 0 || linkPage >= pages.Count)
        {
            return -1;
        }

        return FindPage(pages, pages[linkPage].SourceId, destination.PageIndex, linkPage);
    }
}
