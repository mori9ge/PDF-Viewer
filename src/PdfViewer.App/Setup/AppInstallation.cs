using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Setup;
using Velopack.Locators;

namespace PdfViewer.App.Setup;

/// <summary>
/// What the app may know about its installation (decision 144). Only this folder and <see cref="Program.Main"/> talk to
/// Velopack; everything else asks <see cref="AppInstallation.Current"/>, which a test can read without an installation.
/// </summary>
internal interface IAppInstallation
{
    /// <summary>Installed with the Velopack setup (and so able to update); false for the debug build, the ZIP and tests.</summary>
    bool IsInstalled { get; }

    /// <summary>Version of the installed package (Major.Minor.Patch), null when not installed.</summary>
    string? InstalledVersion { get; }

    /// <summary>Release channel of the installation (<c>win</c>), null when not installed.</summary>
    string? Channel { get; }
}

/// <summary>A snapshot of the installation, taken once at the start.</summary>
internal sealed record InstallationState(bool IsInstalled, string? InstalledVersion, string? Channel) : IAppInstallation
{
    /// <summary>Debug build, ZIP, tests: no Velopack installation.</summary>
    public static InstallationState NotInstalled { get; } = new(false, null, null);
}

/// <summary>
/// The installation of this process (decisions 143, 144), filled by the Velopack start in <see cref="Program.Main"/>:
/// <see cref="ShouldStartVelopack"/> decides, <see cref="ReadFromVelopack"/> or <see cref="StartFailed"/> record the
/// result, <see cref="LogState"/> writes it once the log runs.
/// </summary>
internal static class AppInstallation
{
    private static Exception? _startError;

    /// <summary>The installation of this process; <see cref="InstallationState.NotInstalled"/> unless Velopack found one.</summary>
    public static IAppInstallation Current { get; private set; } = InstallationState.NotInstalled;

    /// <summary>Whether this start calls Velopack (installed layout or hook).</summary>
    public static bool VelopackCalled { get; private set; }

    /// <summary>
    /// Whether the start calls Velopack (<see cref="InstallLayout.ShouldRunVelopack"/>): the program folder is installed
    /// (<c>..\Update.exe</c>) or Velopack started the process for a hook. Otherwise nothing of Velopack runs, so a start
    /// without installation leaves no Velopack log behind.
    /// </summary>
    public static bool ShouldStartVelopack(string[] args)
    {
        VelopackCalled = InstallLayout.ShouldRunVelopack(args, AppContext.BaseDirectory, File.Exists);
        return VelopackCalled;
    }

    /// <summary>
    /// After <c>VelopackApp.Run()</c>, or inside a hook: version and channel of the installation, if Velopack found one. A
    /// portable Velopack folder (not built, decision 143) does not count as installed.
    /// </summary>
    public static void ReadFromVelopack()
    {
        var locator = VelopackLocator.Current;
        Current = locator.CurrentlyInstalledVersion is { } version && !locator.IsPortable
            ? new InstallationState(true, version.ToString(), locator.Channel)
            : InstallationState.NotInstalled;
    }

    /// <summary>Velopack threw: the app runs as not installed and logs the error once the log runs.</summary>
    public static void StartFailed(Exception error)
    {
        _startError = error;
        Current = InstallationState.NotInstalled;
    }

    /// <summary>
    /// Whether another process of this program runs. Installing an update ends every process of the installation, so it has
    /// to wait then (<c>UpdatePolicy</c>). A process that cannot be asked counts as one.
    /// </summary>
    public static bool OtherProcessRunning()
    {
        var found = false;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? string.Empty))
        {
            using (process)
            {
                found |= process.Id != Environment.ProcessId && IsThisProgram(process);
            }
        }

        return found;
    }

    private static bool IsThisProgram(Process process)
    {
        try
        {
            return string.Equals(process.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return ex is Win32Exception; // InvalidOperationException: it has just ended
        }
    }

    /// <summary>Writes the result of the Velopack start to the log (called right after the log started).</summary>
    public static void LogState()
    {
        if (_startError is { } error)
        {
            AppLog.Error("setup: Velopack start failed, running as not installed", error);
        }
        else if (Current.IsInstalled)
        {
            AppLog.Info(LogCategory.General, $"setup: installed version {Current.InstalledVersion}, channel {Current.Channel}");
        }
        else
        {
            AppLog.Info(LogCategory.General, VelopackCalled ? "setup: Velopack found no installation" : "setup: not installed");
        }
    }
}
