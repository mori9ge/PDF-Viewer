using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Links;

namespace PdfViewer.App.Viewing;

/// <summary>A link the user clicked or chose in the context menu, with its displayed page.</summary>
public sealed class LinkActivatedEventArgs(PageLink link, int page) : EventArgs
{
    public PageLink Link { get; } = link;

    /// <summary>Displayed page (0-based) the link lies on.</summary>
    public int Page { get; } = page;
}

/// <summary>
/// Links in the main view (J4): the links of the visible pages are loaded in the background (<see cref="PageLinkCache"/>
/// of the session, keyed by source page) and hit tested in page coordinates through the central page transform, so they
/// follow zoom, rotation, CropBox and reordered pages in every tab.
/// <list type="bullet">
/// <item>Only in the select mode. Priority (decision 45, J4.3): form field, text box, highlight/stroke, link, text.</item>
/// <item>Over a link that may be opened (<see cref="PageLink.CanOpen"/>): hand cursor and, after a short rest, a tooltip
/// with the (shortened) address. Other links look like the page around them.</item>
/// <item>A click without dragging (<see cref="LinkClickTracker"/>, system minimum drag distance) raises
/// <see cref="LinkActivated"/> (the window asks and opens, J4.4) or, for links that are never opened,
/// <see cref="LinkRefused"/>; dragging selects text as before.</item>
/// <item>Internal links (J4.7) jump without asking to their page and position; the place left is recorded in the
/// session's <see cref="NavigationHistory"/> (Alt+Left returns, Alt+Right goes forward again).</item>
/// <item>Context menu on a link that may be opened: "Link öffnen …" and "Link-Adresse kopieren" (the checked address),
/// for internal links "Zu Seite n springen".</item>
/// </list>
/// </summary>
public sealed partial class PdfCanvas
{
    /// <summary>Reach around link rectangles in view units (DIPs): links are small, so only a hair more than their area.</summary>
    private const double LinkHitTolerance = 1;

    /// <summary>Time the pointer rests on a link before its address is shown.</summary>
    private static readonly TimeSpan LinkTipDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>Room above (and left of) the target of an internal link after the jump, in DIPs.</summary>
    private const double JumpMargin = 12;

    private readonly LinkClickTracker _linkClick = new(SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance);
    private DispatcherTimer? _linkTipTimer;
    private ToolTip? _linkTip;
    private PageLink? _linkTipLink;
    private int _linkTipPage = -1;
    private Point _linkTipPoint;
    private CancellationTokenSource? _jumpCts;

    /// <summary>A link that may be opened was clicked or chosen in the context menu ("Link öffnen …").</summary>
    public event EventHandler<LinkActivatedEventArgs>? LinkActivated;

    /// <summary>A link that is never followed was clicked (the window shows a short status message).</summary>
    public event EventHandler<LinkActivatedEventArgs>? LinkRefused;

    private void AttachLinks(DocumentSession? old, DocumentSession? session)
    {
        if (old is not null)
        {
            old.LinksLoaded -= OnLinksLoaded;
        }

        if (session is not null)
        {
            session.LinksLoaded += OnLinksLoaded;
        }

        _linkClick.Cancel();
        _jumpCts?.Cancel();
        HideLinkTip();
    }

    /// <summary>Links of the visible pages are requested with the text (viewport update, throttled); older requests are dropped.</summary>
    private void RequestVisibleLinks(DocumentSession session)
    {
        var visible = VisibleLayoutRect;
        var (first, last) = _layout.GetPagesInRange(visible.Top, visible.Bottom);
        var current = CurrentPage;
        var wanted = new List<(PageRef Page, double Priority)>();
        for (var page = first; page <= last && page < PageCount; page++)
        {
            wanted.Add((session.PageAt(page), Math.Abs(page - current)));
        }

        session.Links.SetWanted(wanted);
    }

    /// <summary>Worker thread: a page's links arrived; the cursor under a resting pointer is refreshed.</summary>
    private void OnLinksLoaded(PageRef page) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (IsMouseOver && !_dragging)
        {
            UpdateCursor(Mouse.GetPosition(this));
        }
    });

    // ---------------------------------------------------------------- hit testing

    /// <summary>
    /// The link under a view point (any kind), without looking at other elements. Links of a page that are not loaded
    /// yet are requested (background) and count as absent until they arrive.
    /// </summary>
    private (int Page, PageLink Link)? HitLink(Point viewPoint)
    {
        if (_session is not { } session || PageCount == 0)
        {
            return null;
        }

        var layoutPoint = ViewToLayout(viewPoint);
        var page = _layout.HitTestPage(layoutPoint);
        if (page < 0)
        {
            return null;
        }

        var pageRef = session.PageAt(page);
        if (!session.Links.TryGet(pageRef, out var links))
        {
            session.Links.Request(pageRef, -1);
            return null;
        }

        return links.Count > 0 && links.HitTest(_layout.GetPageTransform(page), layoutPoint, LinkHitTolerance) is { } link
            ? (page, link)
            : null;
    }

    /// <summary>
    /// The link a click at the view point would reach: only in the select mode and only if no form field, text box,
    /// highlight or stroke lies there (same order as <see cref="ToolPress"/>).
    /// </summary>
    private (int Page, PageLink Link)? LinkAt(Point viewPoint)
    {
        if (Tools.Mode != ToolMode.Select || _textBoxEdit is not null || _session is null)
        {
            return null;
        }

        if (HitFormWidget(viewPoint) is { } field && CanFillForm(field))
        {
            return null;
        }

        if ((!AnnotationsLocked && HitTextBox(viewPoint) is not null) || HitAnnotation(viewPoint) is not null)
        {
            return null;
        }

        return HitLink(viewPoint);
    }

    /// <summary>Cursor and tooltip over a link that may be opened; null elsewhere (the caller decides the cursor).</summary>
    private Cursor? LinkCursorAt(Point viewPoint)
    {
        if (LinkAt(viewPoint) is { } hit && IsActive(hit.Page, hit.Link))
        {
            ShowLinkTipLater(hit.Link, hit.Page, viewPoint);
            return Cursors.Hand;
        }

        HideLinkTip();
        return null;
    }

    /// <summary>A link that reacts: an allowed address, or an internal link whose target page is still shown.</summary>
    private bool IsActive(int page, PageLink link) =>
        link.CanOpen && (link.Kind != PageLinkKind.Internal || InternalTarget(page, link) >= 0);

    /// <summary>Displayed page an internal link leads to, or -1 (no session, deleted page, not internal).</summary>
    private int InternalTarget(int page, PageLink link) =>
        _session is { } session && link is { Kind: PageLinkKind.Internal, Destination: { } destination }
            ? LinkNavigation.TargetPage(session.Model.Pages, page, destination)
            : -1;

    // ---------------------------------------------------------------- pointer

    /// <summary>
    /// Left button pressed in the select mode where no form field, text box or annotation took it: a link under the
    /// pointer is remembered (not with Shift, which extends the selection, and not on double clicks). The press goes on to
    /// the text selection either way.
    /// </summary>
    private void BeginLinkPress(Point p, int clickCount)
    {
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var hit = shift ? null : HitLink(p);
        _linkClick.Press(hit?.Link, hit?.Page ?? -1, new PointD(p.X, p.Y), clickCount);
    }

    /// <summary>Pointer moved with the button down: beyond the drag distance the link is forgotten (text selection).</summary>
    private void TrackLinkDrag(Point p) => _linkClick.Move(new PointD(p.X, p.Y));

    /// <summary>
    /// Button released: a click that stayed a click (and selected nothing) follows the link. The event is posted, so the
    /// confirmation dialog opens after the mouse input is complete.
    /// </summary>
    private void EndLinkPress(Point p)
    {
        var page = _linkClick.PendingPage;
        if (_linkClick.Release(new PointD(p.X, p.Y)) is not { } link || !Selection.IsEmpty)
        {
            return;
        }

        ActivateLink(link, page);
    }

    /// <summary>
    /// Follows a link: internal ones jump at once (J4.7, no question), allowed addresses go to <see cref="LinkActivated"/>,
    /// the others to <see cref="LinkRefused"/>.
    /// </summary>
    private void ActivateLink(PageLink link, int page)
    {
        HideLinkTip();
        var args = new LinkActivatedEventArgs(link, page);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (link.Kind == PageLinkKind.Internal && link.CanOpen)
            {
                FollowInternalLinkAsync(page, link).Forget("follow internal link");
            }
            else if (link.CanOpen)
            {
                LinkActivated?.Invoke(this, args);
            }
            else
            {
                LinkRefused?.Invoke(this, args);
            }
        });
    }

    // ---------------------------------------------------------------- internal links and back navigation (J4.7)

    /// <summary>
    /// Jumps to the target of an internal link: the target point is converted in the background (it needs the target page,
    /// PDFium), then the view scrolls there; the place left goes into the session's history. Returns false if the target
    /// page is no longer shown or the document changed meanwhile.
    /// </summary>
    internal async Task<bool> FollowInternalLinkAsync(int page, PageLink link)
    {
        if (_session is not { } session || link.Destination is not { } destination)
        {
            return false;
        }

        var pages = session.Model.Pages;
        if (page < 0 || page >= pages.Count)
        {
            return false;
        }

        return await JumpToDestinationAsync(session, pages, pages[page], destination, near: page);
    }

    /// <summary>
    /// Jumps to an entry of the table of contents (L5): <paramref name="destination"/> is a page of source
    /// <paramref name="sourceId"/>; the displayed copy of that page nearest to the current page is the target (pages may
    /// be reordered, deleted or inserted), like an internal link. False if the page is no longer shown.
    /// </summary>
    internal Task<bool> GoToOutlineTargetAsync(int sourceId, LinkDestination destination) =>
        _session is { } session
            ? JumpToDestinationAsync(session, session.Model.Pages, new PageRef(sourceId, destination.PageIndex), destination, near: Math.Max(0, CurrentPage))
            : Task.FromResult(false);

    /// <summary>
    /// The shared part of internal links and outline entries: the displayed page of the destination's source page, the
    /// target point converted in the background (PDFium), then the jump with the place left in the history.
    /// </summary>
    private async Task<bool> JumpToDestinationAsync(DocumentSession session, IReadOnlyList<PageRef> pages, PageRef sourcePage, LinkDestination destination, int near)
    {
        var target = LinkNavigation.FindPage(pages, sourcePage.SourceId, destination.PageIndex, near);
        if (target < 0)
        {
            StatusMessage?.Invoke(this, LinkText.TargetMissing);
            return false;
        }

        _jumpCts?.Cancel();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(session.Lifetime);
        _jumpCts = cts;
        LinkJump? jump;
        try
        {
            jump = await Task.Run(() => session.Sources.ResolveDestination(sourcePage, destination, cts.Token), cts.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
        finally
        {
            if (_jumpCts == cts)
            {
                _jumpCts = null;
            }
        }

        // The tab was left or pages changed while the target was resolved: the indices no longer fit.
        if (_session != session || !ReferenceEquals(session.Model.Pages, pages))
        {
            return false;
        }

        session.Navigation.Push(CaptureNavigationPoint());
        ScrollToLinkTarget(target, jump);
        return true;
    }

    /// <summary>
    /// Scrolls so that the target point lies at the top of the viewport (with a small margin): the page top when the
    /// destination has no vertical position; horizontally only when the target lies outside the visible width.
    /// </summary>
    private void ScrollToLinkTarget(int page, LinkJump? jump)
    {
        var pageRect = _layout.GetPageRect(page);
        double y;
        double? x = null;
        if (jump is { } j && (j.Left is not null || j.Top is not null))
        {
            var layoutPoint = _layout.ToLayoutPoint(page, new PointD(j.Left ?? 0, j.Top ?? 0));
            y = Math.Max(pageRect.Top, layoutPoint.Y - JumpMargin);
            var visible = VisibleLayoutRect;
            if (layoutPoint.X < visible.Left || layoutPoint.X > visible.Right - JumpMargin)
            {
                x = layoutPoint.X - JumpMargin + HorizontalShift;
            }
        }
        else
        {
            y = page == 0 ? 0 : pageRect.Top;
        }

        SetOffset(new Vector(x ?? _offset.X, y));
    }

    /// <summary>Where the view is now (top of the viewport), independent of zoom and of later page reordering.</summary>
    private NavigationPoint CaptureNavigationPoint()
    {
        var session = _session!;
        var page = Math.Clamp(_layout.GetPageIndexAt(_offset.Y), 0, PageCount - 1);
        var top = (_offset.Y - _layout.GetPageRect(page).Top) / _layout.Scale;
        return new NavigationPoint(session.PageAt(page), page, top, _offset.X);
    }

    /// <summary>Back to the place before the last link jump (Alt+Left). False if there is none (or its page was deleted).</summary>
    public bool NavigateBack() => Navigate(back: true);

    /// <summary>Forward again after <see cref="NavigateBack"/> (Alt+Right).</summary>
    public bool NavigateForward() => Navigate(back: false);

    private bool Navigate(bool back)
    {
        if (_session is not { } session || PageCount == 0)
        {
            return false;
        }

        // Places whose page was deleted meanwhile are skipped.
        var pages = session.Model.Pages;
        int PageOf(NavigationPoint p) => LinkNavigation.FindPage(pages, p.Page.SourceId, p.Page.SourcePageIndex, p.PageIndex);
        var current = CaptureNavigationPoint();
        var point = back ? session.Navigation.Back(current, p => PageOf(p) >= 0) : session.Navigation.Forward(current, p => PageOf(p) >= 0);
        if (point is not { } target)
        {
            return false;
        }

        SetOffset(new Vector(target.OffsetX, _layout.GetPageRect(PageOf(target)).Top + (target.TopInPage * _layout.Scale)));
        return true;
    }

    // ---------------------------------------------------------------- tooltip

    /// <summary>Shows the address of <paramref name="link"/> after <see cref="LinkTipDelay"/> unless the pointer leaves it.</summary>
    private void ShowLinkTipLater(PageLink link, int page, Point viewPoint)
    {
        if (ReferenceEquals(link, _linkTipLink) && page == _linkTipPage)
        {
            return; // same link: the pending or open tooltip stays where it is
        }

        HideLinkTip();
        _linkTipLink = link;
        _linkTipPage = page;
        _linkTipPoint = viewPoint;
        if (_linkTipTimer is null)
        {
            _linkTipTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = LinkTipDelay };
            _linkTipTimer.Tick += (_, _) => OpenLinkTip();
        }

        _linkTipTimer.Start();
    }

    /// <param name="requirePointer">
    /// False only for the scripted UI test: its window lies off screen, so the real pointer is never over the view.
    /// </param>
    private void OpenLinkTip(bool requirePointer = true)
    {
        _linkTipTimer?.Stop();
        if (_linkTipLink is not { } link || LinkText.Tooltip(link, InternalTarget(_linkTipPage, link)) is not { } text
            || (requirePointer && !IsMouseOver) || _dragging)
        {
            return;
        }

        _linkTip ??= new ToolTip { Placement = PlacementMode.Relative, PlacementTarget = this };
        _linkTip.Content = text;
        _linkTip.HorizontalOffset = _linkTipPoint.X + 12;
        _linkTip.VerticalOffset = _linkTipPoint.Y + 20;
        _linkTip.IsOpen = true;
    }

    private void HideLinkTip()
    {
        _linkTipTimer?.Stop();
        _linkTipLink = null;
        _linkTipPage = -1;
        if (_linkTip is { IsOpen: true })
        {
            _linkTip.IsOpen = false;
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        HideLinkTip();
    }

    // ---------------------------------------------------------------- context menu

    /// <summary>
    /// "Link öffnen …" and "Link-Adresse kopieren" for an address that may be opened under the right click, "Zu Seite n
    /// springen" for an internal link; false otherwise (the normal menu).
    /// </summary>
    private bool BuildLinkContextMenu(ContextMenu menu, Point point)
    {
        if (LinkAt(point) is not { } hit || !IsActive(hit.Page, hit.Link))
        {
            return false;
        }

        HideLinkTip();
        if (hit.Link.Kind == PageLinkKind.Internal)
        {
            var jump = new MenuItem { Header = $"Zu Seite {InternalTarget(hit.Page, hit.Link) + 1} _springen", InputGestureText = "Zurück: Alt+←" };
            jump.Click += (_, _) => ActivateLink(hit.Link, hit.Page);
            menu.Items.Add(jump);
            menu.Items.Add(new Separator());
            AddDefaultItems(menu);
            return true;
        }

        if (hit.Link.Check?.Address is not { } address)
        {
            return false;
        }

        var open = new MenuItem { Header = "Link ö_ffnen …", ToolTip = LinkText.Shorten(address) };
        open.Click += (_, _) => ActivateLink(hit.Link, hit.Page);
        var copy = new MenuItem { Header = "Link-_Adresse kopieren" };
        copy.Click += async (_, _) => StatusMessage?.Invoke(this, await SetClipboardTextAsync(address)
            ? "Link-Adresse kopiert: " + LinkText.Shorten(address)
            : "Zwischenablage ist gesperrt – bitte erneut versuchen");
        menu.Items.Add(open);
        menu.Items.Add(copy);
        menu.Items.Add(new Separator());
        AddDefaultItems(menu);
        return true;
    }

    // ---------------------------------------------------------------- UI test access

    /// <summary>The link a click at the view point would reach (scripted UI test).</summary>
    internal PageLink? LinkAtForTest(Point p) => LinkAt(p)?.Link;

    /// <summary>The cursor the view shows at a point (scripted UI test).</summary>
    internal Cursor? CursorAtForTest(Point p)
    {
        UpdateCursor(p);
        return Cursor;
    }

    /// <summary>The text of the open link tooltip, or null (scripted UI test).</summary>
    internal string? LinkTipForTest => _linkTip is { IsOpen: true } tip ? tip.Content as string : null;

    /// <summary>Opens the pending tooltip at once instead of after the delay (scripted UI test).</summary>
    internal void OpenLinkTipForTest() => OpenLinkTip(requirePointer: false);

    /// <summary>Closes the tooltip again (scripted UI test; without a real pointer nothing else would close it).</summary>
    internal void HideLinkTipForTest() => HideLinkTip();

    /// <summary>Waits until the links of the displayed page are loaded (scripted UI test).</summary>
    internal Task<PageLinks> LinksOfPageForTestAsync(int page) =>
        _session is { } session && page >= 0 && page < PageCount ? session.Links.GetAsync(session.PageAt(page)) : Task.FromResult(PageLinks.Empty);

    /// <summary>View point of the center of a link of a displayed page (scripted UI test).</summary>
    internal Point LinkCenterForTest(int page, PageLink link) => PageToViewPoint(page, link.Rects[0].Center);
}
