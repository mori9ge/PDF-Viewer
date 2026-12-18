using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

public class TextSearchTests
{
    private static readonly string[] Lines = { "The quick brown fox", "jumps over the lazy", "dog. The end" };

    [Fact]
    public void Finds_all_occurrences_case_insensitive()
    {
        var text = SyntheticPage.Build(Lines);

        var hits = TextSearch.FindInPage(0, text, "the");

        Assert.Equal(3, hits.Count);
        Assert.All(hits, h => Assert.Equal("the", text.GetText(h.Start, h.End), StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Phrase_wrapping_across_lines_is_found()
    {
        var text = SyntheticPage.Build(Lines);

        var hit = Assert.Single(TextSearch.FindInPage(0, text, "lazy   dog"));

        Assert.Equal("lazy dog", text.GetText(hit.Start, hit.End)); // lines of one paragraph join with a space
        Assert.Equal(2, text.GetRangeRects(hit.Start, hit.End).Count); // one rect per line, like selection
    }

    [Fact]
    public void Hit_rects_cover_the_word()
    {
        var text = SyntheticPage.Build(Lines);

        var hit = Assert.Single(TextSearch.FindInPage(0, text, "brown"));
        var rect = Assert.Single(text.GetRangeRects(hit.Start, hit.End));

        Assert.Equal(SyntheticPage.X0 + (10 * 6), rect.Left, 3);
        Assert.Equal(5 * 6, rect.Width, 3);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    public void Works_on_rotated_pages(int rotation)
    {
        var text = SyntheticPage.Build(Lines, rotation);

        var hit = Assert.Single(TextSearch.FindInPage(0, text, "over"));

        Assert.Equal("over", text.GetText(hit.Start, hit.End));
    }

    [Fact]
    public void Empty_query_or_page_without_text_finds_nothing()
    {
        Assert.Empty(TextSearch.FindInPage(0, SyntheticPage.Build(Lines), "   "));
        Assert.Empty(TextSearch.FindInPage(0, PageText.Empty(0), "the"));
        Assert.Empty(TextSearch.FindInPage(0, SyntheticPage.Build(Lines), "cat"));
    }

    [Fact]
    public async Task Document_search_reports_every_page_in_order()
    {
        var pages = Enumerable.Range(0, 5).Select(p => SyntheticPage.Build(new[] { $"page {p} needle", "needle again" }, page: p)).ToArray();
        var searched = new List<int>();
        var hits = new List<SearchHit>();

        await TextSearch.SearchDocumentAsync(
            "needle",
            pages.Length,
            (p, _) => Task.FromResult(pages[p]),
            (p, h) =>
            {
                searched.Add(p);
                hits.AddRange(h);
            },
            CancellationToken.None);

        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, searched);
        Assert.Equal(10, hits.Count);
        Assert.Equal(hits.OrderBy(h => h.Page).ThenBy(h => h.Start), hits);
    }

    [Fact]
    public async Task Document_search_can_be_canceled()
    {
        using var cts = new CancellationTokenSource();
        var searched = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TextSearch.SearchDocumentAsync(
            "x",
            100,
            async (p, ct) =>
            {
                await Task.Yield();
                return SyntheticPage.Build(new[] { "x" }, page: p);
            },
            (p, _) =>
            {
                if (++searched == 3)
                {
                    cts.Cancel();
                }
            },
            cts.Token));

        Assert.Equal(3, searched);
    }
}
