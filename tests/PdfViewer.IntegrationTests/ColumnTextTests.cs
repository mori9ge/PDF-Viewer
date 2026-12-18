using PdfViewer.Core;
using PdfViewer.Core.Search;
using PdfViewer.Core.Text;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Column detection (decision 102) on a real PDFium text layer: a table of five narrow text columns (<see cref="ColumnPdf"/>)
/// is copied column by column, a drag from column 1 into column 2 stays in these two columns, and the search text from
/// the raw characters still equals the one from the page text.
/// </summary>
public class ColumnTextTests
{
    private static readonly string[] OtherColumnWords = { "Raub", "Anstifter", "Gehilfe", "Dietrich", "Mittaeter", "Hinweis", "Tabelle" };

    private static PageText Text(int rotation = 0)
    {
        using var document = PdfiumDocument.Open(ColumnPdf.Create());
        return document.GetPageText(0, rotation, CancellationToken.None);
    }

    /// <summary>Heads and paragraphs of all columns one after the other, then the footer.</summary>
    private static string ColumnsAndFooter => string.Join(
        Environment.NewLine,
        Enumerable.Range(0, ColumnPdf.Heads.Length).SelectMany(c => ColumnPdf.Paragraphs[c].Prepend(ColumnPdf.Heads[c])).Append(ColumnPdf.Footer));

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void The_page_is_copied_column_by_column(int rotation)
    {
        var text = Text(rotation);
        var copied = text.GetText(0, text.ExcludedStart);

        Assert.StartsWith(ColumnPdf.Heading + Environment.NewLine + "Die Tabelle", copied, StringComparison.Ordinal);
        Assert.EndsWith(ColumnsAndFooter, copied, StringComparison.Ordinal);
    }

    [Fact]
    public void A_drag_from_column_one_into_column_two_selects_only_these_columns()
    {
        var text = Text();
        var col1 = text.Lines.Where(l => l.Bounds.Left < ColumnPdf.ColumnRight(0) && l.Bounds.Top > 842 - 722).ToList();
        var col2 = text.Lines.Where(l => l.Bounds.Left >= ColumnPdf.ColumnLeft(1) - 1 && l.Bounds.Right <= ColumnPdf.ColumnRight(1) + 1 && l.Bounds.Top > 842 - 722).ToList();
        var from = col1[2].Bounds;
        var to = col2[1].Bounds;

        var anchor = text.HitTest(new PointD(from.Left + 1, from.Top + (from.Height / 2)))!.Value;
        var focus = text.HitTest(new PointD(to.Right - 1, to.Top + (to.Height / 2)))!.Value;
        var selected = text.GetText(anchor.Caret, focus.Caret);

        Assert.StartsWith(text.GetText(col1[2].Start, col1[2].End), selected, StringComparison.Ordinal);
        Assert.Contains(ColumnPdf.Paragraphs[0][1], selected, StringComparison.Ordinal);
        var col2Lines = ColumnPdf.Wrap(ColumnPdf.Paragraphs[1][0], ColumnPdf.Width);
        Assert.EndsWith(col2Lines[0] + " " + col2Lines[1], selected, StringComparison.Ordinal);
        Assert.All(OtherColumnWords, w => Assert.DoesNotContain(w, selected, StringComparison.Ordinal));
        Assert.All(text.GetRangeRects(anchor.Caret, focus.Caret), r => Assert.True(r.Right <= ColumnPdf.ColumnRight(1) + 2, $"{r} reaches beyond column 2"));
    }

    [Fact]
    public void Search_text_from_raw_characters_equals_the_one_from_the_page_text()
    {
        using var document = PdfiumDocument.Open(ColumnPdf.Create());
        var raw = document.GetRawPageText(0, 0, CancellationToken.None);
        var viaPage = SearchablePageText.Build(0, raw.ToPageText());
        var direct = raw.ToSearchText(0);

        Assert.Equal(viaPage.Text, direct.Text);
        Assert.Contains("Schwester verabreicht dem Patienten die Spritze", direct.Text, StringComparison.Ordinal);
    }
}
