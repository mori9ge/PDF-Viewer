using PdfViewer.Core.Documents;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// The two-level text model of the search (phase J3.2, decision 69): the search text from raw characters equals the one
/// from the full page text, the position map between the normalized text and the page text, the index per source page.
/// </summary>
public class SearchIndexTests
{
    private const char Fi = (char)0xFB01;
    private const char Nbsp = (char)0x00A0;

    // ---------------------------------------------------------------- raw text -> search text, same as via PageText

    public static TheoryData<string> Pages => new()
    {
        "plain",
        "two columns",
        "text columns",
        "watermark",
        "margin text",
        "pseudo bold",
        "ligature and spaces",
        "generated spaces",
        "big title",
    };

    [Theory]
    [MemberData(nameof(Pages))]
    public void Search_text_from_raw_characters_equals_the_one_from_the_page_text(string name)
    {
        var builder = Page(name);
        var viaPageText = SearchablePageText.Build(7, builder.Build());
        var direct = builder.Raw().ToSearchText(7);

        Assert.Equal(viaPageText.Text, direct.Text);
        Assert.Equal(viaPageText.Page, direct.Page);
        for (var i = 0; i < direct.Text.Length; i++)
        {
            Assert.Equal(viaPageText.PositionAt(i), direct.PositionAt(i));
        }

        Assert.Equal(viaPageText.Find("ab", false), direct.Find("ab", false));
    }

    [Fact]
    public void Raw_text_gives_the_same_page_text_as_the_constructor()
    {
        var builder = Page("watermark");
        var direct = builder.Build();
        var viaRaw = builder.Raw().ToPageText();

        Assert.Equal(direct.Text, viaRaw.Text);
        Assert.Equal(direct.ExcludedStart, viaRaw.ExcludedStart);
        Assert.Equal(Enumerable.Range(0, direct.Length).Select(direct.CharAt), Enumerable.Range(0, viaRaw.Length).Select(viaRaw.CharAt));
        Assert.Equal(direct.Lines.Count, viaRaw.Lines.Count);
    }

    [Fact]
    public void Empty_raw_text_has_no_search_text()
    {
        Assert.Equal(string.Empty, RawPageText.Empty(3).ToSearchText(3).Text);
        Assert.False(RawPageText.Empty(3).ToPageText().HasText);
    }

    // ---------------------------------------------------------------- position map

    [Fact]
    public void Both_letters_of_a_ligature_map_to_the_ligature()
    {
        var page = new SyntheticPageBuilder().Line($"{Fi}nden", 50, 50).Build();
        var text = SearchablePageText.Build(0, page);

        Assert.Equal("finden", text.Text);
        Assert.Equal(0, text.PositionAt(0));
        Assert.Equal(0, text.PositionAt(1));
        Assert.Equal(1, text.PositionAt(2));
        Assert.Equal(0, text.CharIndexAt(1, page)); // the ligature character itself
        var hit = Assert.Single(text.Find("fi", matchCase: false));
        Assert.Equal((0, 1), (hit.Start, hit.End)); // the highlight covers the ligature
        Assert.Equal(0, text.IndexOfPosition(0));
        Assert.Equal(2, text.IndexOfPosition(1));
    }

    [Fact]
    public void A_run_of_white_space_is_one_space_mapped_to_its_first_character()
    {
        var page = new SyntheticPageBuilder().Line($"ab \t{Nbsp} cd", 50, 50).Build();
        var text = SearchablePageText.Build(0, page);

        Assert.Equal("ab cd", text.Text);
        Assert.Equal(2, text.PositionAt(2)); // the first of the spaces
        Assert.Equal(6, text.PositionAt(3)); // 'c' after four spaces
        Assert.Equal(3, text.IndexOfPosition(3)); // a caret inside the run lies before 'c' in the normalized text
        Assert.Equal(new SearchHit(0, 1, 7), Assert.Single(text.Find("b c", false)));
    }

    [Fact]
    public void A_line_break_is_a_space_mapped_to_the_end_of_the_line_before()
    {
        var page = SyntheticPage.Build(new[] { "ab", "cd" }, lineBreaks: false);
        var text = SearchablePageText.Build(0, page);

        Assert.Equal("ab cd", text.Text);
        Assert.Equal(1, text.PositionAt(2)); // the inserted space belongs to 'b'
        Assert.Equal(2, text.PositionAt(3));
        Assert.Equal(new SearchHit(0, 1, 3), Assert.Single(text.Find("b c", false))); // across the line break
    }

    [Fact]
    public void Generated_line_break_characters_without_box_become_one_space()
    {
        var page = SyntheticPage.Build(new[] { "ab", "cd" }); // PDFium's "\r\n" between the lines, without boxes
        var text = SearchablePageText.Build(0, page);

        Assert.Equal("ab cd", text.Text);
        Assert.Equal('\r', page.Text[text.CharIndexAt(2, page)]); // the space is the generated '\r' after "ab"
        Assert.False(page.Boxes[text.CharIndexAt(2, page)].HasBox);
        Assert.Equal('c', page.Text[text.CharIndexAt(3, page)]);
    }

    [Fact]
    public void Generated_spaces_between_words_are_searchable_and_map_to_themselves()
    {
        var builder = new SyntheticPageBuilder().Line("ab", 50, 50).Generated(' ').Line("cd", 74, 50);
        var page = builder.Build();
        var text = SearchablePageText.Build(0, page);

        Assert.Equal("ab cd", text.Text);
        Assert.Equal(' ', page.Text[text.CharIndexAt(2, page)]);
        Assert.False(page.Boxes[text.CharIndexAt(2, page)].HasBox);
        Assert.Single(text.Find("b c", false));
    }

    [Fact]
    public void Positions_never_decrease_and_map_back()
    {
        var page = Page("margin text").Build();
        var text = SearchablePageText.Build(0, page);
        for (var i = 1; i < text.Text.Length; i++)
        {
            Assert.True(text.PositionAt(i) >= text.PositionAt(i - 1));
        }

        for (var i = 0; i < text.Text.Length; i++)
        {
            Assert.True(text.IndexOfPosition(text.PositionAt(i)) <= i);
        }

        Assert.Equal(text.Text.Length, text.IndexOfPosition(int.MaxValue));
    }

    [Fact]
    public void ForPage_shares_the_content_and_changes_the_page_of_the_hits()
    {
        var text = SearchablePageText.Build(3, SyntheticPage.Build(new[] { "Nadel im Heu" }));
        var moved = text.ForPage(9);

        Assert.Same(text.Text, moved.Text);
        Assert.Same(text.FoldedText, moved.FoldedText);
        Assert.Equal(9, Assert.Single(moved.Find("nadel", false)).Page);
        Assert.Same(text, text.ForPage(3));
    }

    // ---------------------------------------------------------------- index per source page

    [Fact]
    public void Index_is_keyed_by_source_page_without_rotation()
    {
        var index = new SearchIndex();
        var page = new PageRef(5, 2);
        index.Add(page with { Rotation = 90 }, Text("Nadel", 17));

        Assert.True(index.Contains(page));
        Assert.True(index.TryGet(page with { Rotation = 270 }, out var text));
        Assert.Equal(2, text.Page); // stored with the source page index, not a displayed one
        Assert.False(index.Contains(new PageRef(6, 2)));
        Assert.False(index.Add(page, Text("anders", 0))); // a source page's text never changes
        Assert.Equal("Nadel", index.TryGet(page, out var kept) ? kept.Text : null);
    }

    [Fact]
    public void Remove_source_alias_and_clear()
    {
        var index = new SearchIndex();
        index.Add(new PageRef(1, 0), Text("a", 0));
        index.Add(new PageRef(1, 1), Text("b", 1));
        index.Add(new PageRef(2, 0), Text("c", 0));

        Assert.True(index.Alias(new PageRef(1, 1), new PageRef(3, 1)));
        Assert.False(index.Alias(new PageRef(9, 9), new PageRef(3, 2)));
        Assert.Equal(2, index.RemoveSource(1));
        Assert.Equal(2, index.Count);
        Assert.True(index.TryGet(new PageRef(3, 1), out var aliased));
        Assert.Equal("b", aliased.Text);
        Assert.True(index.EstimatedBytes > 0);

        index.Clear();
        Assert.Equal(0, index.Count);
    }

    [Fact]
    public async Task Waiting_for_a_change_completes_when_a_page_is_added()
    {
        var index = new SearchIndex();
        var version = index.Version;
        var wait = index.WaitForChangeAsync(version, CancellationToken.None);
        Assert.False(wait.IsCompleted);

        index.Add(new PageRef(1, 0), Text("x", 0));

        await wait.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(index.WaitForChangeAsync(version, CancellationToken.None).IsCompleted);
    }

    [Fact]
    public void Index_source_maps_displayed_pages_to_source_pages()
    {
        var index = new SearchIndex();
        index.Add(new PageRef(1, 0), Text("erste Nadel", 0));
        index.Add(new PageRef(1, 1), Text("zweite", 1));

        // Displayed: source page 1 rotated, then source page 0, then page 0 again (inserted twice), then a missing one.
        var pages = new[] { new PageRef(1, 1, 90), new PageRef(1, 0), new PageRef(1, 0), new PageRef(1, 2) };
        var source = new IndexSearchSource(pages, index);

        Assert.Equal(4, source.PageCount);
        Assert.Equal(3, source.IndexedCount);
        Assert.True(source.TryGetIndexed(0, out var first));
        Assert.Equal("zweite", first.Text);
        Assert.True(source.TryGetIndexed(2, out var third));
        Assert.Equal(2, Assert.Single(third.Find("nadel", false)).Page);
        Assert.False(source.TryGetIndexed(3, out _));
        Assert.False(source.TryGetIndexed(9, out _));
    }

    [Fact]
    public async Task Index_source_waits_for_a_missing_page_and_asks_for_it()
    {
        var index = new SearchIndex();
        var requested = new List<int>();
        var source = new IndexSearchSource(new[] { new PageRef(1, 0), new PageRef(1, 1) }, index, requested.Add);

        var get = source.GetPageAsync(1, CancellationToken.None);
        Assert.False(get.IsCompleted);
        Assert.Equal(new[] { 1 }, requested);

        index.Add(new PageRef(1, 1), Text("da", 1));

        var text = await get.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("da", text.Text);
        Assert.Equal(1, text.Page);
    }

    internal static SearchablePageText Text(string text, int page) => SearchablePageText.Build(page, SyntheticPage.Build(new[] { text }));

    private static SyntheticPageBuilder Page(string name)
    {
        var b = new SyntheticPageBuilder();
        switch (name)
        {
            case "plain":
                b.Line("Erste Zeile mit ab", 50, 50).Break().Line("zweite Zeile ab", 50, 66).Break().Line("dritte", 50, 82);
                break;
            case "two columns":
                for (var i = 0; i < 6; i++)
                {
                    b.Line($"links {i} ab", 50, 50 + (i * 16)).Break();
                }

                for (var i = 0; i < 6; i++)
                {
                    b.Line($"rechts {i} ab", 320, 50 + (i * 16)).Break();
                }

                break;
            case "text columns":
                return ColumnPage.Build();
            case "watermark":
                for (var i = 0; i < 8; i++)
                {
                    b.Line($"Zeile {i} mit Text ab", 50, 50 + (i * 16)).Break();
                    if (i == 3)
                    {
                        b.Diagonal("VERTRAULICH", 100, 400, 80);
                    }
                }

                break;
            case "margin text":
                for (var i = 0; i < 8; i++)
                {
                    b.Line($"Zeile {i} ab", 50, 50 + (i * 16)).Break();
                }

                b.Vertical("Randnotiz ab", 560, 400, 270);
                break;
            case "pseudo bold":
                for (var i = 0; i < 6; i++)
                {
                    b.Line($"normal {i} ab", 50, 50 + (i * 16)).Break();
                }

                b.Line("Fett ab", 50, 200).Line("Fett ab", 50.3, 200);
                break;
            case "ligature and spaces":
                b.Line($"{Fi}nden  ab{Nbsp}cd", 50, 50).Break().Line("weiter​ab", 50, 66);
                break;
            case "generated spaces":
                b.Line("ab", 50, 50).Generated(' ').Line("cd", 74, 50).Break().Line("ef", 50, 66);
                break;
            case "big title":
                b.Line("Titel", 50, 20, 60);
                for (var i = 0; i < 8; i++)
                {
                    b.Line($"Text {i} ab", 50, 120 + (i * 16)).Break();
                }

                break;
        }

        return b;
    }
}
