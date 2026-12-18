using PdfViewer.Core;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

public class SelectionTests
{
    private static readonly string NL = Environment.NewLine;
    private static readonly string[] Lines = { "The quick brown fox", "jumps over the", "lazy dog." };

    private static Dictionary<int, PageText> Document(int pages) =>
        Enumerable.Range(0, pages).ToDictionary(
            p => p,
            p => SyntheticPage.Build(new[] { $"Page {p} first", $"Page {p} second" }, page: p));

    private static TextPosition Caret(PageText text, int line, int col, double fraction = 0.1) =>
        new(text.PageIndex, text.HitTest(SyntheticPage.CharCenter(line, col, fraction: fraction))!.Value.Caret);

    [Fact]
    public void Selection_within_one_line()
    {
        var text = SyntheticPage.Build(Lines);
        var model = new SelectionModel();

        model.Start(Caret(text, 0, 4));
        model.ExtendTo(Caret(text, 0, 9));

        Assert.Equal("quick", SelectionText.Build(model, _ => text));
        var rect = Assert.Single(model.GetPageRects(text.PageIndex, text));
        Assert.Equal(SyntheticPage.X0 + (4 * 6), rect.Left, 3);
        Assert.Equal(5 * 6, rect.Width, 3);
    }

    [Fact]
    public void Selection_across_lines_gives_one_merged_rect_per_line()
    {
        var text = SyntheticPage.Build(Lines);
        var model = new SelectionModel();

        model.Start(Caret(text, 0, 16));
        model.ExtendTo(Caret(text, 2, 4));

        Assert.Equal("fox jumps over the" + NL + "lazy", SelectionText.Build(model, _ => text)); // "lazy" would have fit: intended break
        var rects = model.GetPageRects(text.PageIndex, text);
        Assert.Equal(3, rects.Count);
        Assert.Equal(14 * 6, rects[1].Width, 3); // the full middle line, merged
    }

    [Fact]
    public void Dragging_backwards_selects_the_same_text()
    {
        var text = SyntheticPage.Build(Lines);
        var forward = new SelectionModel();
        var backward = new SelectionModel();

        forward.Start(Caret(text, 0, 4));
        forward.ExtendTo(Caret(text, 1, 5));
        backward.Start(Caret(text, 1, 5));
        backward.ExtendTo(Caret(text, 0, 4));

        Assert.Equal(forward.Range, backward.Range);
        Assert.Equal(SelectionText.Build(forward, _ => text), SelectionText.Build(backward, _ => text));
    }

    [Fact]
    public async Task Selection_across_pages_loads_missing_pages()
    {
        var doc = Document(4);
        var loaded = new List<int>();
        var model = new SelectionModel();

        model.Start(Caret(doc[1], 1, 5));
        model.ExtendTo(Caret(doc[3], 0, 4));

        var text = await SelectionText.BuildAsync(model, async (p, _) =>
        {
            await Task.Yield();
            loaded.Add(p);
            return doc[p];
        });

        Assert.Equal(new[] { 1, 2, 3 }, loaded);
        Assert.Equal("1 second" + NL + "Page 2 first Page 2 second" + NL + "Page", text);
        Assert.True(model.IntersectsPage(2));
        Assert.False(model.IntersectsPage(0));
        Assert.Equal(2, model.GetPageRects(doc[2].PageIndex, doc[2]).Count);
    }

    [Fact]
    public void Backwards_selection_across_pages()
    {
        var doc = Document(3);
        var model = new SelectionModel();

        model.Start(Caret(doc[2], 0, 4));
        model.ExtendTo(Caret(doc[1], 1, 0));

        Assert.Equal(1, model.Range!.Value.Start.Page);
        Assert.Equal("Page 1 second" + NL + "Page", SelectionText.Build(model, p => doc[p]));
    }

    [Fact]
    public void Word_and_line_selection()
    {
        var text = SyntheticPage.Build(Lines);
        var model = new SelectionModel();
        var pos = text.ReadingPositionOf(text.Text.IndexOf("brown", StringComparison.Ordinal) + 1);

        model.SelectWord(text.PageIndex, text, pos);
        Assert.Equal("brown", SelectionText.Build(model, _ => text));

        model.SelectLine(text.PageIndex, text, pos);
        Assert.Equal("The quick brown fox", SelectionText.Build(model, _ => text));
    }

    [Fact]
    public void Select_all_covers_every_page_without_loading_first()
    {
        var doc = Document(3);
        var model = new SelectionModel();

        model.SelectAll(3);

        Assert.Equal(new TextPosition(0, 0), model.Range!.Value.Start);
        Assert.Equal((0, doc[2].Length), model.GetPageRange(2, doc[2]));
        var all = SelectionText.Build(model, p => doc[p]);
        Assert.StartsWith("Page 0 first", all, StringComparison.Ordinal);
        Assert.EndsWith("Page 2 second", all, StringComparison.Ordinal);
    }

    [Fact]
    public void Clear_and_empty_selection()
    {
        var text = SyntheticPage.Build(Lines);
        var model = new SelectionModel();
        var changes = 0;
        model.Changed += (_, _) => changes++;

        model.Start(Caret(text, 0, 2));
        Assert.True(model.IsEmpty); // a click alone selects nothing
        Assert.Empty(model.GetPageRects(text.PageIndex, text));

        model.ExtendTo(Caret(text, 0, 5));
        Assert.False(model.IsEmpty);

        model.Clear();
        Assert.True(model.IsEmpty);
        Assert.Null(model.Anchor);
        Assert.Equal(3, changes);
        Assert.Equal(string.Empty, SelectionText.Build(model, _ => text));
    }

    [Fact]
    public void Version_changes_only_on_real_changes()
    {
        var model = new SelectionModel();
        model.Start(new TextPosition(0, 1));
        var v = model.Version;

        model.ExtendTo(new TextPosition(0, 1));
        Assert.Equal(v, model.Version);

        model.ExtendTo(new TextPosition(0, 2));
        Assert.Equal(v + 1, model.Version);
    }

    [Fact]
    public void Pages_without_text_are_skipped_when_copying()
    {
        var doc = Document(3);
        doc[1] = PageText.Empty(1);
        var model = new SelectionModel();

        model.SelectAll(3);

        Assert.Equal("Page 0 first Page 0 second" + NL + "Page 2 first Page 2 second", SelectionText.Build(model, p => doc[p]));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(270)]
    public void Selection_rects_on_rotated_pages_are_merged_per_line(int rotation)
    {
        var text = SyntheticPage.Build(Lines, rotation);
        var model = new SelectionModel();

        model.Start(new TextPosition(0, text.Lines[0].Start));
        model.ExtendTo(new TextPosition(0, text.Lines[1].End));

        var rects = model.GetPageRects(text.PageIndex, text);
        Assert.Equal(2, rects.Count);
        Assert.All(rects, r => Assert.True(r.Height > r.Width)); // vertical text => tall rects
        Assert.Equal("The quick brown fox jumps over the", SelectionText.Build(model, _ => text));
    }
}
