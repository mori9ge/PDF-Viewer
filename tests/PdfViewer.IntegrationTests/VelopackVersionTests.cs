using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PdfViewer.Core.Setup;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decisions 143–146: library and packer stay in step. The Velopack package of the app and the vpk tool have the same
/// version (Dependabot updates both in one PR), the scripts of the release workflow use the package id of
/// <see cref="InstallLayout.PackageId"/>, and the workflow packs and checks with them.
/// </summary>
public sealed partial class VelopackVersionTests
{
    [Fact]
    public void Velopack_package_and_vpk_tool_have_the_same_version()
    {
        var project = XDocument.Load(Path.Combine(Root, "src", "PdfViewer.App", "PdfViewer.App.csproj"));
        var package = Assert.Single(project.Descendants("PackageReference"), e => (string?)e.Attribute("Include") == "Velopack");
        var library = (string?)package.Attribute("Version");

        var manifest = JsonElement.Parse(File.ReadAllText(Path.Combine(Root, ".config", "dotnet-tools.json")));
        var tool = manifest.GetProperty("tools").GetProperty("vpk").GetProperty("version").GetString();

        Assert.Matches(@"^\d+\.\d+\.\d+$", library);
        Assert.Equal(library, tool);
        // The one in the build (its assembly version is only Major.Minor.0.0; the product version carries "+commit").
        var built = typeof(Velopack.VelopackApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Assert.Equal(library, built.Split('+')[0]);
    }

    [Theory]
    [InlineData("Pack-Release.ps1")]
    [InlineData("Test-ReleasePackage.ps1")]
    public void Release_scripts_use_the_package_id(string script)
    {
        var text = File.ReadAllText(Path.Combine(Root, ".github", "scripts", script));
        Assert.Equal(InstallLayout.PackageId, PackIdAssignment().Match(text).Groups[1].Value);
    }

    [Fact]
    public void Release_workflow_packs_and_checks_with_the_scripts()
    {
        var workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "release.yml"));
        Assert.Contains("./.github/scripts/Pack-Release.ps1", workflow, StringComparison.Ordinal);
        Assert.Contains("./.github/scripts/Test-ReleasePackage.ps1", workflow, StringComparison.Ordinal);
        Assert.Contains("vpk --skip-updates download github", workflow, StringComparison.Ordinal);

        // vpk pack is called in one place only, with the version from the changelog step.
        Assert.DoesNotContain("vpk pack", workflow, StringComparison.Ordinal);
        Assert.Contains("-Version $env:VERSION", workflow, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"(?m)^\$packId = '([^']+)'")]
    private static partial Regex PackIdAssignment();

    private static string Root
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PdfViewer.sln")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new DirectoryNotFoundException("PdfViewer.sln not found above the test output");
        }
    }
}
