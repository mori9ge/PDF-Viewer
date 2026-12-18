using PdfViewer.Core.Search;

namespace PdfViewer.Tests;

public class SearchNormalizerTests
{
    private const char Fi = (char)0xFB01;
    private const char Fl = (char)0xFB02;
    private const char Ffi = (char)0xFB03;
    private const char Nbsp = (char)0x00A0;
    private const char NarrowNbsp = (char)0x202F;
    private const char ZeroWidthSpace = (char)0x200B;
    private const char SoftHyphen = (char)0x00AD;

    // ---------------------------------------------------------------- query

    [Fact]
    public void Query_is_folded_unless_the_case_is_matched()
    {
        Assert.Equal("haus am see", SearchNormalizer.NormalizeQuery("Haus am SEE", matchCase: false));
        Assert.Equal("Haus am SEE", SearchNormalizer.NormalizeQuery("Haus am SEE", matchCase: true));
        Assert.Equal("straße", SearchNormalizer.NormalizeQuery("STRAßE", matchCase: false));
    }

    [Fact]
    public void White_space_runs_line_breaks_and_protected_spaces_become_one_space()
    {
        var query = $"  Haus\t\t am{Nbsp}{Nbsp}See\r\nweg{NarrowNbsp}x  ";

        Assert.Equal("haus am see weg x", SearchNormalizer.NormalizeQuery(query, matchCase: false));
    }

    [Fact]
    public void Ligatures_are_expanded()
    {
        Assert.Equal("finden flach effizient", SearchNormalizer.NormalizeQuery($"{Fi}nden {Fl}ach e{Ffi}zient", matchCase: false));
    }

    [Fact]
    public void Invisible_characters_are_dropped_and_soft_hyphens_read_as_hyphen()
    {
        Assert.Equal("abc", SearchNormalizer.NormalizeQuery($"a{ZeroWidthSpace}bc", matchCase: true));
        Assert.Equal("ab-c", SearchNormalizer.NormalizeQuery($"ab{SoftHyphen}c", matchCase: true));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Empty_query_stays_empty(string? query)
    {
        Assert.Equal(string.Empty, SearchNormalizer.NormalizeQuery(query, matchCase: false));
    }

    // ---------------------------------------------------------------- page text

    [Fact]
    public void Ligature_in_the_text_is_found_by_its_letters_and_highlights_the_ligature()
    {
        var text = SyntheticPage.Build(new[] { $"Wir {Fi}nden es" });
        var page = SearchablePageText.Build(0, text);

        var hit = Assert.Single(page.Find("finden", matchCase: false));

        Assert.Equal($"{Fi}nden", text.GetText(hit.Start, hit.End));
        Assert.Single(page.Find("fi", matchCase: false)); // half a ligature still maps to the whole glyph
    }

    [Fact]
    public void Letters_in_the_query_find_nothing_else_than_the_ligature_text()
    {
        var page = SearchablePageText.Build(0, SyntheticPage.Build(new[] { "Wir finden es" }));

        Assert.Single(page.Find(SearchNormalizer.NormalizeQuery($"{Fi}nden", matchCase: false), matchCase: false));
    }

    [Fact]
    public void Protected_and_multiple_spaces_in_the_text_match_one_space()
    {
        var text = SyntheticPage.Build(new[] { $"Paragraf{Nbsp}263   Absatz 1" });
        var page = SearchablePageText.Build(0, text);

        var hit = Assert.Single(page.Find(SearchNormalizer.NormalizeQuery("paragraf 263 absatz", matchCase: false), matchCase: false));

        Assert.Equal($"Paragraf{Nbsp}263   Absatz", text.GetText(hit.Start, hit.End));
    }

    [Fact]
    public void Phrase_across_a_line_break_is_found_with_one_rectangle_per_line()
    {
        var text = SyntheticPage.Build(new[] { "Der Haus", "meister kommt" });
        var page = SearchablePageText.Build(0, text);

        var hit = Assert.Single(page.Find(SearchNormalizer.NormalizeQuery("haus  meister", matchCase: false), matchCase: false));

        Assert.Equal(2, text.GetRangeRects(hit.Start, hit.End).Count);
    }

    [Fact]
    public void Case_option_is_respected()
    {
        var page = SearchablePageText.Build(0, SyntheticPage.Build(new[] { "Haus haus HAUS" }));

        Assert.Equal(3, page.Find("haus", matchCase: false).Count);
        Assert.Single(page.Find("Haus", matchCase: true));
        Assert.Empty(page.Find("hAUS", matchCase: true));
    }

    [Fact]
    public void Hits_do_not_overlap_and_respect_the_limit()
    {
        var page = SearchablePageText.Build(0, SyntheticPage.Build(new[] { "aaaaaa" }));

        Assert.Equal(3, page.Find("aa", matchCase: true).Count);
        Assert.Equal(2, page.Find("aa", matchCase: true, maxHits: 2).Count);
    }
}
