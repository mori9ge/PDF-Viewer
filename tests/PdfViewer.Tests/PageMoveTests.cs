using PdfViewer.Core.Documents;

namespace PdfViewer.Tests;

public class PageMoveTests
{
    [Theory]
    [InlineData(new[] { 3 }, 3)] // before itself
    [InlineData(new[] { 3 }, 4)] // after itself
    [InlineData(new[] { 2, 3, 4 }, 2)]
    [InlineData(new[] { 2, 3, 4 }, 3)] // into the middle of the own block
    [InlineData(new[] { 2, 3, 4 }, 5)]
    [InlineData(new[] { 0 }, 0)]
    [InlineData(new[] { 9 }, 10)]
    public void Moving_onto_the_own_position_is_a_no_op(int[] selected, int slot) =>
        Assert.True(PageMove.IsNoOp(10, selected, slot));

    [Fact]
    public void Single_page_moves_down_and_up()
    {
        Assert.Equal(new[] { 0, 2, 3, 1, 4 }, PageMove.ComputeOrder(5, new[] { 1 }, 4));
        Assert.Equal(new[] { 3, 0, 1, 2, 4 }, PageMove.ComputeOrder(5, new[] { 3 }, 0));
    }

    [Fact]
    public void Non_contiguous_pages_keep_their_order_and_form_a_block()
    {
        // Pages 1 and 4 dropped between 2 and 3 (slot 3).
        Assert.Equal(new[] { 0, 2, 1, 4, 3, 5 }, PageMove.ComputeOrder(6, new[] { 4, 1 }, 3));
        Assert.Equal(2, PageMove.TargetIndex(6, new[] { 1, 4 }, 3));
    }

    [Fact]
    public void Target_in_the_middle_of_a_non_contiguous_selection_gathers_the_pages()
    {
        // Selection 1, 3, 5; drop at slot 4 (between 3 and 4, inside the selection's span).
        Assert.Equal(new[] { 0, 2, 1, 3, 5, 4, 6 }, PageMove.ComputeOrder(7, new[] { 1, 3, 5 }, 4));
        Assert.False(PageMove.IsNoOp(7, new[] { 1, 3, 5 }, 4));
    }

    [Fact]
    public void Target_at_the_very_beginning_and_end()
    {
        Assert.Equal(new[] { 2, 4, 0, 1, 3 }, PageMove.ComputeOrder(5, new[] { 4, 2 }, 0));
        Assert.Equal(new[] { 1, 2, 4, 0, 3 }, PageMove.ComputeOrder(5, new[] { 0, 3 }, 5));
        Assert.Equal(3, PageMove.TargetIndex(5, new[] { 0, 3 }, 5));
    }

    [Fact]
    public void Invalid_and_duplicate_indices_are_ignored_and_slot_is_clamped()
    {
        Assert.Equal(new[] { 0, 2, 1 }, PageMove.ComputeOrder(3, new[] { 1, 1, -4, 17 }, 99));
        Assert.True(PageMove.IsNoOp(3, Array.Empty<int>(), 1));
    }
}
