using PdfViewer.Core.Documents;

namespace PdfViewer.Tests;

public class InsertableFilesTests
{
    [Theory]
    [InlineData("a.pdf", InsertableKind.Pdf)]
    [InlineData(@"C:\x\B.PDF", InsertableKind.Pdf)]
    [InlineData("scan.JPG", InsertableKind.Image)]
    [InlineData("scan.jpeg", InsertableKind.Image)]
    [InlineData("x.png", InsertableKind.Image)]
    [InlineData("x.tiff", InsertableKind.Image)]
    [InlineData("x.tif", InsertableKind.Image)]
    [InlineData("x.bmp", InsertableKind.Image)]
    [InlineData("x.gif", InsertableKind.Image)]
    [InlineData("x.webp", InsertableKind.Image)]
    [InlineData("notes.docx", InsertableKind.Unsupported)]
    [InlineData("noextension", InsertableKind.Unsupported)]
    public void Files_are_classified_by_extension(string path, InsertableKind kind) =>
        Assert.Equal(kind, InsertableFiles.Classify(path));

    [Fact]
    public void Supported_files_are_sorted_naturally_by_file_name()
    {
        var (supported, unsupported) = InsertableFiles.Partition(new[]
        {
            @"C:\b\Scan 10.jpg", @"C:\a\scan 2.png", @"C:\c\Anhang.pdf", @"C:\d\readme.txt", @"C:\e\Scan 1.pdf",
        });

        Assert.Equal(new[] { @"C:\c\Anhang.pdf", @"C:\e\Scan 1.pdf", @"C:\a\scan 2.png", @"C:\b\Scan 10.jpg" }, supported);
        Assert.Equal(new[] { @"C:\d\readme.txt" }, unsupported);
    }

    [Theory]
    [InlineData("a2", "a10", -1)]
    [InlineData("a10", "a2", 1)]
    [InlineData("A1", "a1", -1)] // equal ignoring case: ordinal tie break keeps a stable order
    [InlineData("a01", "a1", -1)]
    [InlineData("seite_3_b", "seite_3_a", 1)]
    [InlineData("x", "x1", -1)]
    public void Natural_comparison(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(NaturalFileNameComparer.Instance.Compare(a, b)));
}
