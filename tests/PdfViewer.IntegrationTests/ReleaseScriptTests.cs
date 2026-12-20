using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// <c>.github/scripts/Prepare-Release.ps1</c> (decisions 142 and 155): the chosen step (patch, minor, major) raises the
/// last released version, and everything under "Unreleased" in the changelog becomes the section of the new version and
/// the text of the release. Works on copies (script, changelog, props) in a temporary folder.
/// </summary>
public sealed partial class ReleaseScriptTests : IDisposable
{
    private const string PropsText = "<Project>\r\n  <!-- ü -->\r\n  <Version>1.2.3</Version>\r\n  <FileVersion>$(Version).0</FileVersion>\r\n</Project>\r\n";
    private const string Released = "## [1.2.3] - 2026-12-01\n\n- Davor.\n\n## [1.0.0] - 2026-11-01\n\n- Erste Version.\n\n";
    private const string OldLinks = "[1.2.3]: https://example.test/releases/tag/v1.2.3\n[1.0.0]: https://example.test/releases/tag/v1.0.0\n";
    private const string Links = "[Unreleased]: https://example.test/compare/v1.2.3...HEAD\n" + OldLinks;
    private const string Entries = "### Hinzugefügt\n\n- **Größe:** „neu“.\n\n### Behoben\n\n- Fehler,\n  zweizeilig.\n";
    private readonly string _dir = Directory.CreateTempSubdirectory("PdfViewerRelease-").FullName;

    private string Changelog => Path.Combine(_dir, "CHANGELOG.md");

    private string Props => Path.Combine(_dir, "Directory.Build.props");

    private string Notes => Path.Combine(_dir, "notes.md");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("patch", "1.2.4", "\n")]
    [InlineData("minor", "1.3.0", "\r\n")]
    [InlineData("major", "2.0.0", "\n")]
    public void Unreleased_entries_become_the_chosen_version(string bump, string version, string newLine)
    {
        const string Head = "# Changelog\n\nEinleitung.\n\n## [Unreleased]\n\n";
        var (code, output) = Run((Head + Entries + "\n" + Released + Links).Replace("\n", newLine, StringComparison.Ordinal), bump);

        Assert.True(code == 0, output);
        Assert.Contains($"(Tag v{version})", output, StringComparison.Ordinal);
        Assert.Equal(Entries, File.ReadAllText(Notes));
        Assert.Equal(PropsText.Replace(">1.2.3<", $">{version}<", StringComparison.Ordinal), File.ReadAllText(Props)); // nothing else changed

        var changelog = File.ReadAllText(Changelog);
        var date = NewHeading().Match(changelog).Groups[1].Value;
        var expected = Head + $"## [{version}] - {date}\n\n" + Entries + "\n" + Released
            + $"[Unreleased]: https://example.test/compare/v{version}...HEAD\n[{version}]: https://example.test/releases/tag/v{version}\n" + OldLinks;
        Assert.Equal(expected.Replace("\n", newLine, StringComparison.Ordinal), changelog);
    }

    [Fact]
    public void The_next_release_continues_from_the_result()
    {
        Assert.Equal(0, Run("## [Unreleased]\n\n- Eins.\n\n" + Released + Links, "minor").ExitCode);
        var changelog = File.ReadAllText(Changelog).Replace("## [Unreleased]\n", "## [Unreleased]\n\n- Zwei.\n", StringComparison.Ordinal);

        var (code, output) = Run(changelog, "patch", File.ReadAllText(Props));

        Assert.True(code == 0, output);
        Assert.Contains("(Tag v1.3.1)", output, StringComparison.Ordinal);
        Assert.Equal("- Zwei.\n", File.ReadAllText(Notes));
    }

    [Theory]
    [InlineData("## [Unreleased]\n\n" + Released + Links, "Nichts zu ver")]
    [InlineData("## [Unreleased]\n\n### Behoben\n\n" + Released + Links, "Nichts zu ver")]
    [InlineData("## [Unreleased]\n" + Released + Links, "Nichts zu ver")]
    [InlineData("## [Unreleased]\n\n- Neu.\n\n## [1.3.0] - 2026-12-20\n\n- Von Hand.\n\n" + Released + Links, "Zeile 5")]
    [InlineData("## [Unreleased]\n\n- Neu.\n\n## [1.2.3]\n\n- Ohne Datum.\n\n" + Links, "Zeile 5")]
    [InlineData("## [Unreleased]\n\n- Neu.\n\n" + Links, "keinen Abschnitt")]
    [InlineData(Released + Links, "muss '## [Unreleased]' lauten")]
    [InlineData("## [Unreleased]\n\n- Neu.\n\n" + Released + OldLinks, "fehlt der Link")]
    public void An_unsuitable_changelog_stops_the_release_and_changes_nothing(string changelog, string expected)
    {
        var (code, output) = Run(changelog, "minor");

        Assert.Equal(1, code);
        Assert.Contains(expected, output, StringComparison.Ordinal);
        Assert.Equal(changelog, File.ReadAllText(Changelog));
        Assert.Equal(PropsText, File.ReadAllText(Props));
        Assert.False(File.Exists(Notes));
    }

    [Fact]
    public void An_unknown_step_stops_the_release()
    {
        var changelog = "## [Unreleased]\n\n- Neu.\n\n" + Released + Links;
        Assert.NotEqual(0, Run(changelog, "1.5.0").ExitCode);
        Assert.Equal(changelog, File.ReadAllText(Changelog));
        Assert.Equal(PropsText, File.ReadAllText(Props));
    }

    [Fact]
    public void Workflow_offers_the_steps_and_commits_both_files()
    {
        var workflow = File.ReadAllText(Path.Combine(SampleScript.RepositoryRoot, ".github", "workflows", "release.yml")).ReplaceLineEndings("\n");
        Assert.Contains("        options:\n          - patch\n          - minor\n          - major\n", workflow, StringComparison.Ordinal);
        Assert.Contains("BUMP: ${{ inputs.stufe }}", workflow, StringComparison.Ordinal);
        Assert.Contains("Prepare-Release.ps1 -Bump $env:BUMP ", workflow, StringComparison.Ordinal);
        Assert.Contains("git add CHANGELOG.md Directory.Build.props\n", workflow, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"## \[Unreleased\]\r?\n\r?\n## \[[\d.]+\] - (\d{4}-\d{2}-\d{2})\r?\n")]
    private static partial Regex NewHeading();

    private (int ExitCode, string Output) Run(string changelog, string bump, string props = PropsText)
    {
        File.WriteAllText(Props, props);
        File.WriteAllText(Changelog, changelog);
        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Latin1, // only ASCII parts are compared
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment.Remove("GITHUB_OUTPUT"); // a test sets no outputs of the CI step
        var scripts = Directory.CreateDirectory(Path.Combine(_dir, ".github", "scripts")).FullName; // it finds both files from its own place
        var script = Path.Combine(scripts, "Prepare-Release.ps1");
        File.Copy(Path.Combine(SampleScript.RepositoryRoot, ".github", "scripts", "Prepare-Release.ps1"), script, overwrite: true);
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Bump", bump, "-NotesFile", Notes, "-Apply" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.Result);
    }
}
