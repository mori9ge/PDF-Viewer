using System.IO;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>Starts <c>PdfViewer.Worker.exe</c> with all restrictions (decision 166).</summary>
internal static class WorkerLauncher
{
    /// <summary>The only argument besides the pipes: this worker prints, PDFium does without GDI+ (decision 174).</summary>
    public const string PrintOption = "print";

    private static int _lessPrivileged = 1;

    /// <summary>Folder with the worker's files: next to the app.</summary>
    internal static string ProgramFolder { get; set; } = AppContext.BaseDirectory;

    /// <summary>Another program or memory limit (tests).</summary>
    internal static Func<SandboxStartInfo, SandboxStartInfo>? AdjustForTests { get; set; }

    /// <summary>False after this Windows could not start the worker as LPAC; it then runs in the ordinary app container.</summary>
    internal static bool IsLessPrivileged => Volatile.Read(ref _lessPrivileged) != 0;

    /// <exception cref="SandboxStartException">The worker could not be started; nothing runs without restrictions instead.</exception>
    /// <param name="lessPrivileged">As LPAC, else in the ordinary app container.</param>
    /// <param name="memoryLimit">Most private memory; null: the usual limit of a document (<see cref="WorkerMemory.LimitFor"/>).</param>
    /// <param name="printing">A worker for a print job.</param>
    public static SandboxedProcess Start(bool lessPrivileged, long? memoryLimit = null, bool printing = false)
    {
        var folder = WorkerFiles.Prepare(ProgramFolder, AppContainer.Sid);
        var info = new SandboxStartInfo(Path.Combine(folder, WorkerFiles.ExeName), printing ? PrintOption : string.Empty, memoryLimit ?? WorkerMemory.LimitFor(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes))
        {
            LessPrivileged = lessPrivileged,
            Environment = new Dictionary<string, string>
            {
                // The worker cannot read the registry, where the .NET host looks for the runtime: the one this app runs on.
                ["DOTNET_ROOT"] = WorkerFiles.RuntimeRoot,

                // No debugger or profiler port, no crash dumps with document content.
                ["DOTNET_EnableDiagnostics"] = "0",

                // After a crash the runtime reports to the Windows event log, which LPAC cannot reach: it would wait for a minute instead of
                // ending (measured, decision 168). The app learns of the crash from the exit code anyway.
                ["DOTNET_logFatalError"] = "0",
            },
        };
        return SandboxedProcess.Start(AdjustForTests?.Invoke(info) ?? info);
    }

    /// <summary>LPAC does not work on this Windows, the app container does: use it from now on.</summary>
    public static void UseAppContainer()
    {
        Volatile.Write(ref _lessPrivileged, 0);
        AppLog.Warning(LogCategory.General, "sandbox: worker does not start as LPAC, the app container is used");
    }
}
