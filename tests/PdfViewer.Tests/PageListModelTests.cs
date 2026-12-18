using PdfViewer.Core.Documents;

namespace PdfViewer.Tests;

public class PageListModelTests
{
    private static PageListModel Create(int pages = 5)
    {
        var model = new PageListModel();
        model.Reset(Enumerable.Range(0, pages).Select(i => new PageRef(1, i)));
        return model;
    }

    private static int[] Order(PageListModel m) => m.Pages.Select(p => p.SourcePageIndex).ToArray();

    [Fact]
    public void Move_reorders_reports_affected_indices_and_is_undoable()
    {
        var m = Create();
        PageListChangedEventArgs? last = null;
        m.Changed += (_, e) => last = e;

        Assert.True(m.Move(new[] { 0, 2 }, 5));

        Assert.Equal(new[] { 1, 3, 4, 0, 2 }, Order(m));
        Assert.Equal(new[] { 3, 4 }, last!.AffectedIndices);
        Assert.True(m.IsDirty);

        Assert.True(m.Undo());
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, Order(m));
        Assert.Equal(new[] { 0, 2 }, last.AffectedIndices); // the moved pages at their old place
        Assert.False(m.IsDirty); // back at the saved state

        Assert.True(m.Redo());
        Assert.Equal(new[] { 1, 3, 4, 0, 2 }, Order(m));
        Assert.True(m.IsDirty);
    }

    [Fact]
    public void No_op_move_leaves_no_history()
    {
        var m = Create();

        Assert.False(m.Move(new[] { 1, 2 }, 2));
        Assert.False(m.CanUndo);
        Assert.False(m.IsDirty);
    }

    [Fact]
    public void Insert_adds_pages_of_another_source_at_the_index()
    {
        var m = Create(3);
        var inserted = new[] { new PageRef(2, 0), new PageRef(2, 1) };

        Assert.True(m.Insert(inserted, 1));

        Assert.Equal(new[] { new PageRef(1, 0), new PageRef(2, 0), new PageRef(2, 1), new PageRef(1, 1), new PageRef(1, 2) }, m.Pages);
        m.Undo();
        Assert.Equal(3, m.Count);
    }

    [Fact]
    public void Delete_keeps_at_least_one_page()
    {
        var m = Create(3);

        Assert.False(m.Delete(new[] { 0, 1, 2 }));
        Assert.True(m.Delete(new[] { 0, 2 }));
        Assert.Equal(new[] { 1 }, Order(m));
        Assert.False(m.Delete(new[] { 0 }));
    }

    [Fact]
    public void Rotate_changes_only_the_rotation_and_undo_restores_it()
    {
        var m = Create(3);

        m.Rotate(new[] { 1 }, 90);
        m.Rotate(new[] { 1, 2 }, -90);

        Assert.Equal(new[] { 0, 0, 270 }, m.Pages.Select(p => p.Rotation));
        m.Undo();
        Assert.Equal(new[] { 0, 90, 0 }, m.Pages.Select(p => p.Rotation));
        Assert.Equal("Seite 2 nach rechts gedreht", m.UndoDescription);
    }

    [Fact]
    public void A_new_operation_clears_redo()
    {
        var m = Create();
        m.Move(new[] { 0 }, 3);
        m.Undo();
        Assert.True(m.CanRedo);

        m.Delete(new[] { 4 });

        Assert.False(m.CanRedo);
    }

    [Fact]
    public void Mark_saved_and_reset_control_the_dirty_flag()
    {
        var m = Create();
        var dirtyEvents = 0;
        m.DirtyChanged += (_, _) => dirtyEvents++;

        m.Rotate(new[] { 0 }, 90);
        Assert.True(m.IsDirty);
        m.MarkSaved();
        Assert.False(m.IsDirty);
        m.Undo(); // the saved state is the rotated one
        Assert.True(m.IsDirty);

        m.Reset(new[] { new PageRef(9, 0) });
        Assert.False(m.IsDirty);
        Assert.False(m.CanUndo);
        Assert.True(dirtyEvents >= 3);
    }
}
