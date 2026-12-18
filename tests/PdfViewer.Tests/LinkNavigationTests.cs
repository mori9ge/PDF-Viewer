using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Links;

namespace PdfViewer.Tests;

/// <summary>J4.7: internal link targets in the displayed page list and back/forward through jumps.</summary>
public class LinkNavigationTests
{
    private static NavigationPoint At(int page, double top = 0) => new(new PageRef(1, page), page, top, 0);

    [Fact]
    public void Internal_links_can_be_followed_and_show_the_target_page()
    {
        var link = new PageLink(PageLinkKind.Internal, new[] { new RectD(0, 0, 10, 10) }, null, new LinkDestination(4, 72, 600), PageLinkOrigin.Annotation);
        Assert.True(link.CanOpen);
        Assert.Null(link.Check);
        Assert.Equal("Seite 7", LinkText.Tooltip(link, 6));
        Assert.Null(LinkText.Tooltip(link, -1));

        var noTarget = link with { Destination = null };
        Assert.False(noTarget.CanOpen);
    }

    [Fact]
    public void The_target_is_found_by_source_page_after_reordering_and_in_the_links_own_source()
    {
        // Source 1 pages 0..3, then an inserted page of source 2, reordered: 1:2 is shown at index 0.
        var pages = new[] { new PageRef(1, 2), new PageRef(1, 0), new PageRef(2, 1), new PageRef(1, 1, 90), new PageRef(1, 3) };
        var toPage1 = new LinkDestination(1, null, null);

        Assert.Equal(3, LinkNavigation.TargetPage(pages, 1, toPage1)); // link on 1:0 -> 1:1 (rotated, at index 3)
        Assert.Equal(-1, LinkNavigation.TargetPage(pages, 2, new LinkDestination(0, null, null))); // 2:0 is not shown
        Assert.Equal(0, LinkNavigation.TargetPage(pages, 4, new LinkDestination(2, null, null)));
        Assert.Equal(-1, LinkNavigation.TargetPage(pages, 1, new LinkDestination(7, null, null))); // deleted
        Assert.Equal(-1, LinkNavigation.TargetPage(pages, 9, toPage1));
    }

    [Fact]
    public void A_duplicated_target_page_resolves_to_the_nearest_copy()
    {
        var pages = new[] { new PageRef(1, 5), new PageRef(1, 0), new PageRef(1, 1), new PageRef(1, 2), new PageRef(1, 5) };
        Assert.Equal(0, LinkNavigation.FindPage(pages, 1, 5, near: 1));
        Assert.Equal(4, LinkNavigation.FindPage(pages, 1, 5, near: 3));
        Assert.Equal(4, LinkNavigation.FindPage(pages, 1, 5, near: 2)); // equal distance: the later copy
    }

    [Fact]
    public void Back_and_forward_like_a_browser()
    {
        var history = new NavigationHistory();
        Assert.Null(history.Back(At(0)));

        history.Push(At(0, 10)); // jump from page 0 to page 5
        history.Push(At(5, 20)); // jump from page 5 to page 9
        Assert.True(history.CanGoBack);
        Assert.False(history.CanGoForward);

        Assert.Equal(At(5, 20), history.Back(At(9)));
        Assert.Equal(At(0, 10), history.Back(At(5, 20)));
        Assert.Null(history.Back(At(0, 10)));
        Assert.Equal(At(5, 20), history.Forward(At(0, 10)));
        Assert.Equal(At(9), history.Forward(At(5, 20)));
        Assert.Null(history.Forward(At(9)));

        // A new jump clears the forward list.
        Assert.Equal(At(5, 20), history.Back(At(9)));
        history.Push(At(5, 20));
        Assert.False(history.CanGoForward);
    }

    [Fact]
    public void Places_on_deleted_pages_are_skipped()
    {
        var history = new NavigationHistory();
        history.Push(At(1));
        history.Push(At(2)); // page 2 gets deleted later
        Assert.Equal(At(1), history.Back(At(8), p => p.PageIndex != 2));
        Assert.False(history.CanGoBack);
        Assert.Equal(At(8), history.Forward(At(1)));
    }

    [Fact]
    public void The_history_is_bounded()
    {
        var history = new NavigationHistory();
        for (var i = 0; i < NavigationHistory.MaxEntries + 10; i++)
        {
            history.Push(At(i));
        }

        Assert.Equal(NavigationHistory.MaxEntries, history.BackCount);
        history.Clear();
        Assert.False(history.CanGoBack);
    }
}
