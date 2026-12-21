using System.Diagnostics;
using System.IO;
using PdfViewer.Core.About;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>The PDF worker travels with the program (decision 169): build output, publish check and release workflow.</summary>
public sealed class SandboxPackageTests
{
    private static string Repository => SampleScript.RepositoryRoot;

    [Fact]
    public void The_output_holds_everything_the_worker_needs()
    {
        Assert.All(WorkerFiles.Names, name => Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, name)), name));
        Assert.NotNull(WorkerFiles.NativeLibrary(AppContext.BaseDirectory));
        var info = FileVersionInfo.GetVersionInfo(Path.Combine(AppContext.BaseDirectory, WorkerFiles.ExeName));
        Assert.Equal(AppInfoVersion(), info.ProductVersion); // one version for both programs (decision 105)
        Assert.Equal(("PDF-Viewer", "PDF-Viewer Leseprozess"), (info.ProductName, info.FileDescription));

        static string AppInfoVersion() => FileVersionInfo.GetVersionInfo(Path.Combine(AppContext.BaseDirectory, "PdfViewer.exe")).ProductVersion!;
    }

    [Fact]
    public void The_release_checks_ask_for_every_file_of_the_worker()
    {
        var script = File.ReadAllText(Path.Combine(Repository, ".github", "scripts", "Test-ReleasePackage.ps1"));
        Assert.All(WorkerFiles.Names, name => Assert.Contains($"'{name}'", script, StringComparison.Ordinal));
        Assert.Contains(WorkerFiles.ExeName, File.ReadAllText(Path.Combine(Repository, ".github", "workflows", "release.yml")), StringComparison.Ordinal);
    }

    [Fact]
    public void The_worker_brings_no_component_without_a_license_text()
    {
        // The packages in its own dependency list are among those of the program, whose licenses LicenseFileTests checks.
        static List<string> Packages(string file) => System.Text.Json.JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)))
            .GetProperty("libraries").EnumerateObject().Where(l => l.Value.GetProperty("type").GetString() != "project").Select(l => l.Name).ToList();
        Assert.Empty(Packages("PdfViewer.Worker.deps.json").Except(Packages("PdfViewer.deps.json")));
        Assert.Contains(ThirdPartyLicenses.Files, f => f.Component.Contains(WorkerFiles.ExeName, StringComparison.Ordinal));
    }

    [Fact]
    public void Started_by_hand_the_worker_ends_at_once()
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, WorkerFiles.ExeName)) { UseShellExecute = false })!;
        Assert.True(process.WaitForExit(30_000));
        Assert.Equal(WorkerExit.BadRequest, process.ExitCode);
    }
}
