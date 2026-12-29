using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Toolbar;

namespace PdfViewer.Tests;

/// <summary>O2: toolbar order as data, overflow for narrow windows, undo/redo button state.</summary>
public class ToolbarTests
{
    // ---------------------------------------------------------------- configuration

    [Fact]
    public void Groups_AreInTheSpecifiedOrder()
    {
        var left = ToolbarConfiguration.Groups.Where(g => g.Side == ToolbarSide.Left).Select(g => g.Group);
        var right = ToolbarConfiguration.Groups.Where(g => g.Side == ToolbarSide.Right).Select(g => g.Group);

        Assert.Equal(new[] { ToolbarGroup.Sidebar, ToolbarGroup.Rotate, ToolbarGroup.Zoom, ToolbarGroup.History, ToolbarGroup.Page, ToolbarGroup.TextFormat, ToolbarGroup.Forms }, left);
        Assert.Equal(new[] { ToolbarGroup.Tools, ToolbarGroup.Search }, right);
    }

    [Fact]
    public void Elements_LeftToRight()
    {
        var names = ToolbarConfiguration.Items.Where(i => i.IsButton || i.ElementName is "ZoomBox" or "PageBox").Select(i => i.ElementName).ToList();

        Assert.Equal(
            new[]
            {
                "SidebarToggle", "RotateButton", "RotateMenuButton", "ZoomOutButton", "ZoomBox", "ZoomInButton", "UndoButton", "RedoButton", "PageBox",
                "TextBoxSizeUp", "TextBoxSizeDown", "TextBoxColorButton", "TextBoxBoldButton", "TextBoxItalicButton", "TextBoxAlignLeft", "TextBoxAlignCenter", "TextBoxAlignRight",
                "FormHighlightButton", "FormResetButton",
                "PenButton", "PenMenuButton", "HighlighterButton", "HighlighterMenuButton", "CommentButton", "EraserButton", "TextBoxButton", "SearchButton", "CommentPaneButton",
            },
            names);
    }

    [Fact]
    public void NoSettingsButton_InTheToolbar()
    {
        Assert.DoesNotContain(ToolbarConfiguration.Items, i => i.ElementName.Contains("Settings", StringComparison.Ordinal) || i.Name.Contains("Einstellungen", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryElement_HasANameAndATooltipWithItsShortcut()
    {
        foreach (var item in ToolbarConfiguration.Items)
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Name), item.ElementName);
            Assert.StartsWith(item.Name, item.ToolTip, StringComparison.Ordinal);
            if (item.Shortcut is { } shortcut)
            {
                Assert.Contains($"({shortcut})", item.ToolTip, StringComparison.Ordinal);
            }
        }

        Assert.Equal("Rückgängig (Strg+Z)", ToolbarConfiguration.Item("UndoButton").ToolTip);
        Assert.Equal("Wiederherstellen (Strg+Y)", ToolbarConfiguration.Item("RedoButton").ToolTip);
        Assert.Equal("Radieren", ToolbarConfiguration.Item("EraserButton").Title);
        Assert.Equal("Suchen (Strg+F)", ToolbarConfiguration.Item("SearchButton").ToolTip);
    }

    [Fact]
    public void ElementNames_AreUnique()
    {
        var names = ToolbarConfiguration.Items.Select(i => i.ElementName).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void PageSearchAndSidebarSwitch_ArePinned_AndToolsOutrankZoomHistoryRotate()
    {
        int P(ToolbarGroup g) => ToolbarConfiguration.Get(g).Priority;

        Assert.Equal(ToolbarConfiguration.Pinned, P(ToolbarGroup.Page));
        Assert.Equal(ToolbarConfiguration.Pinned, P(ToolbarGroup.Search));
        Assert.Equal(ToolbarConfiguration.Pinned, P(ToolbarGroup.Sidebar));
        Assert.True(P(ToolbarGroup.Tools) > P(ToolbarGroup.Zoom));
        Assert.True(P(ToolbarGroup.Zoom) > P(ToolbarGroup.History));
        Assert.True(P(ToolbarGroup.History) > P(ToolbarGroup.Rotate));
    }

    // ---------------------------------------------------------------- overflow

    private static readonly ToolbarGroupWidth[] Typical =
    {
        new(ToolbarGroup.Sidebar, 34),
        new(ToolbarGroup.Rotate, 60),
        new(ToolbarGroup.Zoom, 140),
        new(ToolbarGroup.History, 80),
        new(ToolbarGroup.Page, 110),
        new(ToolbarGroup.TextFormat, 300, Visible: false),
        new(ToolbarGroup.Forms, 80, Visible: false),
        new(ToolbarGroup.Tools, 180),
        new(ToolbarGroup.Search, 46),
    };

    private const double MoreButton = 34;

    [Fact]
    public void WideEnough_NothingOverflows()
    {
        var r = ToolbarOverflow.Compute(Typical, 900, MoreButton);

        Assert.False(r.HasOverflow);
        Assert.Equal(new[] { ToolbarGroup.Sidebar, ToolbarGroup.Rotate, ToolbarGroup.Zoom, ToolbarGroup.History, ToolbarGroup.Page, ToolbarGroup.Tools, ToolbarGroup.Search }, r.Shown);
    }

    [Fact]
    public void ExactlyFitting_NothingOverflows()
    {
        Assert.False(ToolbarOverflow.Compute(Typical, 650, MoreButton).HasOverflow);
    }

    [Theory]
    [InlineData(649, new[] { ToolbarGroup.Rotate })]
    [InlineData(590, new[] { ToolbarGroup.Rotate, ToolbarGroup.History })]
    [InlineData(520, new[] { ToolbarGroup.Rotate, ToolbarGroup.Zoom, ToolbarGroup.History })]
    [InlineData(380, new[] { ToolbarGroup.Rotate, ToolbarGroup.Zoom, ToolbarGroup.History, ToolbarGroup.Tools })]
    [InlineData(100, new[] { ToolbarGroup.Rotate, ToolbarGroup.Zoom, ToolbarGroup.History, ToolbarGroup.Tools })]
    public void Narrower_LowPriorityGroupsOverflowFirst_InToolbarOrder(double width, ToolbarGroup[] expected)
    {
        var r = ToolbarOverflow.Compute(Typical, width, MoreButton);

        Assert.Equal(expected, r.Overflow);
        Assert.Contains(ToolbarGroup.Page, r.Shown);
        Assert.Contains(ToolbarGroup.Search, r.Shown);
        Assert.Contains(ToolbarGroup.Sidebar, r.Shown);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(700)]
    [InlineData(600)]
    [InlineData(450)]
    [InlineData(200)]
    [InlineData(0)]
    public void NothingIsLost_AndTheRestFitsWithTheMoreButton(double width)
    {
        var groups = Typical.Select(g => g with { Visible = true }).ToArray();
        var r = ToolbarOverflow.Compute(groups, width, MoreButton);

        Assert.Equal(groups.Length, r.Shown.Count + r.Overflow.Count);
        Assert.Empty(r.Shown.Intersect(r.Overflow));
        var shown = groups.Where(g => r.Shown.Contains(g.Group)).Sum(g => g.Width);
        var pinned = groups.Where(g => ToolbarConfiguration.Get(g.Group).Priority == ToolbarConfiguration.Pinned).Sum(g => g.Width);
        Assert.True(shown <= Math.Max(width - (r.HasOverflow ? MoreButton : 0), pinned) + 0.5);
    }

    [Fact]
    public void ContextualGroup_OverflowsAfterZoom_ButBeforeTools()
    {
        var groups = Typical.Select(g => g.Group == ToolbarGroup.TextFormat ? g with { Visible = true } : g).ToArray();

        var r = ToolbarOverflow.Compute(groups, 520, MoreButton);

        Assert.Equal(new[] { ToolbarGroup.Rotate, ToolbarGroup.Zoom, ToolbarGroup.History, ToolbarGroup.TextFormat }, r.Overflow);
        Assert.Contains(ToolbarGroup.Tools, r.Shown);
    }

    // ---------------------------------------------------------------- undo / redo

    private static PageListModel Model(int pages = 3)
    {
        var model = new PageListModel();
        model.Reset(Enumerable.Range(0, pages).Select(i => new PageRef(1, i)));
        return model;
    }

    [Fact]
    public void NoDocument_BothDisabled_WithPlainTooltips()
    {
        var s = UndoRedoState.From(null, canEdit: true);

        Assert.False(s.CanUndo);
        Assert.False(s.CanRedo);
        Assert.Equal("Rückgängig (Strg+Z)", s.UndoToolTip);
        Assert.Equal("Wiederherstellen (Strg+Y)", s.RedoToolTip);
        Assert.Equal(s, UndoRedoState.None);
    }

    [Fact]
    public void AfterAnOperation_UndoIsEnabled_WithTheActionName()
    {
        var m = Model();
        m.Rotate(new[] { 0 }, 90);

        var s = UndoRedoState.From(m, canEdit: true);

        Assert.True(s.CanUndo);
        Assert.False(s.CanRedo);
        Assert.StartsWith("Rückgängig: ", s.UndoToolTip, StringComparison.Ordinal);
        Assert.Contains(m.UndoDescription!, s.UndoToolTip, StringComparison.Ordinal);
        Assert.EndsWith("(Strg+Z)", s.UndoToolTip, StringComparison.Ordinal);
    }

    [Fact]
    public void UndoThenRedo_FollowTheHistory()
    {
        var m = Model();
        m.Rotate(new[] { 1 }, 90);
        m.Undo();

        var afterUndo = UndoRedoState.From(m, canEdit: true);
        Assert.False(afterUndo.CanUndo);
        Assert.True(afterUndo.CanRedo);
        Assert.StartsWith("Wiederherstellen: ", afterUndo.RedoToolTip, StringComparison.Ordinal);

        m.Redo();
        var afterRedo = UndoRedoState.From(m, canEdit: true);
        Assert.True(afterRedo.CanUndo);
        Assert.False(afterRedo.CanRedo);
    }

    [Fact]
    public void WhileSaving_BothDisabled()
    {
        var m = Model();
        m.Rotate(new[] { 0 }, 90);
        m.Rotate(new[] { 0 }, 90);
        m.Undo();

        var s = UndoRedoState.From(m, canEdit: false);

        Assert.False(s.CanUndo);
        Assert.False(s.CanRedo);
        Assert.Equal("Rückgängig (Strg+Z)", s.UndoToolTip);
    }

    [Fact]
    public void SwitchingSessions_ShowsTheStateOfTheActiveOne()
    {
        var edited = Model();
        edited.Delete(new[] { 2 });
        var fresh = Model();

        Assert.True(UndoRedoState.From(edited, true).CanUndo);
        Assert.False(UndoRedoState.From(fresh, true).CanUndo);
        Assert.True(UndoRedoState.From(edited, true).CanUndo); // and back: nothing was lost
    }

    [Fact]
    public void HistoryChanged_IsRaisedForPagesAnnotationsFormsUndoRedoAndReset()
    {
        var m = Model();
        var count = 0;
        m.HistoryChanged += (_, _) => count++;

        m.Rotate(new[] { 0 }, 90);
        Assert.Equal(1, count);
        m.AddAnnotations(new[] { (m[0], (Annotation)new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(0, 0, 10, 10)) })) });
        Assert.Equal(2, count);
        m.SetFormValue(1, "Name", FormValue.OfText("x"));
        Assert.Equal(3, count);
        m.Undo();
        Assert.Equal(4, count);
        m.Redo();
        Assert.Equal(5, count);
        m.Reset(new[] { new PageRef(1, 0) });
        Assert.Equal(6, count);
        Assert.False(UndoRedoState.From(m, true).CanUndo);
    }

    [Fact]
    public void NoOp_DoesNotRaiseHistoryChanged()
    {
        var m = Model();
        var count = 0;
        m.HistoryChanged += (_, _) => count++;

        m.Rotate(Array.Empty<int>(), 90);
        m.Undo();

        Assert.Equal(0, count);
    }
}
