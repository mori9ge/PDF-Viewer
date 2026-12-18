using System.Diagnostics;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// <c>.github/scripts/Prepare-Release.ps1</c> (decision 142): the version of a release is the newest one in the
/// changelog, its text is everything down to the last released version, and only a valid release changes the version in
/// <c>Directory.Build.props</c>. Works on copies in a temporary folder.
/// </summary>
public sealed class ReleaseScriptTests : IDisposable
{
    private const string PropsText = "<Project>\r\n  <!-- ü -->\r\n  <Version>1.0.0</Version>\r\n  <FileVersion>$(Version).0</FileVersion>\r\n</Project>\r\n";
    private const string Released = "## [1.0.0] - 2026-12-01\n\n- Erste Version.\n\n[1.0.0]: https://example.test/v1.0.0\n";
    private readonly string _dir = Directory.CreateTempSubdirectory("PdfViewerRelease-").FullName;

    private string Props => Path.Combine(_dir, "Directory.Build.props");

    private string Notes => Path.Combine(_dir, "notes.md");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Version_and_text_come_from_the_newest_section_of_the_changelog()
    {
        var (code, output) = Run("# Changelog\n\n## [Unreleased]\n\n## [1.1.0] - 2026-12-20\n\n### Hinzugefügt\n\n- **Größe:** „neu“.\n\n" + Released + "[1.1.0]: https://example.test/v1.1.0\n");

        Assert.True(code == 0, output);
        Assert.Contains("(Tag v1.1.0)", output, StringComparison.Ordinal);
        Assert.Equal("### Hinzugefügt\n\n- **Größe:** „neu“.\n", File.ReadAllText(Notes));
        Assert.Equal(PropsText.Replace(">1.0.0<", ">1.1.0<", StringComparison.Ordinal), File.ReadAllText(Props)); // nothing else changed
    }

    [Fact]
    public void Versions_since_the_last_release_are_all_in_the_text()
    {
        var (code, output) = Run("## [Unreleased]\n\n## [1.10.0] - 2026-12-20\n\n- Neu.\n\n## [1.9.0] - 2026-12-10\n\n- Davor.\n\n" + Released + "[1.10.0]: x\n");

        Assert.True(code == 0, output);
        Assert.Equal("- Neu.\n\n## 1.9.0 (2026-12-10)\n\n- Davor.\n", File.ReadAllText(Notes));
        Assert.Contains("<Version>1.10.0</Version>", File.ReadAllText(Props), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("## [Unreleased]\n\n- Etwas.\n\n", "Nichts zu ver")]
    [InlineData("## [Unreleased]\n\n- Vergessen.\n\n## [1.1.0] - 2026-12-20\n\n- Neu.\n\n[1.1.0]: x\n", "stehen noch Eintr")]
    [InlineData("## [Unreleased]\n\n## [1.1.0]\n\n- Ohne Datum.\n\n[1.1.0]: x\n", "Zeile 3")]
    [InlineData("## [Unreleased]\n\n## [0.9.0] - 2026-12-20\n\n- Rueckwaerts.\n\n[0.9.0]: x\n", "ist aber nicht neuer")]
    [InlineData("## [Unreleased]\n\n## [1.1.0] - 2026-12-20\n\n### Behoben\n\n[1.2.0]: x\n", "fehlt der Link")]
    [InlineData("[1.1.0]: x\n## [Unreleased]\n\n## [1.1.0] - 2026-12-20\n\n### Behoben\n\n", "ist leer")]
    public void An_unsuitable_changelog_stops_the_release_and_changes_nothing(string top, string expected)
    {
        var (code, output) = Run(top + Released);

        Assert.Equal(1, code);
        Assert.Contains(expected, output, StringComparison.Ordinal);
        Assert.Equal(PropsText, File.ReadAllText(Props));
        Assert.False(File.Exists(Notes));
    }

    [Fact]
    public void The_released_version_must_be_in_the_changelog()
    {
        var (code, output) = Run("## [1.1.0] - 2026-12-20\n\n- Neu.\n\n[1.1.0]: x\n");
        Assert.Equal(1, code);
        Assert.Contains("keinen Abschnitt", output, StringComparison.Ordinal);
    }

    private (int ExitCode, string Output) Run(string changelog)
    {
        File.WriteAllText(Props, PropsText);
        var changelogPath = Path.Combine(_dir, "CHANGELOG.md");
        File.WriteAllText(changelogPath, changelog);
        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Latin1, // only ASCII parts are compared
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment.Remove("GITHUB_OUTPUT"); // a test sets no outputs of the CI step
        var script = Path.Combine(SampleScript.RepositoryRoot, ".github", "scripts", "Prepare-Release.ps1");
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Changelog", changelogPath, "-Props", Props, "-NotesFile", Notes, "-Apply" })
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
