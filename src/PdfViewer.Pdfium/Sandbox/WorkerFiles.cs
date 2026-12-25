using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// Makes the program files readable for the worker (decision 166). An app container reads only files whose access list names it;
/// folders in the user's profile (setup, unpacked ZIP) do not. The app adds an entry "read and execute" for exactly this container to
/// the eight files of the worker, never to the folder: a ZIP may have been unpacked right into "Downloads", and nothing else there is
/// the worker's business. Where it may not change the access list (folder of an administrator, network
/// drive), the worker's few files are copied into <c>%LOCALAPPDATA%\PdfViewer\Worker</c> and started from there.
/// </summary>
internal static class WorkerFiles
{
    public const string ExeName = "PdfViewer.Worker.exe";

    /// <summary>What the worker needs besides the .NET runtime.</summary>
    internal static readonly string[] Names =
    {
        ExeName, "PdfViewer.Worker.dll", "PdfViewer.Worker.deps.json", "PdfViewer.Worker.runtimeconfig.json", "PdfViewer.Core.dll", "PdfViewer.Pdfium.dll", "PDFiumCore.dll",
    };

    /// <summary>Windows gives every restricted app container (LPAC) read access through this group, e.g. in "Program Files".</summary>
    private static readonly SecurityIdentifier AllRestrictedPackages = new("S-1-15-2-2");

    private static readonly object Gate = new();
    private static readonly Dictionary<string, string> Prepared = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Folder for the copies.</summary>
    public static string CopyFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PdfViewer", "Worker");

    /// <summary>The folder to start the worker from, readable for <paramref name="container"/>. Checked once per process.</summary>
    /// <exception cref="SandboxStartException">Files are missing, or neither way works.</exception>
    public static string Prepare(string programFolder, SecurityIdentifier container)
    {
        lock (Gate)
        {
            if (Prepared.TryGetValue(programFolder, out var known) && File.Exists(Path.Combine(known, ExeName)))
            {
                return known;
            }

            var folder = PrepareCore(programFolder, container, CopyFolder);
            GrantRuntime(container);
            return Prepared[programFolder] = folder;
        }
    }

    internal static string PrepareCore(string programFolder, SecurityIdentifier container, string copyFolder)
    {
        var missing = Names.FirstOrDefault(n => !File.Exists(Path.Combine(programFolder, n)));
        if (missing is not null || NativeLibrary(programFolder) is not { } native)
        {
            throw new SandboxStartException("worker file missing", SandboxNative.ErrorFileNotFound);
        }

        var files = Names.Select(n => Path.Combine(programFolder, n)).Append(native).ToList();
        try
        {
            if (Grant(files, container))
            {
                return programFolder;
            }
        }
        catch (SystemException ex) // no right to change it, no access lists on this drive
        {
            AppLog.Warning(LogCategory.General, $"sandbox: program folder not readable for the worker ({ex.GetType().Name}); its files are copied");
        }

        try
        {
            return Copy(files, container, copyFolder);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new SandboxStartException("worker files not readable", ex.HResult, ex);
        }
    }

    /// <summary>The PDFium library as the build puts it: next to the program (published) or in the runtimes folder.</summary>
    internal static string? NativeLibrary(string folder)
    {
        var candidates = new[]
        {
            Path.Combine(folder, "pdfium.dll"),
            Path.Combine(folder, "runtimes", RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "win-arm64" : Environment.Is64BitProcess ? "win-x64" : "win-x86", "native", "pdfium.dll"),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>True if every file is readable for the container; adds the entry to those that are not.</summary>
    private static bool Grant(List<string> files, SecurityIdentifier container)
    {
        foreach (var file in files.Where(f => !IsReadable(f, container)).Select(f => new FileInfo(f)))
        {
            var security = file.GetAccessControl(AccessControlSections.Access);
            security.AddAccessRule(new FileSystemAccessRule(container, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            file.SetAccessControl(security);
        }

        return files.TrueForAll(f => IsReadable(f, container));
    }

    /// <summary>The access list lets the container (or every restricted container) read and execute the file.</summary>
    internal static bool IsReadable(string file, SecurityIdentifier container)
    {
        var rules = new FileInfo(file).GetAccessControl(AccessControlSections.Access).GetAccessRules(true, true, typeof(SecurityIdentifier));
        return rules.Cast<FileSystemAccessRule>().Any(r => r.AccessControlType == AccessControlType.Allow
            && (r.IdentityReference.Equals(container) || r.IdentityReference.Equals(AllRestrictedPackages))
            && (r.FileSystemRights & FileSystemRights.ReadAndExecute) == FileSystemRights.ReadAndExecute);
    }

    /// <summary>
    /// Copies the files into a folder of their own, named after their sizes and times, so another version gets another folder; older
    /// ones are removed. Written under a temporary name first: a folder with the final name is always complete.
    /// </summary>
    private static string Copy(List<string> files, SecurityIdentifier container, string copyFolder)
    {
        var stamp = string.Join("|", files.Select(f => new FileInfo(f)).Select(f => FormattableString.Invariant($"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}")));
        var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stamp)))[..16];
        var target = Path.Combine(copyFolder, name);
        if (!Directory.Exists(target))
        {
            var temporary = target + "." + Guid.NewGuid().ToString("N")[..8];
            Directory.CreateDirectory(temporary);
            foreach (var file in files)
            {
                File.Copy(file, Path.Combine(temporary, Path.GetFileName(file)));
            }

            try
            {
                Directory.Move(temporary, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                Directory.Delete(temporary, recursive: true); // another start was faster
            }
        }

        var copies = files.Select(f => Path.Combine(target, Path.GetFileName(f))).ToList();
        if (!Grant(copies, container))
        {
            throw new IOException("The copied worker files are not readable for the worker.");
        }

        RemoveOlder(copyFolder, target);
        return target;
    }

    private static void RemoveOlder(string copyFolder, string current)
    {
        foreach (var folder in Directory.GetDirectories(copyFolder).Where(d => !string.Equals(d, current, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // still used by another instance; removed next time
            }
        }
    }

    /// <summary>
    /// The .NET runtime the app itself runs on. "Program Files" is readable for every container; a runtime installed in the user's own
    /// folder gets an inheritable entry on its dotnet folder, which holds nothing else. A failure shows when the worker starts.
    /// </summary>
    private static void GrantRuntime(SecurityIdentifier container)
    {
        try
        {
            var library = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "System.Private.CoreLib.dll");
            if (File.Exists(library) && !IsReadable(library, container) && File.Exists(Path.Combine(RuntimeRoot, "dotnet.exe")))
            {
                var root = new DirectoryInfo(RuntimeRoot);
                var security = root.GetAccessControl(AccessControlSections.Access);
                security.AddAccessRule(new FileSystemAccessRule(container, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                root.SetAccessControl(security);
            }
        }
        catch (SystemException ex)
        {
            AppLog.Warning(LogCategory.General, $"sandbox: .NET runtime not readable for the worker ({ex.GetType().Name})");
        }
    }

    /// <summary>The dotnet folder: …\dotnet\shared\Microsoft.NETCore.App\10.0.x\ of the running runtime.</summary>
    public static string RuntimeRoot => Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));

    /// <summary>Uninstalling: the copies go (the entries of the program files go with the files).</summary>
    public static void RemoveCopies()
    {
        if (Directory.Exists(CopyFolder))
        {
            Directory.Delete(CopyFolder, recursive: true);
        }
    }
}
