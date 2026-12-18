using PdfViewer.Core.Printing;

namespace PdfViewer.Tests;

public class PrintCopiesTests
{
    private static int?[] Seq(int sides, int copies, bool collate, bool duplex) => PrintCopies.Sequence(sides, copies, collate, duplex).ToArray();

    [Fact]
    public void Collated_copies_repeat_the_whole_document() =>
        Assert.Equal(new int?[] { 0, 1, 2, 0, 1, 2 }, Seq(3, 2, collate: true, duplex: false));

    [Fact]
    public void Uncollated_copies_repeat_every_page() =>
        Assert.Equal(new int?[] { 0, 0, 1, 1, 2, 2 }, Seq(3, 2, collate: false, duplex: false));

    [Fact]
    public void One_copy_is_the_document_once() =>
        Assert.Equal(new int?[] { 0, 1, 2 }, Seq(3, 1, collate: false, duplex: true));

    [Fact]
    public void Duplex_collated_copies_of_an_odd_document_start_on_a_new_sheet() =>
        Assert.Equal(new int?[] { 0, 1, 2, null, 0, 1, 2 }, Seq(3, 2, collate: true, duplex: true)); // trailing blank dropped

    [Fact]
    public void Duplex_collated_copies_of_an_even_document_need_no_blank() =>
        Assert.Equal(new int?[] { 0, 1, 0, 1 }, Seq(2, 2, collate: true, duplex: true));

    [Fact]
    public void Duplex_uncollated_copies_are_made_per_sheet() =>
        Assert.Equal(new int?[] { 0, 1, 0, 1, 2, null, 2 }, Seq(3, 2, collate: false, duplex: true));

    [Fact]
    public void Copies_are_clamped()
    {
        Assert.Equal(3, Seq(3, 0, collate: true, duplex: false).Length);
        Assert.Equal(PrintCopies.MaxCopies, Seq(1, 5000, collate: true, duplex: false).Length);
    }

    [Fact]
    public void Nothing_to_print() => Assert.Empty(Seq(0, 3, collate: true, duplex: true));

    [Theory]
    [InlineData(5, false, 5)]
    [InlineData(5, true, 3)]
    [InlineData(4, true, 2)]
    [InlineData(0, true, 0)]
    public void Sheets(int sides, bool duplex, int expected) => Assert.Equal(expected, PrintCopies.Sheets(sides, duplex));
}
