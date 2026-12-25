using System.Diagnostics;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Core.IO;

/// <summary>What the cleanup of the temp folder does with one entry it finds (decision 116).</summary>
public enum TempEntryAction
{
    /// <summary>An ordinary file: delete it.</summary>
    DeleteFile,

    /// <summary>An ordinary folder: clean its contents, then remove it if empty.</summary>
    Descend,

    /// <summary>
    /// A reparse point (junction, symbolic link, mount point, cloud placeholder): left alone. Never followed, never
    /// changed (setting attributes on a link changes its target), never deleted through.
    /// </summary>
    Skip,
}

/// <summary>
/// The application's own folder for temporary files (<c>%TEMP%\PdfViewer\Work</c>): PDFs created for dragging pages to
/// Explorer, images pasted from the clipboard (printing needs no file any more, decision 175). Each use gets its own subfolder, so file names can stay
/// readable without colliding. A drag export goes after its drag or when its document closes;
/// whatever is left is cleaned up when the application starts and when it exits.
/// <para>
/// Cleaning never leaves the folder (decision 116): reparse points below it are skipped (<see cref="Classify"/>), and if
/// the folder itself or one of the app's folders above it is a reparse point, nothing is deleted at all.
/// </para>
/// </summary>
public sealed class AppTempFolder
{
    private static readonly EnumerationOptions OneLevel = new()
    {
        RecurseSubdirectories = false,
        AttributesToSkip = 0,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
    };

    public AppTempFolder(string? root = null) =>
        Root = root ?? Path.Combine(Path.GetTempPath(), "PdfViewer", "Work");

    public static AppTempFolder Default { get; } = new();

    public string Root { get; }

    /// <summary>Creates a new, empty subfolder, e.g. <c>drag-20261118-143005-1a2b3c4d</c>.</summary>
    public string CreateSubfolder(string prefix)
    {
        var path = Path.Combine(Root, $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..8]}");
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>The cleanup's decision for one entry, from its own attributes (not those of a link's target).</summary>
    public static TempEntryAction Classify(FileAttributes attributes) =>
        (attributes & FileAttributes.ReparsePoint) != 0 ? TempEntryAction.Skip
        : (attributes & FileAttributes.Directory) != 0 ? TempEntryAction.Descend
        : TempEntryAction.DeleteFile;

    /// <summary>
    /// Whether a folder may be cleaned, from the attributes of the folder and of the app's folders above it (null for
    /// one that does not exist): not if any of them is a reparse point, because cleaning it would delete in its target.
    /// </summary>
    public static bool MayClean(IEnumerable<FileAttributes?> folderAndParents)
    {
        ArgumentNullException.ThrowIfNull(folderAndParents);
        return folderAndParents.All(a => a is not { } attributes || Classify(attributes) != TempEntryAction.Skip);
    }

    /// <summary>
    /// Deletes everything below <see cref="Root"/>, without following junctions or symbolic links. Files still in use
    /// (e.g. being copied) are skipped; returns the number of deleted files.
    /// </summary>
    public int CleanUp()
    {
        if (!Directory.Exists(Root))
        {
            return 0;
        }

        if (!MayClean(RootAndAppParents()))
        {
            AppLog.Warning(LogCategory.Document, $"temp: {Root} or a folder above it is a junction or link; not cleaned");
            return 0;
        }

        var deleted = 0;
        CleanContents(Root, ref deleted);
        return deleted;
    }

    /// <summary>
    /// Deletes one subfolder made by <see cref="CreateSubfolder"/> with everything in it, without following junctions
    /// or symbolic links; false if something is still in use or was skipped (it goes at the next <see cref="CleanUp"/>).
    /// A missing folder counts as deleted.
    /// </summary>
    public static bool TryDeleteFolder(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (AttributesOf(folder) is not { } attributes)
        {
            return true;
        }

        if (Classify(attributes) != TempEntryAction.Descend)
        {
            AppLog.Warning(LogCategory.Document, $"temp: {folder} is no ordinary folder; left alone");
            return false;
        }

        var deleted = 0;
        CleanContents(folder, ref deleted);
        return TryRemoveEmptyFolder(folder);
    }

    /// <summary>A file name without characters Windows does not allow, trimmed to a sane length.</summary>
    public static string SafeFileName(string name, int maxLength = 120)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var safe = new string(chars).Trim().TrimEnd('.');
        if (safe.Length == 0)
        {
            safe = "Dokument";
        }

        return safe.Length > maxLength ? safe[..maxLength] : safe;
    }

    /// <summary>
    /// The root and its parents up to the system temp folder (exclusive), e.g. <c>Work</c> and <c>PdfViewer</c>; for a
    /// root elsewhere (tests) the root and its parent.
    /// </summary>
    private IEnumerable<FileAttributes?> RootAndAppParents()
    {
        var system = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        var current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Root));
        var inSystemTemp = current.StartsWith(system + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        for (var level = 0; current is not null; level++)
        {
            if (inSystemTemp ? string.Equals(current, system, StringComparison.OrdinalIgnoreCase) : level == 2)
            {
                yield break;
            }

            yield return AttributesOf(current);
            current = Path.GetDirectoryName(current);
        }
    }

    /// <summary>
    /// Cleans one folder level by level. Each entry is judged by its own attributes as listed; a folder is looked at
    /// again right before it is entered, so one that became a link meanwhile is not followed.
    /// </summary>
    private static void CleanContents(string folder, ref int deleted)
    {
        List<FileSystemInfo> entries;
        try
        {
            entries = new DirectoryInfo(folder).EnumerateFileSystemInfos("*", OneLevel).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // gone or not readable: next time
        }

        foreach (var entry in entries)
        {
            switch (Classify(entry.Attributes))
            {
                case TempEntryAction.Skip:
                    AppLog.Warning(LogCategory.Document, $"temp: {entry.FullName} is a junction or link; skipped");
                    break;
                case TempEntryAction.Descend:
                    if (AttributesOf(entry.FullName) is { } now && Classify(now) == TempEntryAction.Descend)
                    {
                        CleanContents(entry.FullName, ref deleted);
                        TryRemoveEmptyFolder(entry.FullName);
                    }

                    break;
                default:
                    if (TryDeleteFile(entry))
                    {
                        deleted++;
                    }

                    break;
            }
        }
    }

    private static bool TryDeleteFile(FileSystemInfo file)
    {
        try
        {
            if ((file.Attributes & FileAttributes.ReadOnly) != 0)
            {
                file.Attributes &= ~FileAttributes.ReadOnly; // an ordinary file (no link): its own attributes
            }

            file.Delete();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // in use: next time
        }
    }

    /// <summary>Removes an empty folder (never recursively: a folder that is not empty stays).</summary>
    private static bool TryRemoveEmptyFolder(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: false);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // not empty (a file in use or a skipped link): next time
        }
    }

    private static FileAttributes? AttributesOf(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path); // of the entry itself, also for a link
            return attributes;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return FileAttributes.ReparsePoint; // unknown: treat it like a link (never cleaned)
        }
    }
}
