using PdfViewer.App.Theme;
using PdfViewer.Core;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// L1–L3 against real PDFium: the hit of a word starts at its first letter on the index path (raw characters, J3) and on
/// the view path (page text) alike, for words at the start, in the middle and at the end of a line, after punctuation,
/// after several spaces, separated only by positioning (PDFium's generated spaces), across a line break and with
/// umlauts (WinAnsi). The multiplied mark on a real rendered tile keeps black text black and leaves the letter before the
/// word pixel for pixel unchanged.
/// </summary>
public class SearchHitPdfTests
{
    // ü = \374, ß = \337, Ä = \304, Ö = \326 (WinAnsi, octal escapes keep the file ASCII).
    private static readonly string Content = string.Join("\n", new[]
    {
        "BT /F1 12 Tf 72 780 Td (Suchwort am Anfang der Zeile) Tj ET",
        "BT /F1 12 Tf 72 760 Td (Das ist ein Suchwort mitten in der Zeile) Tj ET",
        "BT /F1 12 Tf 72 740 Td (Am Ende der Zeile steht Suchwort) Tj ET",
        "BT /F1 12 Tf 72 720 Td (Satzende.Suchwort folgt, \\(Suchwort\\)) Tj ET",
        "BT /F1 12 Tf 72 700 Td (viele     Suchwort Leerzeichen) Tj ET",
        "BT /F1 12 Tf 72 680 Td (Gr\\374\\337e \\374ber \\304pfel und \\326fen) Tj ET",
        "BT /F1 12 Tf 72 660 Td (Ein Absatz endet mit) Tj ET",
        "BT /F1 12 Tf 72 646 Td (Suchwort auf Zeile zwei) Tj ET",
        "BT /F1 12 Tf 72 620 Td [(nur)-400(Abstand)-400(Suchwort)-400(dazwischen)] TJ ET",
    });

    public static TheoryData<string, int> Queries => new()
    {
        { "Suchwort", 8 },
        { "über", 1 },
        { "ÄPFEL", 1 },
        { "Öfen", 1 },
        { "mit Suchwort", 1 },
        { "Abstand Suchwort", 1 },
    };

    [Theory]
    [MemberData(nameof(Queries))]
    public void Index_and_view_hits_start_at_the_first_letter(string query, int expectedHits)
    {
        using var document = PdfiumDocument.Open(TestPdfWriter.SimpleDocument(Content));
        var view = document.GetPageText(0, CancellationToken.None);
        var normalized = SearchNormalizer.NormalizeQuery(query, matchCase: false);
        var viewHits = SearchablePageText.Build(0, view).Find(normalized, matchCase: false);
        var indexHits = document.GetRawPageText(0, 0, CancellationToken.None, keepPageOpen: false).ToSearchText(0).Find(normalized, matchCase: false);

        Assert.Equal(expectedHits, viewHits.Count);
        Assert.Equal(viewHits, indexHits);
        foreach (var hit in viewHits)
        {
            var first = view.CharAt(hit.Start);
            Assert.Equal(char.ToLowerInvariant(query[0]), char.ToLowerInvariant(view.Text[first]));
            var rects = view.GetRangeRects(hit.Start, hit.End);
            Assert.Equal(view.Boxes[first].ToRect().Left, rects[0].Left, 6);
            if (PreviousLetter(view, hit.Start) is { } before && Math.Abs(before.Top - rects[0].Top) < 1)
            {
                Assert.True(rects[0].Left >= before.Right - 0.01, $"\"{query}\": hit starts at {rects[0].Left:F2}, the letter before ends at {before.Right:F2}");
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_mark_on_a_rendered_tile_keeps_text_black_and_the_letter_before_untouched(bool current)
    {
        using var document = PdfiumDocument.Open(TestPdfWriter.SimpleDocument(Content));
        var text = document.GetPageText(0, CancellationToken.None);
        var hit = SearchablePageText.Build(0, text).Find("suchwort", matchCase: false)[1]; // "ein Suchwort mitten"
        var rect = Assert.Single(text.GetRangeRects(hit.Start, hit.End));
        var before = PreviousLetter(text, hit.Start)!.Value; // the "n" of "ein"

        // The whole page as one tile at 2.5 pixels per point (e.g. 200 % at 125 % DPI).
        const double scale = 2.5;
        var size = document.GetPageSize(0);
        using var tile = document.RenderTile(0, new RectD(0, 0, size.Width, size.Height), (int)Math.Round(size.Width * scale), (int)Math.Round(size.Height * scale), CancellationToken.None);
        var tileView = new RectD(0, 0, size.Width, size.Height);
        var patch = SearchHighlight.GetPatch(tileView, tile.Width, tile.Height, rect)!.Value;
        var original = Copy(tile, patch);
        var marked = (byte[])original.Clone();

        SearchHighlight.Apply(marked, patch.Width * 4, patch, current ? DesignTokens.SearchCurrentHit : DesignTokens.SearchHit);

        // Black text stays black (the darkest pixel of the word is as dark as before).
        Assert.Equal(Darkest(original, patch, patch.Hit), Darkest(marked, patch, patch.Hit));
        Assert.True(Darkest(original, patch, patch.Hit) < 40, "the word is drawn in black");

        // White paper inside takes the marker color.
        var color = current ? DesignTokens.SearchCurrentHit : DesignTokens.SearchHit;
        Assert.Contains((color.B, color.G, color.R), Pixels(marked, patch, patch.Hit));

        // Everything left of the first pixel the hit touches (where the letter before ends) is unchanged.
        var firstTouched = (int)Math.Floor(patch.Hit.Left);
        for (var y = 0; y < patch.Height; y++)
        {
            for (var x = 0; x < firstTouched; x++)
            {
                var i = ((y * patch.Width) + x) * 4;
                Assert.Equal(original[i], marked[i]);
            }
        }

        // And the letter before lies left of the hit in the tile.
        Assert.True((before.Right * scale) - (patch.X + patch.Hit.Left) <= 0.01);
    }

    private static RectD? PreviousLetter(PageText text, int position)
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

    private static byte[] Copy(PixelBuffer tile, TilePatch patch)
    {
        var result = new byte[patch.Width * patch.Height * 4];
        for (var y = 0; y < patch.Height; y++)
        {
            Buffer.BlockCopy(tile.Pixels, ((patch.Y + y) * tile.Stride) + (patch.X * 4), result, y * patch.Width * 4, patch.Width * 4);
        }

        return result;
    }

    private static IEnumerable<(byte B, byte G, byte R)> Pixels(byte[] pixels, TilePatch patch, RectD area)
    {
        for (var y = (int)Math.Ceiling(area.Top); y < (int)Math.Floor(area.Bottom); y++)
        {
            for (var x = (int)Math.Ceiling(area.Left); x < (int)Math.Floor(area.Right); x++)
            {
                var i = ((y * patch.Width) + x) * 4;
                yield return (pixels[i], pixels[i + 1], pixels[i + 2]);
            }
        }
    }

    private static int Darkest(byte[] pixels, TilePatch patch, RectD area) =>
        Pixels(pixels, patch, area).Min(p => Math.Max(p.R, Math.Max(p.G, p.B)));
}
