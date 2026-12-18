using PdfViewer.Core.About;

namespace PdfViewer.Tests;

public class ProductVersionTests
{
    [Fact]
    public void Plain_version()
    {
        var version = ProductVersion.Parse("1.0.0");
        Assert.Equal("1.0.0", version.Version);
        Assert.Equal("Version 1.0.0", version.DisplayText);
    }

    [Theory]
    [InlineData("1.0.0+8efa60580944ef6977663fde27e2878696fc75e1")]
    [InlineData("1.0.0+local.8efa605")]
    [InlineData("1.0.0+")]
    public void A_commit_or_other_build_metadata_never_shows(string text)
    {
        var version = ProductVersion.Parse(text);
        Assert.Equal("1.0.0", version.Version);
        Assert.Equal("Version 1.0.0", version.DisplayText);
    }

    [Fact]
    public void A_prerelease_label_stays_part_of_the_version() =>
        Assert.Equal("1.1.0-beta.2", ProductVersion.Parse("1.1.0-beta.2+0123456789abcdef").Version);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("+8efa605")]
    public void Empty_falls_back_to_the_assembly_version(string? text)
    {
        Assert.Equal("1.0.0", ProductVersion.Parse(text, new Version(1, 0, 0, 0)).Version);
        Assert.Equal("1.2", ProductVersion.Parse(text, new Version(1, 2)).Version);
        Assert.Equal("0.0.0", ProductVersion.Parse(text).Version);
    }

    [Fact]
    public void Surrounding_space_is_ignored() =>
        Assert.Equal("1.0.0", ProductVersion.Parse(" 1.0.0 ").Version);
}
