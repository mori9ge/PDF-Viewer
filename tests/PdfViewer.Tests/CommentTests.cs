using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;

namespace PdfViewer.Tests;

/// <summary>
/// Comments (decisions 181 to 184): when one is made, changed or dropped, which ones can be edited, where sign and card are, and what
/// saving changes about the annotations of a file.
/// </summary>
public sealed class CommentTests
{
    private static readonly AnnotationColor Yellow = AnnotationPalette.DefaultHighlight;
    private static readonly AnnotationColor Red = new(200, 0, 0);
    private static readonly RectD Page = new(0, 0, 595, 842);

    private static HighlightAnnotation Highlight(RectD? rect = null, string comment = "", int fileIndex = -1, bool locked = false) =>
        new(AnnotationIds.Next(), Yellow, new[] { Quad.FromRect(rect ?? new RectD(72, 100, 200, 14)) }) { Comment = comment, FileIndex = fileIndex, IsReadOnly = locked };

    private static InkAnnotation Ink(string comment = "", int fileIndex = -1) =>
        new(AnnotationIds.Next(), Red, 2, new IReadOnlyList<PointD>[] { new[] { new PointD(10, 10), new PointD(50, 60) } }) { Comment = comment, FileIndex = fileIndex };

    private static ForeignComment Foreign(int fileIndex, bool hasIcon = false) =>
        new(AnnotationIds.Next(), Yellow, new[] { Quad.FromRect(new RectD(300, 300, 50, 20)) }, hasIcon) { Comment = "fremd", FileIndex = fileIndex, IsReadOnly = true };

    private static PageListModel Model(out PageRef page, params Annotation[] fromFile)
    {
        page = new PageRef(1, 0);
        var model = new PageListModel { AnnotationSource = new Source(PageAnnotations.Create(fromFile)) };
        model.Reset(new[] { page, new PageRef(1, 1) });
        return model;
    }

    private sealed class Source(PageAnnotations annotations) : IAnnotationSource
    {
        public PageAnnotations? TryGetImported(PageRef page) => page.SourcePageIndex == 0 ? annotations : PageAnnotations.Empty;

        public PageAnnotations GetImported(PageRef page) => TryGetImported(page)!;
    }

    // ---------------------------------------------------------------- text

    [Theory]
    [InlineData("a\r\nb\rc\nd", "a\nb\nc\nd")]
    [InlineData("Grüße, § 5 Abs. 2 – „Zitat“ 😀\tEnde ", "Grüße, § 5 Abs. 2 – „Zitat“ 😀\tEnde ")]
    [InlineData("a\0b\u0007c\u0085d", "abcd")]
    [InlineData("", "")]
    public void Text_keeps_everything_but_control_characters(string typed, string expected)
    {
        var text = CommentText.Normalize(typed);
        Assert.Equal(expected, text);
        Assert.Equal(text, CommentText.Normalize(CommentText.ToFile(text)));
        Assert.DoesNotContain('\n', CommentText.ToFile(text));
    }

    [Fact]
    public void A_huge_comment_is_cut_for_the_display_and_never_in_the_middle_of_a_character()
    {
        Assert.Equal((new string('x', CommentText.MaxLength), false), CommentText.FromFile(new string('x', CommentText.MaxLength)));
        var (text, cut) = CommentText.FromFile(new string('x', CommentText.MaxLength - 2) + "😀😀😀");
        Assert.True(cut);
        Assert.Equal(new string('x', CommentText.MaxLength - 2) + "…", text);
        Assert.True(CommentText.FromFile(new string('y', 1_000_000)).Text.Length <= CommentText.MaxLength);
    }

    // ---------------------------------------------------------------- made, changed, dropped

    [Theory]
    [InlineData(true, "", "", CommentAction.None)]
    [InlineData(true, "", " \r\n\t ", CommentAction.None)]
    [InlineData(true, "", "Neu", CommentAction.Add)]
    [InlineData(false, "alt", "alt", CommentAction.None)]
    [InlineData(false, "a\nb", "a\r\nb", CommentAction.None)] // the text field has its own line breaks
    [InlineData(false, "alt", "neu", CommentAction.Change)]
    [InlineData(false, "alt", "  ", CommentAction.ClearText)]
    [InlineData(false, "", "", CommentAction.None)] // the card of a mark without a comment, closed again
    [InlineData(false, "", "erster", CommentAction.Change)]
    public void Closing_the_card_does_what_the_text_says(bool isNew, string before, string after, CommentAction expected) =>
        Assert.Equal(expected, CommentPolicy.OnClose(isNew, before, after));

    [Fact]
    public void Only_own_kinds_that_are_not_locked_can_be_edited()
    {
        Assert.True(CommentPolicy.CanEdit(Highlight()));
        Assert.True(CommentPolicy.CanEdit(Ink("x")));
        Assert.False(CommentPolicy.CanEdit(Highlight(comment: "x", locked: true)));
        Assert.False(CommentPolicy.CanEdit(Foreign(0)));
        Assert.False(CommentPolicy.CanEdit(new TextBoxAnnotation(1, Red, new RectD(0, 0, 10, 10), "Text", 12)));
        Assert.True(CommentPolicy.DeletesMark(Highlight()));
        Assert.False(CommentPolicy.DeletesMark(Ink()));
    }

    [Fact]
    public void A_comment_over_a_page_break_belongs_to_the_first_mark_and_is_one_step()
    {
        var model = Model(out var page);
        var marks = new[] { (page, (Annotation)Highlight()), (new PageRef(1, 1), Highlight()) };
        Assert.True(model.AddAnnotations(CommentPolicy.Attach(marks, "Über\r\nzwei Seiten", (m, text) => (m.Item1, m.Item2 with { Comment = text })), "Kommentar hinzugefügt"));
        Assert.Equal("Über\nzwei Seiten", Assert.Single(model.GetAnnotations(page).Comments).Comment);
        Assert.Empty(model.GetAnnotations(new PageRef(1, 1)).Comments);
        Assert.Equal("Kommentar hinzugefügt", model.UndoDescription);
        model.Undo();
        Assert.Equal((0, 0, false), (model.GetAnnotations(page).Count, model.GetAnnotations(new PageRef(1, 1)).Count, model.IsDirty));
    }

    [Fact]
    public void Changing_a_comment_is_undone_like_every_annotation_and_renders_no_tile_again()
    {
        var original = Highlight(comment: "alt", fileIndex: 0);
        var model = Model(out var page, original);
        var before = model.GetAnnotations(page);
        Assert.True(model.ReplaceAnnotation(page, original with { Comment = "neu" }, "Kommentar geändert"));
        Assert.True(model.IsDirty);
        Assert.Equal("neu", model.GetAnnotations(page).Find(original.Id)!.Comment);
        Assert.Equal(before.HighlightRevision, model.GetAnnotations(page).HighlightRevision);
        Assert.NotEqual(before.Revision, model.GetAnnotations(page).Revision);
        model.Undo();
        Assert.Equal(("alt", false), (model.GetAnnotations(page).Find(original.Id)!.Comment, model.IsDirty));
        Assert.True(model.SetAnnotationColor(page, original.Id, Red));
        Assert.Equal("alt", model.GetAnnotations(page).Find(original.Id)!.Comment);
        Assert.NotEqual(before.HighlightRevision, model.GetAnnotations(page).HighlightRevision);
    }

    [Fact]
    public void What_is_read_only_is_never_changed()
    {
        var (locked, foreign) = (Highlight(comment: "x", fileIndex: 0, locked: true), Foreign(1));
        var model = Model(out var page, locked, foreign);
        foreach (var a in new Annotation[] { locked, foreign })
        {
            Assert.False(model.RemoveAnnotation(page, a.Id));
            Assert.False(model.SetAnnotationColor(page, a.Id, Red));
            Assert.False(model.ReplaceAnnotation(page, a with { Comment = "neu" }, "x"));
        }

        Assert.False(model.IsDirty || model.CanUndo);
    }

    [Fact]
    public void Texts_never_get_into_a_log_line() =>
        Assert.DoesNotContain("geheim", $"{Highlight(comment: "geheim")} {Foreign(0) with { Comment = "geheim" }} {new TextBoxAnnotation(1, Red, Page, "geheim", 12)}", StringComparison.Ordinal);

    // ---------------------------------------------------------------- what saving changes (decision 183)

    [Fact]
    public void Untouched_annotations_of_a_file_are_not_mentioned()
    {
        var model = Model(out var page, Highlight(comment: "a", fileIndex: 0), Foreign(1), Ink(fileIndex: 3));
        Assert.Empty(AnnotationEdit.ForSaving(model.GetAnnotations(page)));
        var own = Highlight(comment: "eigener");
        model.AddAnnotations(new[] { (page, (Annotation)own) });
        Assert.Equal(new[] { new AnnotationEdit(AnnotationEditKind.Add, -1, own) }, AnnotationEdit.ForSaving(model.GetAnnotations(page)));
        model.Undo();
        Assert.Empty(AnnotationEdit.ForSaving(model.GetAnnotations(page)));
    }

    [Fact]
    public void Only_the_change_itself_is_written()
    {
        var (a, b, c) = (Highlight(comment: "a", fileIndex: 0), Highlight(comment: "b", fileIndex: 2), Ink(fileIndex: 5));
        var box = new TextBoxAnnotation(AnnotationIds.Next(), Red, new RectD(1, 1, 90, 30), "Text", 12) { FileIndex = 6 };
        var model = Model(out var page, a, b, c, box);
        model.ReplaceAnnotation(page, a with { Comment = "neu" }, "x");
        model.SetAnnotationColor(page, b.Id, Red);
        model.RemoveAnnotation(page, c.Id);
        model.ReplaceAnnotation(page, box.WithText("Anders"), "x");
        var edits = AnnotationEdit.ForSaving(model.GetAnnotations(page));
        Assert.Equal(
            new[] { (AnnotationEditKind.Update, 0, false, true), (AnnotationEditKind.Update, 2, true, false), (AnnotationEditKind.Remove, 5, false, false), (AnnotationEditKind.Remove, 6, false, false), (AnnotationEditKind.Add, -1, false, false) },
            edits.Select(e => (e.Kind, e.FileIndex, e.NewColor, e.NewComment)));
        Assert.Equal("neu", edits[0].Annotation!.Comment);
    }

    [Fact]
    public void Removing_everything_removes_it_from_the_file()
    {
        var (a, b) = (Highlight(fileIndex: 0), Ink(fileIndex: 1));
        var model = Model(out var page, a, b);
        model.RemoveAnnotations(new[] { (page, a.Id), (page, b.Id) });
        Assert.Equal(new[] { 0, 1 }, AnnotationEdit.ForSaving(model.GetAnnotations(page)).Select(e => e.FileIndex));
    }

    [Fact]
    public void The_printer_gets_what_the_view_draws()
    {
        var (a, foreign) = (Highlight(comment: "a", fileIndex: 0), Foreign(1));
        var edits = AnnotationEdit.ForPrinting(PageAnnotations.Create(new Annotation[] { a, foreign }));
        Assert.Equal(new[] { new AnnotationEdit(AnnotationEditKind.Remove, 0, null), new AnnotationEdit(AnnotationEditKind.Add, -1, a) }, edits);
    }

    // ---------------------------------------------------------------- geometry

    [Fact]
    public void An_area_is_drawn_in_any_direction_and_stays_on_the_page()
    {
        Assert.Equal(new RectD(100, 200, 50, 40), CommentGeometry.AreaFromDrag(new PointD(150, 240), new PointD(100, 200), Page));
        Assert.Equal(RectD.FromLtrb(500, 800, 595, 842), CommentGeometry.AreaFromDrag(new PointD(500, 800), new PointD(900, 900), Page));
        Assert.Null(CommentGeometry.AreaFromDrag(new PointD(100, 100), new PointD(103, 300), Page));
        Assert.Null(CommentGeometry.AreaFromDrag(new PointD(100, 100), new PointD(100, 100), Page));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void An_area_drawn_on_a_rotated_page_is_the_same_place_in_the_view(int rotation)
    {
        var transform = new PageTransform(Page, rotation, 1.5, new PointD(30, 40));
        var drawn = new RectD(200, 300, 120, 60); // in the view
        var area = CommentGeometry.AreaFromDrag(transform.ToPage(new PointD(drawn.Left, drawn.Top)), transform.ToPage(new PointD(drawn.Right, drawn.Bottom)), Page)!.Value;
        var mark = Highlight(area, "Kommentar");
        AssertRect(drawn, CommentGeometry.Anchor(mark, transform));

        // The sign is at the upper right corner as seen on screen, whatever the rotation.
        var sign = CommentGeometry.Sign(mark, transform)!.Value;
        Assert.Equal((CommentGeometry.SignSize, CommentGeometry.SignSize), (sign.Width, sign.Height));
        Assert.True(sign.IntersectsWith(new RectD(drawn.Right - 4, drawn.Top - 4, 8, 8)), $"{sign}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void The_sign_never_leaves_the_page(int rotation)
    {
        var transform = new PageTransform(Page, rotation, 2, new PointD(0, 0));
        var page = transform.ToView(Page);
        foreach (var rect in new[] { new RectD(0, 0, 10, 10), new RectD(585, 0, 10, 10), new RectD(0, 832, 10, 10), new RectD(585, 832, 10, 10) })
        {
            var sign = CommentGeometry.Sign(Highlight(rect, "x"), transform)!.Value;
            Assert.True(sign.Left >= page.Left && sign.Top >= page.Top && sign.Right <= page.Right && sign.Bottom <= page.Bottom, $"{rect}: {sign}");
        }
    }

    [Fact]
    public void Only_a_comment_without_a_sign_of_its_own_gets_one()
    {
        var transform = new PageTransform(Page, 0, 1, default);
        Assert.Null(CommentGeometry.Sign(Highlight(), transform));
        Assert.Null(CommentGeometry.Sign(Highlight(comment: " \n"), transform));
        Assert.Null(CommentGeometry.Sign(Foreign(0, hasIcon: true), transform));
        Assert.NotNull(CommentGeometry.Sign(Foreign(0), transform));
        Assert.NotNull(CommentGeometry.Sign(Ink("x"), transform));
    }

    /// <summary>Marks everywhere, also outside and larger than the view (zoom): the card is always completely visible.</summary>
    [Theory]
    [InlineData(1000, 800)]
    [InlineData(420, 300)]
    [InlineData(200, 120)]
    public void The_card_is_always_completely_in_the_view(double width, double height)
    {
        var area = new RectD(0, 60, width, height);
        var card = CommentGeometry.Fit(new SizeD(300, 220), area);
        for (var x = -400.0; x < width + 400; x += 37)
        {
            for (var y = -400.0; y < height + 400; y += 41)
            {
                foreach (var (w, h) in new[] { (20.0, 12.0), (500.0, 14.0), (3000.0, 3000.0) })
                {
                    var at = CommentGeometry.PlaceCard(new RectD(x, y, w, h), card, area);
                    Assert.True(at.X >= area.Left && at.Y >= area.Top && at.X + card.Width <= area.Right && at.Y + card.Height <= area.Bottom, $"mark {x},{y} {w}x{h}: {at}");
                }
            }
        }
    }

    [Fact]
    public void The_card_stands_beside_the_mark_and_covers_it_only_if_there_is_no_room()
    {
        var area = new RectD(0, 0, 1000, 800);
        var card = new SizeD(300, 200);
        Assert.Equal(new PointD(308, 100), CommentGeometry.PlaceCard(new RectD(100, 100, 200, 14), card, area));
        Assert.Equal(new PointD(392, 100), CommentGeometry.PlaceCard(new RectD(700, 100, 200, 14), card, area)); // no room at the right
        Assert.Equal(new PointD(150, 122), CommentGeometry.PlaceCard(new RectD(150, 100, 700, 14), card, area)); // neither right nor left
        Assert.Equal(new PointD(150, 492), CommentGeometry.PlaceCard(new RectD(150, 700, 700, 14), card, area)); // at the lower edge
        Assert.Equal(new PointD(692, 592), CommentGeometry.PlaceCard(new RectD(-50, -50, 2000, 2000), card, area)); // fills the view
    }

    // ---------------------------------------------------------------- keyboard

    [Fact]
    public void The_next_comment_is_the_next_one_on_the_page()
    {
        var (low, high, right) = (Highlight(new RectD(72, 500, 100, 14), "3"), Highlight(new RectD(72, 100, 100, 14), "1"), Highlight(new RectD(300, 100, 100, 14), "2"));
        var comments = PageAnnotations.Create(new Annotation[] { low, right, high, Highlight() }).Comments;
        Assert.Equal(3, comments.Count);
        Assert.Equal(high, CommentNavigation.Next(comments, null));
        Assert.Equal(right, CommentNavigation.Next(comments, high.Id));
        Assert.Equal(low, CommentNavigation.Next(comments, right.Id));
        Assert.Null(CommentNavigation.Next(comments, low.Id));
        Assert.Equal(high, CommentNavigation.Next(comments, 999_999)); // the mark left behind has no comment
        Assert.Null(CommentNavigation.Next(Array.Empty<Annotation>(), null));
    }

    [Fact]
    public void Drawing_an_area_is_a_tool_mode_of_its_own()
    {
        var tools = new ToolModeState();
        tools.Toggle(ToolMode.Comment);
        Assert.True(tools.CapturesPointer && !tools.AllowsTextSelection);
        Assert.True(tools.Escape());
        Assert.Equal(ToolMode.Select, tools.Mode);
    }

    private static void AssertRect(RectD expected, RectD actual)
    {
        Assert.Equal(expected.Left, actual.Left, 6);
        Assert.Equal(expected.Top, actual.Top, 6);
        Assert.Equal(expected.Right, actual.Right, 6);
        Assert.Equal(expected.Bottom, actual.Bottom, 6);
    }
}
