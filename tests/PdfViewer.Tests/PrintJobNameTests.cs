using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class PrintJobNameTests
{
    [Fact]
    public void Ranges_are_merged() =>
        Assert.Equal("Bericht – Seiten 3-5", PrintJobName.Format("Bericht.pdf", new[] { 3, 4, 5 }, 10));

    [Fact]
    public void Order_and_duplicates_do_not_matter() =>
        Assert.Equal("Bericht – Seiten 3-5, 8", PrintJobName.Format("Bericht.pdf", new[] { 8, 5, 4, 3, 4 }, 10));

    [Fact]
    public void One_page() => Assert.Equal("Bericht – Seite 7", PrintJobName.Format("Bericht.PDF", new[] { 7 }, 10));

    [Fact]
    public void The_whole_document_is_just_its_name() =>
        Assert.Equal("Bericht", PrintJobName.Format("Bericht.pdf", new[] { 1, 2, 3 }, 3));

    [Fact]
    public void Many_ranges_are_shortened() =>
        Assert.Equal("Bericht – Seiten 1-2, 4, 6 und 9 weitere", PrintJobName.Format("Bericht.pdf", new[] { 1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24 }, 30));

    [Fact]
    public void Long_names_are_cut_with_an_ellipsis()
    {
        var name = PrintJobName.Format(new string('A', 300) + ".pdf", new[] { 3, 4, 5 }, 10);

        Assert.True(name.Length <= PrintJobName.MaxLength);
        Assert.EndsWith("… – Seiten 3-5", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_name() => Assert.Equal("Dokument – Seite 2", PrintJobName.Format("  ", new[] { 2 }, 5));
}
