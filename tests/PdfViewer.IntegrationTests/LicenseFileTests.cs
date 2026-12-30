using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using PdfViewer.App;
using PdfViewer.Core.About;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Decision 106: the original license texts travel with the program. The licenses folder of the repository is copied
/// unchanged next to the EXE (here: the test output, which gets the app's files), holds exactly the files
/// <see cref="ThirdPartyLicenses.Files"/> lists, and its index names source and SHA-256 of each one. The required
/// notices follow the license texts, "Über PDF-Viewer" shows them and opens the texts, and no Linux or macOS PDFium
/// library lands in the output.
/// </summary>
public sealed partial class LicenseFileTests
{
    private static string Output => AppInfo.LicensesFolder;

    private static string Repository => Path.Combine(RepositoryRoot(), ThirdPartyLicenses.FolderName);

    [Fact]
    public void Repository_and_output_hold_exactly_the_listed_files_and_the_index()
    {
        var expected = ThirdPartyLicenses.Files.Select(f => f.Path).Append(ThirdPartyLicenses.IndexFile).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expected, RelativeFiles(Repository));
        Assert.Equal(expected, RelativeFiles(Output));
    }

    [Fact]
    public void Output_files_are_byte_identical_to_the_repository()
    {
        foreach (var path in RelativeFiles(Repository))
        {
            Assert.True(File.ReadAllBytes(Full(Repository, path)).AsSpan().SequenceEqual(File.ReadAllBytes(Full(Output, path))), path);
        }
    }

    [Fact]
    public void Index_names_every_file_with_its_checksum()
    {
        var index = File.ReadAllLines(Full(Repository, ThirdPartyLicenses.IndexFile));
        foreach (var file in ThirdPartyLicenses.Files)
        {
            var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Full(Repository, file.Path))));
            var rows = index.Where(l => l.StartsWith($"| `{file.Path}` |", StringComparison.Ordinal)).ToList();
            var row = Assert.Single(rows);
            Assert.EndsWith($"| `{hash}` |", row.TrimEnd('\r'), StringComparison.Ordinal);
        }

        // Every file named in the index exists.
        foreach (Match m in IndexedFile().Matches(string.Join("\n", index)))
        {
            Assert.True(File.Exists(Full(Repository, m.Groups[1].Value)), m.Groups[1].Value);
        }
    }

    [Fact]
    public void Required_notices_follow_the_license_texts()
    {
        var freeType = Normalized(Text("pdfium/freetype.txt"));
        var credit = "Portions of this software are copyright © <year> The FreeType Project (www.freetype.org). All rights reserved.";
        Assert.Contains(credit, freeType, StringComparison.Ordinal);
        var expected = ThirdPartyLicenses.FreeTypeNotice;
        Assert.Equal(expected, credit.Replace("<year>", "2026", StringComparison.Ordinal));

        var ijg = Normalized(Text("pdfium/libjpeg_turbo.ijg"));
        Assert.Contains("this software is based in part on the work of the Independent JPEG Group", ijg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(ThirdPartyLicenses.IjgNotice, Normalized(Text("pdfium/libjpeg_turbo.md")), StringComparison.Ordinal);

        Assert.Contains(ThirdPartyLicenses.VbAcceleratorNotice, Normalized(Text("velopack/vbaccelerator.txt")), StringComparison.Ordinal);

        var index = File.ReadAllText(Full(Repository, ThirdPartyLicenses.IndexFile));
        Assert.All(ThirdPartyLicenses.RequiredNotices, n => Assert.Contains(n, index, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_plain_text_reads_without_replacement_characters()
    {
        foreach (var file in ThirdPartyLicenses.Files.Where(f => !ThirdPartyLicenses.IsRichText(f)))
        {
            var text = Text(file.Path);
            Assert.True(text.Length > 200, file.Path);
            Assert.DoesNotContain('�', text);
        }

        Assert.Contains("copyright © <year>", Text("pdfium/freetype.txt"), StringComparison.Ordinal); // Latin-1 file
        Assert.Contains("Microsoft.Windows.SDK.NET.Ref", Text("windows-sdk/redist.txt"), StringComparison.Ordinal);
        Assert.Contains("WinRT.Runtime.dll", Text("windows-sdk/redist.txt"), StringComparison.Ordinal);
        Assert.Contains("Copyright © 2024 Velopack Ltd.", Text("velopack/LICENSE.txt"), StringComparison.Ordinal); // UTF-8 file
    }

    /// <summary>
    /// Decision 154: every package that ships has a license text, and the list names the version that is really in the
    /// build. A new or updated package fails here until texts, index and list follow.
    /// </summary>
    [Fact]
    public void Listed_versions_are_the_shipped_packages()
    {
        var deps = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PdfViewer.deps.json")));
        var shipped = deps.GetProperty("libraries").EnumerateObject()
            .Where(l => l.Value.GetProperty("type").GetString() != "project")
            .Select(l => l.Name)
            .Order(StringComparer.Ordinal)
            .ToList();
        var expected = new[]
        {
            "PDFiumCore/" + Version("pdfiumcore/LICENSE.txt"),
            "Velopack/" + Version("velopack/LICENSE.txt"),
            "bblanchon.PDFium.Win32/" + Version("pdfium-binaries/LICENSE.txt"),
            "runtimepack.Microsoft.Windows.SDK.NET.Ref/" + Version("windows-sdk/sdk_license.rtf"),
        };
        Assert.Equal(expected, shipped);

        // PDFium itself is the same build; its libraries follow from it (licenses/README.md).
        Assert.StartsWith(Version("pdfium-binaries/LICENSE.txt") + ".", Version("pdfium/pdfium.txt"), StringComparison.Ordinal);

        var winRt = FileVersionInfo.GetVersionInfo(Path.Combine(AppContext.BaseDirectory, "WinRT.Runtime.dll")).FileVersion;
        Assert.StartsWith(Version("cswinrt/LICENSE.txt") + ".", winRt, StringComparison.Ordinal);

        // The collection of samples/New-VelopackLicenses.ps1 belongs to the same Velopack version.
        Assert.Contains($"\nVelopack {Version("velopack/LICENSE.txt")}, ", Text("velopack/rust-libraries.txt"), StringComparison.Ordinal);

        static string Version(string path) => ThirdPartyLicenses.Files.Single(f => f.Path == path).Version;
    }

    [Fact]
    public void Only_windows_pdfium_libraries_are_in_the_output()
    {
        var runtimes = Path.Combine(AppContext.BaseDirectory, "runtimes");
        var rids = Directory.GetDirectories(runtimes).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "win-arm64", "win-x64", "win-x86" }, rids);
        Assert.True(File.Exists(Path.Combine(runtimes, "win-x64", "native", "pdfium.dll")));
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "libpdfium*", SearchOption.AllDirectories));
        foreach (var deps in Directory.GetFiles(AppContext.BaseDirectory, "*.deps.json"))
        {
            var json = File.ReadAllText(deps);
            Assert.DoesNotContain("libpdfium", json, StringComparison.Ordinal);
            Assert.DoesNotContain("bblanchon.PDFium.Linux", json, StringComparison.Ordinal);
            Assert.DoesNotContain("bblanchon.PDFium.macOS", json, StringComparison.Ordinal);
        }
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void About_dialog_shows_the_notices_and_opens_the_license_texts()
    {
        var opened = new List<string>();
        var shown = WpfHost.Run(() =>
        {
            var before = AboutDialog.LicensesOpener;
            AboutDialog.LicensesOpener = (_, folder) => opened.Add(folder);
            var dialog = AboutDialog.CreateForTest();
            try
            {
                PlaceOffScreen(dialog);
                dialog.Show();
                dialog.UpdateLayout();
                dialog.ThirdPartyLink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
                return Task.FromResult((
                    Notices: dialog.NoticeTexts.Select(t => t.Text).ToList(),
                    Visible: dialog.NoticeTexts.All(t => t.IsVisible && t.ActualHeight > 0),
                    Enabled: dialog.ThirdPartyLink.IsEnabled));
            }
            finally
            {
                dialog.Close();
                AboutDialog.LicensesOpener = before;
            }
        });

        Assert.Equal(ThirdPartyLicenses.RequiredNotices, shown.Notices);
        Assert.True(shown.Visible, "notices not visible");
        Assert.True(shown.Enabled, "third-party link disabled");
        Assert.Equal(new[] { AppInfo.LicensesFolder }, opened);
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void License_window_lists_every_file_and_shows_its_text()
    {
        var openedFolders = new List<string>();
        var result = WpfHost.Run(async () =>
        {
            var before = LicensesWindow.FolderOpener;
            LicensesWindow.FolderOpener = openedFolders.Add;
            var window = LicensesWindow.CreateForTest(AppInfo.LicensesFolder);
            try
            {
                PlaceOffScreen(window);
                window.Show();
                await window.WhenLoadedAsync();
                var first = window.Selected?.Path;
                var texts = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var file in ThirdPartyLicenses.Files)
                {
                    await window.SelectForTestAsync(file.Path);
                    texts[file.Path] = window.TextView.Text;
                }

                window.FolderButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                return (Components: window.ComponentsForTest, First: first, Texts: texts, Mono: window.TextView.FontFamily.Source);
            }
            finally
            {
                window.Close();
                LicensesWindow.FolderOpener = before;
            }
        });

        Assert.Equal(ThirdPartyLicenses.Files.Select(f => f.Component), result.Components);
        Assert.Equal(ThirdPartyLicenses.Files[0].Path, result.First);
        foreach (var file in ThirdPartyLicenses.Files.Where(f => !ThirdPartyLicenses.IsRichText(f)))
        {
            Assert.Equal(Text(file.Path), result.Texts[file.Path]);
        }

        var sdk = result.Texts["windows-sdk/sdk_license.rtf"];
        Assert.Contains("MICROSOFT SOFTWARE LICENSE TERMS", sdk, StringComparison.Ordinal);
        Assert.Contains("Distributable Code", sdk, StringComparison.Ordinal);
        Assert.Contains("Cascadia Mono", result.Mono, StringComparison.Ordinal);
        Assert.Equal(new[] { AppInfo.LicensesFolder }, openedFolders);
    }

    [RequiresFact(TestRequirement.InteractiveDesktop)]
    public void License_window_reports_a_missing_folder()
    {
        var missing = Path.Combine(Path.GetTempPath(), "PdfViewer-no-licenses-" + Guid.NewGuid().ToString("N"));
        var (text, enabled) = WpfHost.Run(async () =>
        {
            var window = LicensesWindow.CreateForTest(missing);
            try
            {
                PlaceOffScreen(window);
                window.Show();
                await window.WhenLoadedAsync();
                return (window.TextView.Text, window.FolderButton.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.StartsWith("Die Datei fehlt: ", text, StringComparison.Ordinal);
        Assert.False(enabled);
    }

    private static string Text(string path) => ThirdPartyLicenses.Decode(File.ReadAllBytes(Full(Output, path)));

    private static string Normalized(string text) => WhiteSpace().Replace(text, " ");

    private static string Full(string root, string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    private static List<string> RelativeFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static void PlaceOffScreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.ShowActivated = false;
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("repository root not found");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    [GeneratedRegex(@"^\| `([a-z0-9_./-]+\.(?:txt|md|ijg|rtf))` \|", RegexOptions.Multiline)]
    private static partial Regex IndexedFile();
}
