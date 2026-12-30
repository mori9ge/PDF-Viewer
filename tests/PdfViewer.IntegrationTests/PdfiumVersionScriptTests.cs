using System.Diagnostics;
using System.IO;
using System.Text;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// <c>samples/Check-PdfiumVersion.ps1</c> (decision 139) without network: the build comes from the real reference to
/// bblanchon.PDFium.Win32 (decision 193), the released builds from the test; a service that does not answer is a result, not a failure.
/// </summary>
public sealed class PdfiumVersionScriptTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("PdfViewerPdfiumCheck-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("8100,8093", "Ergebnis: aktuell")]
    [InlineData("8120,8111,8100", "Ergebnis: veraltet um 20 Builds (2 neuere Ver")]
    public void Compares_the_referenced_build_with_the_released_ones(string builds, string expected)
    {
        var project = Path.Combine(_dir, "test.csproj");
        File.WriteAllText(project, """<Project><ItemGroup><PackageReference Include="PDFiumCore" Version="150.0.7000" /><PackageReference Include="bblanchon.PDFium.Win32" Version="157.0.8100" /></ItemGroup></Project>""");

        Assert.Contains(expected, Run("-Project", project, "-KnownBuilds", builds), StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_the_reference_of_the_project()
    {
        var output = Run("-KnownBuilds", "1");
        Assert.Contains("Mitgeliefert: PDFium ", output, StringComparison.Ordinal);
        Assert.Contains("Ergebnis: aktuell", output, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreachable_service_is_reported_and_is_no_failure() =>
        Assert.Contains("Ergebnis: nicht ermittelbar (", Run("-ReleasesUrl", "http://127.0.0.1:9/"), StringComparison.Ordinal);

    /// <summary>Output of the script; its exit code is always 0.</summary>
    private static string Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.Latin1, // only ASCII parts are compared
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment.Remove("GITHUB_STEP_SUMMARY"); // a test writes no summary of the CI run
        var script = Path.Combine(SampleScript.RepositoryRoot, "samples", "Check-PdfiumVersion.ps1");
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"exit code {process.ExitCode}: {output} {errors.Result}");
        return output;
    }
}
