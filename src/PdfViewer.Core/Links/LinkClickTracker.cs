namespace PdfViewer.Core.Links;

/// <summary>
/// Click versus drag on a link (J4.3), pure logic: a press on a link only remembers it; the text selection starts as
/// usual. Moving the pointer by the system's minimum drag distance or more (in either direction) turns the gesture into a
/// drag, and the link is forgotten; releasing before that is a click and returns the link. Every new press starts over.
/// </summary>
/// <param name="minimumHorizontal">Minimum horizontal drag distance in view units (WPF: <c>SystemParameters.MinimumHorizontalDragDistance</c>).</param>
/// <param name="minimumVertical">Minimum vertical drag distance in view units.</param>
public sealed class LinkClickTracker(double minimumHorizontal, double minimumVertical)
{
    private PointD _start;

    /// <summary>The link pressed on and not yet dragged away from, or null.</summary>
    public PageLink? Pending { get; private set; }

    /// <summary>The displayed page of <see cref="Pending"/>.</summary>
    public int PendingPage { get; private set; } = -1;

    /// <summary>Left button pressed. A press without a link (or a double click) clears a pending one.</summary>
    public void Press(PageLink? link, int page, PointD at, int clickCount = 1)
    {
        if (link is null || clickCount != 1)
        {
            Cancel();
            return;
        }

        Pending = link;
        PendingPage = page;
        _start = at;
    }

    /// <summary>Pointer moved with the button down. Returns true while the gesture is still a click.</summary>
    public bool Move(PointD at)
    {
        if (Pending is null)
        {
            return false;
        }

        if (IsDrag(at))
        {
            Cancel();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Button released: the link if the gesture stayed a click (the release point counts as a last move), else null.
    /// The tracker is empty afterwards.
    /// </summary>
    public PageLink? Release(PointD at)
    {
        var link = Pending is not null && !IsDrag(at) ? Pending : null;
        Cancel();
        return link;
    }

    /// <summary>Forgets a pending link (drag, capture lost, document changed).</summary>
    public void Cancel()
    {
        Pending = null;
        PendingPage = -1;
    }

    /// <summary>WPF's rule: a drag starts when either distance reaches its minimum.</summary>
    private bool IsDrag(PointD at) =>
        Math.Abs(at.X - _start.X) >= minimumHorizontal || Math.Abs(at.Y - _start.Y) >= minimumVertical;
}
