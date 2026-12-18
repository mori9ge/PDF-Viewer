using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using PdfViewer.App;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 105: the version is set once (Directory.Build.props) and nothing contradicts it: assembly, file and product
/// version of the built program, the manifest embedded in the DLL and the EXE, the changelog, the copyright in LICENSE,
/// and what "Über PDF-Viewer" shows.
/// </summary>
public sealed partial class VersionTests
{
    private static readonly Assembly AppAssembly = typeof(AppInfo).Assembly;

    private static Version AssemblyVersion => AppAssembly.GetName().Version!;

    private static string Version3 => AssemblyVersion.ToString(3);

    [Fact]
    public void Assembly_file_and_product_version_agree()
    {
        var fileVersion = AppAssembly.GetCustomAttribute<AssemblyFileVersionAttribute>()!.Version;
        Assert.Equal(AssemblyVersion.ToString(), fileVersion);
        Assert.Equal(0, AssemblyVersion.Revision);
        Assert.Equal(Version3, AppInfo.Version.Version);

        var info = FileVersionInfo.GetVersionInfo(AppAssembly.Location);
        Assert.Equal(fileVersion, info.FileVersion);
        Assert.Equal("PDF-Viewer", info.ProductName);
        Assert.Equal(AppInfo.Copyright, info.LegalCopyright);

        // No Git commit in the version, although the build runs in a Git checkout (SDK default switched off).
        Assert.Equal(Version3, info.ProductVersion);
        Assert.Equal(Version3, AppAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion);
    }

    [Theory]
    [InlineData("PdfViewer.dll")]
    [InlineData("PdfViewer.exe")]
    public void The_embedded_manifest_carries_the_same_version(string file)
    {
        var path = Path.Combine(Path.GetDirectoryName(AppAssembly.Location)!, file);
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        var identities = ManifestIdentity().Matches(text);
        var identity = Assert.Single(identities);
        Assert.Equal(AssemblyVersion.ToString(), identity.Groups[1].Value);
    }

    [Fact]
    public void The_source_manifest_keeps_only_the_placeholder()
    {
        var manifest = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "PdfViewer.App", "app.manifest"));
        Assert.Equal("0.0.0.0", ManifestIdentity().Match(manifest).Groups[1].Value);
    }

    [Fact]
    public void The_changelog_has_an_entry_for_this_version()
    {
        var changelog = File.ReadAllText(Path.Combine(RepositoryRoot(), "CHANGELOG.md"));
        Assert.Matches(@"(?m)^## \[Unreleased\]", changelog);
        Assert.Matches($@"(?m)^## \[{Regex.Escape(Version3)}\] - \d{{4}}-\d{{2}}-\d{{2}}\r?$", changelog); // CRLF in the working tree
        Assert.Contains($"[{Version3}]: ", changelog, StringComparison.Ordinal);
    }

    [Fact]
    public void License_is_mit_with_the_copyright_of_the_program()
    {
        var license = File.ReadAllLines(AppInfo.LicensePath);
        Assert.Equal("MIT License", license[0]);
        Assert.Contains(AppInfo.Copyright.Replace("©", "(c)", StringComparison.Ordinal), license);
        Assert.Matches(@"^Copyright © \d{4} \S", AppInfo.Copyright);
        Assert.True(File.Exists(AppInfo.ThirdPartyLicensesPath));
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void About_dialog_shows_name_version_copyright_and_the_license_links()
    {
        var opened = new List<string>();
        var shown = WpfHost.Run(() =>
        {
            var before = AboutDialog.FileOpener;
            var beforeLicenses = AboutDialog.LicensesOpener;
            AboutDialog.FileOpener = opened.Add;
            AboutDialog.LicensesOpener = (_, folder) => opened.Add(folder); // decision 106: the texts open in the app
            var dialog = AboutDialog.CreateForTest();
            try
            {
                dialog.WindowStartupLocation = WindowStartupLocation.Manual;
                dialog.Left = -20000;
                dialog.ShowActivated = false;
                dialog.Show();
                dialog.LicenseLink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
                dialog.ThirdPartyLink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
                return Task.FromResult((dialog.Title, dialog.VersionText.Text, dialog.CopyrightText.Text, dialog.LicenseLink.IsEnabled, dialog.ThirdPartyLink.IsEnabled, dialog.ActualWidth));
            }
            finally
            {
                dialog.Close();
                AboutDialog.FileOpener = before;
                AboutDialog.LicensesOpener = beforeLicenses;
            }
        });

        Assert.Equal("Über PDF-Viewer", shown.Title);
        Assert.Equal($"Version {Version3}", shown.Item2);
        Assert.Equal(AppInfo.Copyright, shown.Item3);
        Assert.True(shown.Item4 && shown.Item5, "license links disabled");
        Assert.Equal(new[] { AppInfo.LicensePath, AppInfo.LicensesFolder }, opened);
        Assert.InRange(shown.ActualWidth, 300, 600);
    }

    [GeneratedRegex(@"<assemblyIdentity\s+version=""([^""]+)""\s+name=""PdfViewer\.app""")]
    private static partial Regex ManifestIdentity();

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("repository root not found");
    }
}
