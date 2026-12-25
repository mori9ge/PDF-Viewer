using System.IO;
using System.Windows;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// The diagnostic start modes (decision 122), compiled only into the debug build like everything in this folder:
/// <c>--uitest datei.pdf ausgabe [zweite.pdf]</c> (scripted UI test, <c>samples/Run-UiTest.ps1</c>),
/// <c>--selftest datei.pdf ausgabe [seiten]</c> and <c>--searchbench datei.pdf ausgabe [begriff]</c>,
/// <c>--loadprobe datei bericht.txt</c> and <c>--sandboxbench datei.pdf bericht.txt</c>. The release build
/// has no such switches: there <see cref="Core.Sessions.StartArguments"/> treats a command line that starts with an option
/// as no files, i.e. a normal start.
/// </summary>
internal static class DiagnosticModes
{
    /// <summary>
    /// Starts the mode the first argument names (the application ends with its exit code) and returns true; false for
    /// every other command line (normal start).
    /// </summary>
    public static bool TryStart(App app, IReadOnlyList<string> args)
    {
        if (args.Count < 3)
        {
            return false;
        }

        var optional = args.Count > 3 ? args[3] : null;
        switch (args[0])
        {
            case "--uitest":
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                RunUiTest(app, args[1], args[2], optional);
                return true;
            case "--selftest":
                app.Shutdown(RunHeadless(args[2], "report.txt", () => SelfTest.Run(args[1], args[2], optional)));
                return true;
            case "--searchbench":
                app.Shutdown(RunHeadless(args[2], "searchbench.txt", () => SearchBench.Run(args[1], args[2], optional)));
                return true;
            case "--loadprobe":
                app.Shutdown(RunReport(args[2], () => LoadProbe.Run(args[1], args[2])));
                return true;
            case "--sandboxbench":
                app.Shutdown(RunReport(args[2], () => SandboxBench.Run(args[1], args[2])));
                return true;
            default:
                return false;
        }
    }

    /// <summary>The UI test runs on the dispatcher; an exception reaches it as before (async void, like OnStartup was).</summary>
    private static async void RunUiTest(App app, string pdf, string output, string? second) =>
        app.Shutdown(await UiTest.RunAsync(pdf, output, second));

    /// <summary>
    /// Modes that write one report file (<c>--loadprobe</c>, decision 107, and <c>--sandboxbench</c>, decision 169): a failure is appended to it.
    /// </summary>
    private static int RunReport(string reportPath, Func<int> run)
    {
        try
        {
            return run();
        }
#pragma warning disable CA1031 // Headless mode: report every failure as exit code, never show a dialog.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            File.AppendAllText(reportPath, "FAILED: " + ex);
            return 2;
        }
    }

    /// <summary>Headless mode: every failure becomes exit code 2 and a report file, never a dialog.</summary>
    private static int RunHeadless(string outputFolder, string reportName, Func<int> run)
    {
        try
        {
            return run();
        }
#pragma warning disable CA1031 // Headless mode: report every failure as exit code, never show a dialog.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Directory.CreateDirectory(outputFolder);
            File.WriteAllText(Path.Combine(outputFolder, reportName), "FAILED: " + ex);
            return 2;
        }
    }
}
