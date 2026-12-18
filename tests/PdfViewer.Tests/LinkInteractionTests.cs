using PdfViewer.Core;
using PdfViewer.Core.Links;

namespace PdfViewer.Tests;

/// <summary>J4.3/J4.8: click versus drag on links, which links react, tooltip text.</summary>
public class LinkInteractionTests
{
    // Windows' default minimum drag distance (SM_CXDRAG/SM_CYDRAG) is 4 pixels.
    private const double Drag = 4;

    private static readonly PageLink Https = new(PageLinkKind.Uri, new[] { new RectD(0, 0, 100, 12) }, "https://example.com/", null, PageLinkOrigin.Annotation);
    private static readonly PageLink Other = new(PageLinkKind.Uri, new[] { new RectD(0, 20, 100, 12) }, "https://other.example/", null, PageLinkOrigin.Annotation);

    // ---------------------------------------------------------------- click versus drag

    [Fact]
    public void A_click_without_movement_returns_the_link_once()
    {
        var tracker = new LinkClickTracker(Drag, Drag);
        tracker.Press(Https, 3, new PointD(50, 6));
        Assert.Same(Https, tracker.Pending);
        Assert.Equal(3, tracker.PendingPage);

        Assert.Same(Https, tracker.Release(new PointD(50, 6)));
        Assert.Null(tracker.Pending);
        Assert.Equal(-1, tracker.PendingPage);
        Assert.Null(tracker.Release(new PointD(50, 6)));
    }

    [Theory]
    [InlineData(3.9, 0)]
    [InlineData(-3.9, 0)]
    [InlineData(0, 3.9)]
    [InlineData(0, -3.9)]
    [InlineData(3.9, -3.9)]
    public void Small_jitter_below_the_drag_distance_is_still_a_click(double dx, double dy)
    {
        var tracker = new LinkClickTracker(Drag, Drag);
        tracker.Press(Https, 0, new PointD(50, 6));
        Assert.True(tracker.Move(new PointD(50 + dx, 6 + dy)));
        Assert.True(tracker.Move(new PointD(50, 6)));
        Assert.Same(Https, tracker.Release(new PointD(50 + dx, 6 + dy)));
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(-4, 0)]
    [InlineData(0, 4)]
    [InlineData(0, -4)]
    [InlineData(30, 2)]
    public void Reaching_the_drag_distance_makes_it_a_drag_for_good(double dx, double dy)
    {
        var tracker = new LinkClickTracker(Drag, Drag);
        tracker.Press(Https, 0, new PointD(50, 6));
        Assert.False(tracker.Move(new PointD(50 + dx, 6 + dy)));
        Assert.Null(tracker.Pending);

        // Coming back to the start does not turn the selection drag into a click again.
        Assert.False(tracker.Move(new PointD(50, 6)));
        Assert.Null(tracker.Release(new PointD(50, 6)));
    }

    [Fact]
    public void Release_far_away_without_moves_is_a_drag()
    {
        var tracker = new LinkClickTracker(Drag, Drag);
        tracker.Press(Https, 0, new PointD(50, 6));
        Assert.Null(tracker.Release(new PointD(50, 60)));
    }

    [Fact]
    public void Horizontal_and_vertical_distances_are_separate()
    {
        var tracker = new LinkClickTracker(10, 2);
        tracker.Press(Https, 0, new PointD(0, 0));
        Assert.True(tracker.Move(new PointD(9, 1)));
        Assert.False(tracker.Move(new PointD(9, 2)));
    }

    [Fact]
    public void A_press_beside_links_or_a_double_click_clears_a_pending_link()
    {
        var tracker = new LinkClickTracker(Drag, Drag);
        tracker.Press(Https, 0, new PointD(50, 6));
        tracker.Press(null, -1, new PointD(50, 200));
        Assert.Null(tracker.Release(new PointD(50, 200)));

        tracker.Press(Https, 0, new PointD(50, 6));
        tracker.Press(Https, 0, new PointD(50, 6), clickCount: 2);
        Assert.Null(tracker.Pending);
        Assert.Null(tracker.Release(new PointD(50, 6)));
    }

    [Fact]
    public void Every_press_starts_over_and_Cancel_forgets()
    {
        var tracker = new LinkClickTracker(Drag, Drag);
        tracker.Press(Https, 0, new PointD(50, 6));
        tracker.Press(Other, 1, new PointD(50, 26));
        Assert.Same(Other, tracker.Release(new PointD(51, 27)));

        tracker.Press(Https, 0, new PointD(50, 6));
        tracker.Cancel();
        Assert.Null(tracker.Release(new PointD(50, 6)));
        Assert.False(tracker.Move(new PointD(50, 6)));
    }

    // ---------------------------------------------------------------- which links react

    [Theory]
    [InlineData("http://example.com/", PageLinkOrigin.Annotation, true)]
    [InlineData("HTTPS://example.com/", PageLinkOrigin.Annotation, true)]
    [InlineData("www.example.com", PageLinkOrigin.Text, true)]
    [InlineData("www.example.com", PageLinkOrigin.Annotation, false)]
    [InlineData("javascript:alert(1)", PageLinkOrigin.Annotation, false)]
    [InlineData("file:///C:/x.exe", PageLinkOrigin.Annotation, false)]
    [InlineData("mailto:a@example.com", PageLinkOrigin.Text, false)]
    [InlineData("", PageLinkOrigin.Annotation, false)]
    public void Only_links_the_policy_allows_can_be_opened(string target, PageLinkOrigin origin, bool canOpen)
    {
        var link = new PageLink(PageLinkKind.Uri, new[] { new RectD(0, 0, 10, 10) }, target, null, origin);
        Assert.Equal(canOpen, link.CanOpen);
        Assert.NotNull(link.Check);
        Assert.Equal(canOpen, LinkText.Tooltip(link) is not null);
    }

    [Fact]
    public void Unsupported_links_never_react_and_have_no_check()
    {
        var launch = new PageLink(PageLinkKind.Unsupported, new[] { new RectD(0, 0, 10, 10) }, "https://looks-like-a-url.example/", null, PageLinkOrigin.Annotation);
        Assert.False(launch.CanOpen);
        Assert.Null(launch.Check);
        Assert.Null(LinkText.Tooltip(launch));
    }

    // ---------------------------------------------------------------- tooltip text

    [Fact]
    public void The_tooltip_shows_the_checked_address_not_the_raw_target()
    {
        var link = new PageLink(PageLinkKind.Uri, new[] { new RectD(0, 0, 10, 10) }, "  HTTPS://Example.COM/a b  ", null, PageLinkOrigin.Annotation);
        Assert.Equal("https://example.com/a%20b", LinkText.Tooltip(link));
        var www = new PageLink(PageLinkKind.Uri, new[] { new RectD(0, 0, 10, 10) }, "www.example.net/start", null, PageLinkOrigin.Text);
        Assert.Equal("https://www.example.net/start", LinkText.Tooltip(www));
    }

    [Fact]
    public void Long_addresses_are_shortened_in_the_middle()
    {
        var address = "https://example.com/" + new string('a', 200) + "/ende.html";
        var shortened = LinkText.Shorten(address);
        Assert.Equal(LinkText.TooltipLength, shortened.Length);
        Assert.StartsWith("https://example.com/", shortened, StringComparison.Ordinal);
        Assert.EndsWith("/ende.html", shortened, StringComparison.Ordinal);
        Assert.Contains('…', shortened);

        Assert.Equal("https://a.example/", LinkText.Shorten("https://a.example/"));
        Assert.Equal(20, LinkText.Shorten(address, 20).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => LinkText.Shorten(address, 4));
    }
}
