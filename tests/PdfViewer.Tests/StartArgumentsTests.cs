using PdfViewer.Core.Sessions;

namespace PdfViewer.Tests;

/// <summary>Phase R4 (decision 122): the command line of a normal start; diagnostic switches never open their paths.</summary>
public sealed class StartArgumentsTests
{
    [Fact]
    public void FilesFromExplorer()
    {
        Assert.Equal(new[] { @"C:\a.pdf", @"D:\b c.pdf" }, StartArguments.Files(new[] { @"C:\a.pdf", @"D:\b c.pdf" }));
        Assert.False(StartArguments.HasOptions(new[] { @"C:\a.pdf" }));
    }

    [Fact]
    public void NoArguments() => Assert.Empty(StartArguments.Files(Array.Empty<string>()));

    [Theory]
    [InlineData("--uitest")]
    [InlineData("--selftest")]
    [InlineData("--searchbench")]
    [InlineData("--unbekannt")]
    [InlineData("-x")]
    public void CommandLineStartingWithAnOptionOpensNothing(string option)
    {
        var args = new[] { option, @"C:\samples\sample-500.pdf", @"C:\Temp\ausgabe", @"C:\samples\rotated.pdf" };

        Assert.Empty(StartArguments.Files(args)); // a normal start: the release build must not open the output folder
        Assert.True(StartArguments.HasOptions(args));
    }

    [Fact]
    public void OptionsAfterFilesAreSkipped()
    {
        var args = new[] { @"C:\a.pdf", "--irgendwas", @"C:\b.pdf", " ", "" };

        Assert.Equal(new[] { @"C:\a.pdf", @"C:\b.pdf" }, StartArguments.Files(args));
        Assert.True(StartArguments.HasOptions(args));
    }

    [Fact]
    public void NullIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => StartArguments.Files(null!));
        Assert.Throws<ArgumentNullException>(() => StartArguments.HasOptions(null!));
    }
}
