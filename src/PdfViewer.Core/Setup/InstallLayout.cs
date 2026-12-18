namespace PdfViewer.Core.Setup;

/// <summary>
/// Installation with Velopack (decisions 143, 144): decides whether a start talks to Velopack at all. Velopack's
/// <c>VelopackApp.Run()</c> writes a log under <c>%LOCALAPPDATA%\velopack</c> on every call, even when the program is not
/// installed, so the app calls it only when it runs from a Velopack installation (<c>Update.exe</c> next to its folder,
/// the layout <c>%LOCALAPPDATA%\PDF-Viewer\current\PdfViewer.exe</c>) or when Velopack started it for a hook. Every other
/// start (debug build, ZIP, tests) stays exactly as before.
/// </summary>
public static class InstallLayout
{
    /// <summary>
    /// The Velopack package id: name of the installation folder, part of every package name, never to change again
    /// (an installation only updates from packages with its own id). Not "PdfViewer": that folder in %LOCALAPPDATA%
    /// holds the search index (decision 72), which setup and uninstall must not touch (decision 145).
    /// </summary>
    public const string PackageId = "PDF-Viewer";

    /// <summary>The repository whose GitHub Releases hold the updates (decision 151). It has to be public: the app has no token.</summary>
    public const string RepositoryUrl = "https://github.com/mori9ge/PDF-Viewer";

    /// <summary>Velopack's updater, in the root folder of an installation (one level above the program folder).</summary>
    public const string UpdateExeName = "Update.exe";

    /// <summary>
    /// Folder of the program inside an installation. Velopack keeps the name over updates: it renames the old folder away and
    /// the new one to <c>current</c> (<c>apply_windows_impl.rs</c>), so paths below it stay valid (decision 148).
    /// </summary>
    public const string ProgramFolderName = "current";

    // The switches VelopackApp.Run() answers by running a hook and ending the process (Velopack 1.2, VelopackApp.cs);
    // the squirrel ones are legacy names it ignores the same way.
    private static readonly string[] HookSwitches =
    {
        "--veloapp-install", "--veloapp-updated", "--veloapp-obsolete", "--veloapp-uninstall",
        "--squirrel-install", "--squirrel-updated", "--squirrel-obsolete", "--squirrel-uninstall",
    };

    /// <summary>
    /// Whether Velopack started this process for a hook (switch and version, e.g. <c>--veloapp-install 1.2.0</c>):
    /// Velopack runs the hook and ends the process before anything of the app starts.
    /// </summary>
    public static bool IsHook(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Count >= 2 && HookSwitches.Contains(args[0], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Where Velopack's updater lies when the program folder <paramref name="appDirectory"/> is installed.</summary>
    public static string UpdateExePath(string appDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(appDirectory);
        return Path.GetFullPath(Path.Combine(appDirectory, "..", UpdateExeName));
    }

    /// <summary>
    /// Whether a program path stays the same over updates: the EXE lies directly in the <see cref="ProgramFolderName"/>
    /// folder, not in one named after a version. Only such a path may be registered with Windows.
    /// </summary>
    public static bool IsStableProgramPath(string? executablePath) =>
        !string.IsNullOrEmpty(executablePath)
        && string.Equals(Path.GetFileName(Path.GetDirectoryName(executablePath)), ProgramFolderName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the start calls Velopack: for a hook, or when the program folder is part of an installation. The same
    /// test Velopack itself makes first (<c>WindowsVelopackLocator</c>: <c>Update.exe</c> in the parent folder).
    /// </summary>
    public static bool ShouldRunVelopack(IReadOnlyList<string> args, string appDirectory, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(fileExists);
        return IsHook(args) || fileExists(UpdateExePath(appDirectory));
    }
}
