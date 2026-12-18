using PdfViewer.Core.Selection;

namespace PdfViewer.Tests;

public class PageSelectionTests
{
    private static PageSelection Create(int pages = 10)
    {
        var s = new PageSelection();
        s.Reset(pages);
        return s;
    }

    [Fact]
    public void Click_selects_only_that_page()
    {
        var s = Create();
        s.Click(3);
        s.Click(5);

        Assert.Equal(new[] { 5 }, s.SelectedPages);
        Assert.Equal(5, s.Anchor);
        Assert.Equal(5, s.Focus);
    }

    [Fact]
    public void Ctrl_click_toggles_single_pages()
    {
        var s = Create();
        s.Click(1);
        s.ToggleClick(4);
        s.ToggleClick(7);
        s.ToggleClick(1);

        Assert.Equal(new[] { 4, 7 }, s.SelectedPages);
        Assert.Equal(1, s.Focus);
    }

    [Fact]
    public void Shift_click_selects_the_range_from_the_anchor_in_both_directions()
    {
        var s = Create();
        s.Click(4);
        s.RangeClick(7);
        Assert.Equal(new[] { 4, 5, 6, 7 }, s.SelectedPages);

        s.RangeClick(2); // anchor stays at 4, range replaces the selection
        Assert.Equal(new[] { 2, 3, 4 }, s.SelectedPages);
        Assert.Equal(4, s.Anchor);
        Assert.Equal(2, s.Focus);
    }

    [Fact]
    public void Ctrl_shift_click_adds_a_range()
    {
        var s = Create();
        s.Click(1);
        s.ToggleClick(6);
        s.RangeClick(8, add: true);

        Assert.Equal(new[] { 1, 6, 7, 8 }, s.SelectedPages);
    }

    [Fact]
    public void Shift_click_without_anchor_behaves_like_click()
    {
        var s = Create();
        s.RangeClick(3);

        Assert.Equal(new[] { 3 }, s.SelectedPages);
        Assert.Equal(3, s.Anchor);
    }

    [Fact]
    public void Select_all_and_reset()
    {
        var s = Create(5);
        s.SelectAll();
        Assert.Equal(5, s.Count);

        s.Reset(3);
        Assert.True(s.IsEmpty);
        Assert.Equal(-1, s.Focus);
        s.SelectAll();
        Assert.Equal(new[] { 0, 1, 2 }, s.SelectedPages);
    }

    [Fact]
    public void Invalid_pages_are_ignored_and_changes_are_reported()
    {
        var s = Create(3);
        var changes = 0;
        s.Changed += (_, _) => changes++;

        s.Click(-1);
        s.Click(3);
        s.ToggleClick(99);
        Assert.Equal(0, changes);
        Assert.True(s.IsEmpty);

        s.Click(2);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Keyboard_moves_or_extends()
    {
        var s = Create();
        s.MoveFocus(2, extend: false);
        s.MoveFocus(3, extend: true);
        s.MoveFocus(4, extend: true);

        Assert.Equal(new[] { 2, 3, 4 }, s.SelectedPages);
        s.MoveFocus(5, extend: false);
        Assert.Equal(new[] { 5 }, s.SelectedPages);
    }

    [Fact]
    public void Set_replaces_selection_for_a_new_page_count()
    {
        var s = Create(10);
        s.Set(4, new[] { 1, 3, 7 }, focus: 9);

        Assert.Equal(new[] { 1, 3 }, s.SelectedPages);
        Assert.Equal(3, s.Focus);
        Assert.Equal(1, s.Anchor);
    }
}
