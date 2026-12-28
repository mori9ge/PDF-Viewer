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
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 14, 5, 9, TimeSpan.Zero);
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
        Assert.Equal(expected, CommentPolicy.OnClose(isNew, CommentContent.Plain(before), CommentContent.Create(after, Array.Empty<CommentRun>())));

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
        Assert.True(model.AddAnnotations(CommentPolicy.Attach(marks, CommentContent.Create("Über\r\nzwei Seiten", Array.Empty<CommentRun>()), "Max Beispiel", Now), "Kommentar hinzugefügt"));
        var comment = Assert.Single(model.GetAnnotations(page).Comments);
        Assert.Equal(("Über\nzwei Seiten", "Max Beispiel", Now), (comment.Comment, comment.Author, comment.Modified));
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

        // The sign is at the right edge as seen on screen, at the height of the mark, whatever the rotation.
        var sign = Assert.Single(CommentGeometry.Signs(new Annotation[] { mark }, transform, 10_000)).Sign;
        var page = transform.ToView(Page);
        Assert.Equal((CommentGeometry.SignSize, CommentGeometry.SignSize), (sign.Width, sign.Height));
        Assert.Equal(page.Right - CommentGeometry.SignMargin, sign.Right, 6);
        Assert.Equal(drawn.Center.Y, sign.Center.Y, 6);
        Assert.Equal(sign, CommentGeometry.SignPlace(mark, transform, 10_000));

        // A page that is wider than the view: at the edge of the view.
        Assert.Equal(400 - CommentGeometry.SignMargin, CommentGeometry.SignPlace(mark, transform, 400).Right, 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Signs_never_leave_the_page_nor_cover_each_other(int rotation)
    {
        var transform = new PageTransform(Page, rotation, 2, new PointD(0, 0));
        var page = transform.ToView(Page);
        var rects = new[] { new RectD(0, 0, 10, 10), new RectD(585, 0, 10, 10), new RectD(300, 3, 10, 10), new RectD(0, 832, 10, 10), new RectD(585, 832, 10, 10), new RectD(300, 830, 10, 10), new RectD(0, 0, 595, 842) };
        var signs = CommentGeometry.Signs(rects.Select(r => (Annotation)Highlight(r, "x")).ToArray(), transform, 10_000);
        Assert.Equal(rects.Length, signs.Count);
        foreach (var (_, sign) in signs)
        {
            Assert.True(sign.Left >= page.Left && sign.Top >= page.Top && sign.Right <= page.Right && sign.Bottom <= page.Bottom, $"{sign}");
            Assert.Single(signs, s => s.Sign.IntersectsWith(sign));
        }
    }

    [Fact]
    public void More_signs_than_the_page_is_high_stay_on_the_page()
    {
        var transform = new PageTransform(Page, 0, 0.1, new PointD(0, 0));
        var signs = CommentGeometry.Signs(Enumerable.Range(0, 50).Select(i => (Annotation)Highlight(new RectD(72, 10 * i, 50, 9), "x")).ToArray(), transform, 1000);
        Assert.All(signs, s => Assert.InRange(s.Sign.Top, 0, 84.2 - CommentGeometry.SignSize + 1e-6));
    }

    [Fact]
    public void Only_a_comment_without_a_sign_of_its_own_gets_one()
    {
        var transform = new PageTransform(Page, 0, 1, default);
        var with = new Annotation[] { Foreign(0), Ink("x"), Highlight(comment: "x") };
        var without = new Annotation[] { Highlight(), Highlight(comment: " \n"), Foreign(0, hasIcon: true) };
        Assert.Equal(with.Select(a => a.Id).Order(), CommentGeometry.Signs(without.Concat(with).ToArray(), transform, 1000).Select(s => s.Annotation.Id).Order());
    }

    /// <summary>In the pane beside the page: at the height of the sign, always completely visible (decision 188).</summary>
    [Fact]
    public void The_card_stands_at_the_height_of_its_sign_and_never_leaves_the_pane()
    {
        Assert.Equal(240, CommentGeometry.PlaceCard(300, 200, 800));
        for (var y = -500.0; y < 1500; y += 13)
        {
            foreach (var height in new[] { 100.0, 400, 784 })
            {
                var top = CommentGeometry.PlaceCard(y, height, 800);
                Assert.InRange(top, CommentGeometry.Gap, 800 - CommentGeometry.Gap - height);
            }
        }

        Assert.Equal(CommentGeometry.Gap, CommentGeometry.PlaceCard(50, 200, 100)); // a pane that is too low: the upper part
    }

    [Theory]
    [InlineData(1.0, 800, 1200, 860, null)] // still fits
    [InlineData(1.0, 800, 900, 560, 0.67)]
    [InlineData(1.0, 800, 750, 450, 0.53)] // the margins were cut off before
    [InlineData(1.0, 800, 700, 300, 0.5)] // not smaller
    [InlineData(6.0, 4800, 900, 560, null)] // zoomed in
    [InlineData(0.4, 320, 330, 200, 0.4)] // never larger
    public void Pages_seen_as_a_whole_stay_so_beside_the_pane(double zoom, double page, double before, double after, double? expected) =>
        Assert.Equal(expected, CommentGeometry.ZoomBeside(zoom, page, 12, before, after));

    [Fact]
    public void The_line_leads_from_the_sign_or_the_mark_to_the_card()
    {
        var (mark, sign, card) = (new RectD(100, 100, 200, 14), new RectD(600, 97, 20, 20), new RectD(644, 47, 300, 200));
        Assert.Equal((new PointD(620, 107), new PointD(644, 107)), CommentGeometry.Connector(mark, sign, 628, card));
        Assert.Equal((new PointD(300, 107), new PointD(644, 107)), CommentGeometry.Connector(mark, null, 628, card)); // a new comment has no sign
        Assert.Equal((new PointD(628, 107), new PointD(644, 107)), CommentGeometry.Connector(mark with { Width = 900 }, null, 628, card)); // goes on behind the view
        Assert.Equal(new PointD(644, 158), CommentGeometry.Connector(mark, sign, 628, card with { Y = 150 }).To); // ends at the card
    }

    [Fact]
    public void All_comments_are_listed_page_by_page_from_top_to_bottom()
    {
        var (low, high) = (Highlight(new RectD(72, 500, 100, 14), "b"), Highlight(new RectD(72, 100, 100, 14), "a"));
        var second = Highlight(comment: "c");
        var (one, two, three) = (new PageRef(1, 0), new PageRef(1, 1), new PageRef(2, 0));
        var read = new Dictionary<PageRef, PageAnnotations> { [one] = PageAnnotations.Create(new Annotation[] { low, Highlight(), high }), [two] = PageAnnotations.Create(new[] { second }) };
        var list = CommentList.Build(new[] { two with { Rotation = 90 }, one, three, two, three with { Rotation = 180 } }, read.GetValueOrDefault);
        Assert.Equal(new[] { (0, two, second.Id), (1, one, high.Id), (1, one, low.Id), (3, two, second.Id) }, list.Entries.Select(e => (e.Page, e.Key, e.Comment.Id)));
        Assert.Equal(new[] { three }, list.Unread); // each once
        Assert.Empty(CommentList.Build(Array.Empty<PageRef>(), _ => null).Entries);
        Assert.DoesNotContain("\"a\"", list.Entries[1].ToString(), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- formats, author, date (decision 185)

    private static CommentContent Styled(params (string Text, CommentStyle Style)[] pieces) =>
        CommentContent.Create(string.Concat(pieces.Select(p => p.Text)), pieces.Select(p => new CommentRun(p.Text.Length, p.Style)));

    [Fact]
    public void Formats_have_one_form_for_each_look()
    {
        var content = Styled(("Fe", CommentStyle.Bold), ("tt", CommentStyle.Bold), ("\r\n", CommentStyle.Bold), ("a\0b", CommentStyle.Italic), (" Ende", 0));
        Assert.Equal("Fett\nab Ende", content.Text);
        Assert.Equal(new[] { new CommentRun(4, CommentStyle.Bold), new CommentRun(1, 0), new CommentRun(2, CommentStyle.Italic), new CommentRun(5, 0) }, content.Runs);
        Assert.Equal(content, Styled(("Fett", CommentStyle.Bold), ("\n", CommentStyle.Underline), ("ab", CommentStyle.Italic), (" Ende", 0)));
        Assert.NotEqual(content, CommentContent.Plain(content.Text));
        Assert.Equal(CommentContent.Plain("a b"), Styled(("a", 0), (" b", 0)));
        Assert.Equal(content.Text, string.Concat(content.Pieces().Select(p => p.Text)));
        Assert.Equal(CommentStyle.Bold, CommentContent.Create("ab", new[] { new CommentRun(int.MaxValue, CommentStyle.Bold), new CommentRun(int.MaxValue, 0) }).Runs.Single().Style);
        Assert.Equal(CommentText.MaxLength - 1, CommentContent.Create(new string('x', CommentText.MaxLength - 1) + "😀", Array.Empty<CommentRun>()).Text.Length);
        Assert.DoesNotContain("Fett", content.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Another_format_is_a_change()
    {
        var (plain, bold) = (CommentContent.Plain("Text"), Styled(("Text", CommentStyle.Bold)));
        Assert.Equal(CommentAction.Change, CommentPolicy.OnClose(false, plain, bold));
        Assert.Equal(CommentAction.None, CommentPolicy.OnClose(false, bold, Styled(("Te", CommentStyle.Bold), ("xt", CommentStyle.Bold))));
        var original = Highlight(comment: "Text", fileIndex: 0);
        var model = Model(out var page, original);
        model.ReplaceAnnotation(page, CommentPolicy.Write(original, bold, "Max", Now), "x");
        Assert.True(Assert.Single(AnnotationEdit.ForSaving(model.GetAnnotations(page))).NewComment);
    }

    [Fact]
    public void The_name_of_someone_else_stays_at_their_comment()
    {
        Assert.Equal("Erika", CommentPolicy.Write(Highlight(comment: "x") with { Author = "Erika" }, CommentContent.Plain("y"), "Max", Now).Author);
        Assert.Equal("Max", CommentPolicy.Write(Highlight(), CommentContent.Plain("y"), " Max ", Now).Author);
        Assert.Equal(string.Empty, CommentPolicy.Write(Highlight(), CommentContent.Plain("y"), "", Now).Author);
    }

    [Fact]
    public void Formats_come_back_from_the_file()
    {
        foreach (var content in new[]
                 {
                     Styled(("Prüfen", CommentStyle.Bold | CommentStyle.Underline), (": § 5 <a> & \"b\" 'c'  😀\n\n\tEnde ", 0), ("kursiv ", CommentStyle.Italic), ("\n", 0)),
                     Styled((" ", CommentStyle.Underline), ("x", 0)),
                     CommentContent.Plain("Nur Text\nzweite Zeile"),
                     CommentContent.Empty,
                 })
        {
            Assert.Equal(content, CommentRichText.FromFile(CommentRichText.ToFile(content), content.Text));
        }
    }

    [Theory]
    [InlineData("<body><p>a <b>fett</b> <i>k</i></p></body>", "a fett k", "2,0;4,1;1,0;1,2")]
    [InlineData("<?xml version=\"1.0\"?>\n<body xmlns=\"x\">\n <p style='font-weight:bold'>a</p>\n <p><span style=\"text-decoration: underline word\">b</span></p>\n</body>", "a\nb", "1,1;1,0;1,4")]
    [InlineData("<body style=\"font:bold italic 12pt Helv\"><p>a<span style=\"font-weight:normal;font-style:normal\">b</span></p></body>", "ab", "1,3;1,0")]
    [InlineData("<x:body xmlns:x=\"y\"><x:p>a&amp;&#98;<x:br/><!-- <c> --><x:u>&#x64;</x:u></x:p></x:body>", "a&b\nd", "4,0;1,4")]
    [InlineData("<body><p><b>a  b</b></p></body>", "a b", "3,1")] // other white space
    [InlineData("<body><p><b>anders</b></p></body>", "Text", "")] // says something else
    [InlineData("<body><p><b>Text und mehr</b></p></body>", "Text", "")]
    [InlineData("<body><p><b>Text</p></body>", "Text", "")] // broken
    [InlineData("<body><p><b>Text</b></p>", "Text", "")]
    [InlineData("<body><p><b>Text</b", "Text", "")]
    [InlineData("<b>Text</b></p>", "Text", "")]
    [InlineData("<b>Te</b><b>xt</b>", "Text", "")]
    [InlineData("<b style=\"x>Text</b>", "Text", "")]
    [InlineData("<!DOCTYPE b [<!ENTITY e \"Text\">]><b>&e;</b>", "Text", "")]
    [InlineData("<b>Text&e;</b>", "Text", "")]
    [InlineData("<b>Text&#xD800;</b>", "Text", "")]
    [InlineData("<!-- <b>Text</b>", "Text", "")]
    [InlineData("Text", "Text", "")]
    [InlineData("<>Text</>", "Text", "")]
    public void Formats_of_other_programs(string richText, string text, string runs)
    {
        var content = CommentRichText.FromFile(richText, text);
        Assert.Equal(text, content.Text);
        Assert.Equal(runs, string.Join(';', content.Runs.Select(r => $"{r.Length},{(int)r.Style}")));
    }

    [Fact]
    public void Damaged_formats_never_throw_and_never_take_long()
    {
        var good = CommentRichText.ToFile(Styled(("fett & <x>", CommentStyle.Bold), ("\nn", 0)));
        var random = new Random(185);
        for (var i = 0; i < 3000; i++)
        {
            var damaged = good.ToCharArray();
            for (var k = 0; k < 3; k++)
            {
                damaged[random.Next(damaged.Length)] = "<>&;\"'/=! p"[random.Next(11)];
            }

            Assert.Equal("fett & <x>\nn", CommentRichText.FromFile(new string(damaged)[..random.Next(damaged.Length)], "fett & <x>\nn").Text);
        }

        foreach (var piece in new[] { "<b>", "<", "&", "<!--", "<a b='", "</b>", "<p/>", "a=" })
        {
            Assert.False(CommentRichText.FromFile("<b>" + string.Concat(Enumerable.Repeat(piece, 900_000 / piece.Length)), "x").IsFormatted);
        }
    }

    [Theory]
    [InlineData("Max Krause", "MK")]
    [InlineData("Dr. Elena Weber", "EW")]
    [InlineData("  anna  maria von \t Österreich ", "AÖ")]
    [InlineData("Max", "M")]
    [InlineData("Dr.", "D")]
    [InlineData("- 😀", "")]
    [InlineData("", "")]
    public void Initials(string name, string expected) => Assert.Equal(expected, CommentByline.Initials(name));

    [Fact]
    public void A_name_is_one_short_line()
    {
        Assert.Equal("Max Krause", CommentByline.NormalizeName(" Max\r\n\0Krause "));
        Assert.Equal(string.Empty, CommentByline.NormalizeName(null));
        Assert.Equal(CommentByline.MaxNameLength - 1, CommentByline.NormalizeName(new string('x', CommentByline.MaxNameLength - 1) + "😀").Length);
    }

    [Theory]
    [InlineData(0, "Gerade eben")]
    [InlineData(-30, "Gerade eben")] // clocks differ a little
    [InlineData(60, "Vor 1 Minute")]
    [InlineData(15 * 60, "Vor 15 Minuten")]
    [InlineData(3600, "Vor 1 Stunde")]
    [InlineData(14 * 3600, "Vor 14 Stunden")]
    [InlineData(15 * 3600, "Gestern, 23:05")]
    [InlineData(48 * 3600, "25.12.2026, 14:05")]
    [InlineData(-3600, "27.12.2026, 15:05")]
    public void How_long_ago(int seconds, string expected) => Assert.Equal(expected, CommentByline.Describe(Now.AddSeconds(-seconds), Now));

    [Theory]
    [InlineData("D:20261227140509Z", "2026-12-27T14:05:09")]
    [InlineData("D:20261227140509+01'00'", "2026-12-27T13:05:09")]
    [InlineData("D:20261227140509-0330", "2026-12-27T17:35:09")]
    [InlineData("20261227", "2026-12-27T00:00:00")]
    [InlineData("D:2026", "2026-01-01T00:00:00")]
    [InlineData("D:20261327", null)]
    [InlineData("D:00010101000000+01'00'", null)]
    [InlineData("gestern", null)]
    [InlineData("", null)]
    public void Dates_of_a_file(string date, string? expected) =>
        Assert.Equal(expected, CommentByline.FromFile(date)?.ToString("s", System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void A_date_comes_back_from_the_file() => Assert.Equal(Now, CommentByline.FromFile(CommentByline.ToFile(Now.ToOffset(TimeSpan.FromHours(5)))));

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

    // ---------------------------------------------------------------- answers and status (decision 187)

    private static CommentThread Answered(params (int FileIndex, int Parent, bool Locked)[] replies)
    {
        var list = new List<CommentReply>();
        foreach (var (index, parent, locked) in replies)
        {
            list.Add(new CommentReply(AnnotationIds.Next(), CommentContent.Plain($"Antwort {index}"), "Erika", Now) { FileIndex = index, IsReadOnly = locked, InReplyTo = parent < 0 ? null : list[parent].Id });
        }

        return CommentThread.Create(list, CommentStatus.Open, new[] { 90, 91 });
    }

    [Fact]
    public void An_answer_takes_the_answers_to_it_along_unless_one_is_locked()
    {
        var thread = Answered((1, -1, false), (2, 0, false), (3, -1, false), (4, 1, false));
        Assert.Equal(new[] { 3 }, thread.Remove(thread.Replies[0].Id).Replies.Select(r => r.FileIndex));
        Assert.Equal(new[] { 1, 2, 4 }, thread.Remove(thread.Replies[2].Id).Replies.Select(r => r.FileIndex));
        Assert.Same(thread, thread.Remove(999_999));
        var locked = Answered((1, -1, false), (2, 0, true));
        Assert.Same(locked, locked.Remove(locked.Replies[0].Id));
        Assert.Same(locked, locked.Change(locked.Replies[1].Id, CommentContent.Plain("neu"), "Max", Now));
        Assert.Equal(("neu", "Erika"), (locked.Change(locked.Replies[0].Id, CommentContent.Plain("neu"), "Max", Now).Replies[0].Content.Text, locked.Replies[0].Author));
    }

    [Fact]
    public void Everyone_may_answer_and_settle_but_not_change_a_read_only_comment()
    {
        var (locked, foreign) = (Highlight(comment: "x", fileIndex: 0, locked: true), Foreign(1));
        var model = Model(out var page, locked, foreign);
        foreach (var a in new Annotation[] { locked, foreign })
        {
            Assert.True(CommentPolicy.CanAnswer(a));
            var answered = a with { Thread = a.Thread.Add(CommentContent.Plain("Antwort"), " Max ", Now).WithStatus(true, "Max", Now) };
            Assert.False(model.ReplaceAnnotation(page, answered with { Comment = "neu" }, "x"));
            Assert.True(model.ReplaceAnnotation(page, answered, "Antwort hinzugefügt"));
            Assert.Equal(("Max", true), (model.GetAnnotations(page).Find(a.Id)!.Thread.Replies.Single().Author, model.GetAnnotations(page).Find(a.Id)!.Thread.Status.IsResolved));
        }

        var edits = AnnotationEdit.ForSaving(model.GetAnnotations(page));
        Assert.Equal(new[] { (AnnotationEditKind.Update, 0, false, false, true), (AnnotationEditKind.Update, 1, false, false, true) }, edits.Select(e => (e.Kind, e.FileIndex, e.NewColor, e.NewComment, e.NewStatus)));
        model.Undo();
        model.Undo();
        Assert.Empty(AnnotationEdit.ForSaving(model.GetAnnotations(page)));
        Assert.False(CommentPolicy.CanAnswer(Highlight()));
    }

    [Fact]
    public void Saving_names_exactly_what_changed_about_answers()
    {
        var comment = Highlight(comment: "x", fileIndex: 0) with { Thread = Answered((1, -1, false), (2, -1, false), (3, -1, false)) };
        IReadOnlyList<(AnnotationEditKind, int, bool)> Edits(Func<CommentThread, CommentThread> change)
        {
            var model = Model(out var page, comment);
            model.ReplaceAnnotation(page, comment with { Thread = change(comment.Thread) }, "x");
            return AnnotationEdit.ForSaving(model.GetAnnotations(page)).Select(e => (e.Kind, e.FileIndex, e.NewStatus)).ToArray();
        }

        Assert.Equal(new[] { (AnnotationEditKind.UpdateReply, 1, false), (AnnotationEditKind.Remove, 2, false) }, Edits(t => t.Change(t.Replies[0].Id, CommentContent.Plain("neu"), "", Now).Remove(t.Replies[1].Id)));
        Assert.Equal(new[] { (AnnotationEditKind.Update, 0, false) }, Edits(t => t.Add(CommentContent.Plain("neu"), "", Now)));
        Assert.Equal(new[] { (AnnotationEditKind.Update, 0, true) }, Edits(t => t.WithStatus(true, "", Now)));
        Assert.Empty(Edits(t => t.WithStatus(true, "", Now).WithStatus(false, "", Now))); // as the file has it

        // Deleting the comment, or printing it, takes everything along that hangs on it.
        var all = Model(out var first, comment);
        all.RemoveAnnotation(first, comment.Id);
        Assert.Equal(new[] { 0, 1, 2, 3, 90, 91 }, AnnotationEdit.ForSaving(all.GetAnnotations(first)).Select(e => e.FileIndex));
        var printed = AnnotationEdit.ForPrinting(PageAnnotations.Create(new[] { comment }));
        Assert.Equal(new[] { 0, 1, 2, 3, 90, 91, -1 }, printed.Select(e => e.FileIndex));
        Assert.Equal(CommentThread.Empty, printed[^1].Annotation!.Thread);
    }

    [Fact]
    public void Emptying_the_text_keeps_the_answers_deleting_does_not()
    {
        var comment = Highlight(comment: "x") with { Thread = Answered((1, -1, false)) };
        var emptied = CommentPolicy.Clear(comment, Now, withAnswers: false);
        Assert.True(emptied.HasComment && emptied.Comment.Length == 0 && emptied.Thread.Equals(comment.Thread));
        Assert.False(CommentPolicy.Clear(comment, Now, withAnswers: true).HasComment);
        Assert.Equal(CommentThread.Empty, CommentPolicy.Clear(Highlight(comment: "x") with { Thread = CommentThread.Empty.WithStatus(true, "", Now) }, Now, withAnswers: false).Thread);
        Assert.DoesNotContain("Erika", $"{comment.Thread} {comment.Thread.Replies[0]} {comment.Thread.Status}", StringComparison.Ordinal);
    }

    private static void AssertRect(RectD expected, RectD actual)
    {
        Assert.Equal(expected.Left, actual.Left, 6);
        Assert.Equal(expected.Top, actual.Top, 6);
        Assert.Equal(expected.Right, actual.Right, 6);
        Assert.Equal(expected.Bottom, actual.Bottom, 6);
    }
}
