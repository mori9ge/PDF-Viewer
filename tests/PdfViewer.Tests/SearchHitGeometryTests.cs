using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;

namespace PdfViewer.Tests;

/// <summary>
/// L3: a hit and its rectangle start at the first letter of the word, wherever the word stands. Checked on both paths
/// the app uses: the search index (<see cref="RawPageText.ToSearchText"/>) and the page text of the view
/// (<see cref="SearchablePageText.Build(int, PageText)"/>), with the rectangles from <see cref="PageText.GetRangeRects"/>
/// like the drawing. The left edge of the hit is the left edge of its first letter and never left of the right edge of
/// the letter before it.
/// </summary>
public class SearchHitGeometryTests
{
    public static TheoryData<string[], string, string> Cases => new()
    {
        { new[] { "Suchwort am Anfang der Zeile" }, "Suchwort", "line start" },
        { new[] { "Das ist ein Suchwort mitten in der Zeile" }, "Suchwort", "middle of the line" },
        { new[] { "Am Ende der Zeile steht Suchwort" }, "Suchwort", "line end" },
        { new[] { "Ende eines Satzes.Suchwort folgt" }, "Suchwort", "after a full stop without space" },
        { new[] { "Komma, Suchwort und (Suchwort)" }, "Suchwort", "after comma and bracket" },
        { new[] { "viele     Suchwort Leerzeichen" }, "Suchwort", "after several spaces" },
        { new[] { "Gruesse aus der Stadt mit", "Suchwort auf der zweiten Zeile" }, "mit Suchwort", "across a line break" },
        { new[] { "Grüße über Äpfel und Öfen" }, "über", "umlaut, middle of the line" },
        { new[] { "Grüße über Äpfel und Öfen" }, "ÄPFEL", "umlaut, case folded" },
        { new[] { "Straße und Maß" }, "Maß", "sharp s" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_hit_starts_at_the_first_letter_of_the_word(string[] lines, string query, string what)
    {
        foreach (var spacesHaveBoxes in new[] { true, false })
        {
            var text = SyntheticPage.Build(lines, spacesHaveBoxes: spacesHaveBoxes);
            var normalized = SearchNormalizer.NormalizeQuery(query, matchCase: false);
            var viewHits = SearchablePageText.Build(0, text).Find(normalized, matchCase: false);
            var indexHits = new RawPageText(0, text.Text, text.Boxes, text.Metrics, false).ToSearchText(0).Find(normalized, matchCase: false);

            Assert.NotEmpty(viewHits);
            Assert.Equal(viewHits, indexHits); // one mapping for the index and the view (J3)
            foreach (var hit in viewHits)
            {
                var first = text.CharAt(hit.Start);
                Assert.True(char.ToLowerInvariant(text.Text[first]) == char.ToLowerInvariant(query[0]), $"{what}: hit starts at '{text.Text[first]}'");
                var found = text.GetText(hit.Start, hit.End).Replace("\r\n", " ", StringComparison.Ordinal);
                Assert.Equal(query, found, StringComparer.OrdinalIgnoreCase);

                var rects = text.GetRangeRects(hit.Start, hit.End);
                Assert.Equal(text.Boxes[first].ToRect().Left, rects[0].Left, 9);
                if (Previous(text, hit.Start) is { } before && Math.Abs(before.Top - rects[0].Top) < 0.5)
                {
                    Assert.True(rects[0].Left >= before.Right - 1e-9, $"{what}: the hit reaches over the letter before ({rects[0].Left} < {before.Right})");
                }
            }
        }
    }

    [Fact]
    public void A_hit_across_a_line_break_has_one_rectangle_per_line_starting_at_its_letters()
    {
        var text = SyntheticPage.Build(new[] { "erste Zeile endet mit", "Suchwort am Anfang" });

        var hit = Assert.Single(SearchablePageText.Build(0, text).Find("mit suchwort", matchCase: false));
        var rects = text.GetRangeRects(hit.Start, hit.End);

        Assert.Equal(2, rects.Count);
        Assert.Equal(SyntheticPage.X0 + (18 * SyntheticPage.CharWidth), rects[0].Left, 9); // "mit" after 18 characters
        Assert.Equal(SyntheticPage.X0, rects[1].Left, 9);
        Assert.Equal(8 * SyntheticPage.CharWidth, rects[1].Width, 9);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void On_rotated_pages_the_hit_covers_exactly_its_letters(int rotation)
    {
        var text = SyntheticPage.Build(new[] { "Das ist ein Suchwort mitten in der Zeile" }, rotation);

        var hit = Assert.Single(SearchablePageText.Build(0, text).Find("suchwort", matchCase: false));
        var rect = Assert.Single(text.GetRangeRects(hit.Start, hit.End));
        var letters = Enumerable.Range(hit.Start, hit.End - hit.Start).Select(p => text.Boxes[text.CharAt(p)].ToRect()).ToList();
        var union = letters.Aggregate((a, b) => RectD.FromLtrb(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));

        Assert.Equal(union.Left, rect.Left, 9);
        Assert.Equal(union.Top, rect.Top, 9);
        Assert.Equal(union.Right, rect.Right, 9);
        Assert.Equal(union.Bottom, rect.Bottom, 9);
    }

    private static RectD? Previous(PageText text, int position)
    {
        for (var p = position - 1; p >= 0; p--)
        {
            var i = text.CharAt(p);
            if (text.Boxes[i].HasBox && !char.IsWhiteSpace(text.Text[i]))
            {
                return text.Boxes[i].ToRect();
            }
        }

        return null;
    }
}
