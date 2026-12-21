using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using PdfViewer.App.Ocr;
using PdfViewer.App.Printing;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Asks this machine for the requirements of <see cref="TestRequirements"/>, each one once per test run and only when a
/// test needs it. A question that fails counts as "not available": discovering tests must never fail.
/// </summary>
internal static class TestMachine
{
    private static readonly ConcurrentDictionary<TestRequirement, Lazy<bool>> Answers = new();

    public static bool OnGitHubRunner { get; } =
        TestRequirements.IsGitHubRunner(Environment.GetEnvironmentVariable(TestRequirements.GitHubVariable));

    public static bool IsAvailable(TestRequirement requirement) =>
        Answers.GetOrAdd(requirement, r => new Lazy<bool>(() => Ask(r))).Value;

    /// <summary>The reason to skip on this machine, or null.</summary>
    public static string? SkipReason(IEnumerable<TestRequirement> requirements) =>
        TestRequirements.SkipReason(requirements, IsAvailable, OnGitHubRunner);

    private static bool Ask(TestRequirement requirement)
    {
        try
        {
            return requirement switch
            {
                TestRequirement.PdfPrinter => PrintJobTests.PdfPrinterCapabilities() is { IsValid: true },
                TestRequirement.OcrLanguage => WindowsOcr.IsAvailable,
                TestRequirement.GermanOcr => WindowsOcr.LanguageTag?.StartsWith("de", StringComparison.OrdinalIgnoreCase) == true,
                TestRequirement.InteractiveDesktop => Environment.UserInteractive, // visible window station of the process
                TestRequirement.GitWorkingCopy => HasGitWorkingCopy(),
                TestRequirement.SymbolicLinks => CanCreateSymbolicLinks(),
                TestRequirement.UserRegistry => CanWriteUserRegistry(),
                TestRequirement.Sandbox => CanStartWorker(),
                _ => throw new ArgumentOutOfRangeException(nameof(requirement), requirement, null),
            };
        }
#pragma warning disable CA1031 // a printer driver or the spooler may fail in any way: the requirement is missing then
        catch (Exception ex) when (ex is not ArgumentOutOfRangeException)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    private static bool CanStartWorker()
    {
        using var worker = PdfViewer.Pdfium.Sandbox.WorkerConnection.Start();
        return worker.IsAlive;
    }

    private static bool HasGitWorkingCopy()
    {
        var start = new ProcessStartInfo("git", "rev-parse --is-inside-work-tree")
        {
            WorkingDirectory = SampleScript.RepositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        _ = errors.Result;
        return process.ExitCode == 0 && output.Trim() == "true";
    }

    private static bool CanWriteUserRegistry()
    {
        using var sandbox = new RegistrySandbox();
        sandbox.Set("Probe", "x", "y");
        return sandbox.Get("Probe", "x") == "y";
    }

    private static bool CanCreateSymbolicLinks()
    {
        var folder = Directory.CreateTempSubdirectory("PdfViewerLinkProbe-").FullName;
        try
        {
            var target = Path.Combine(folder, "ziel.txt");
            File.WriteAllText(target, "x");
            File.CreateSymbolicLink(Path.Combine(folder, "link.txt"), target);
            return true;
        }
        finally
        {
            Directory.Delete(folder, recursive: true); // holds only the probe's own file and the link to it
        }
    }
}
