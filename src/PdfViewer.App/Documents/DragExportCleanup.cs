using System.Diagnostics;
using System.IO;
using PdfViewer.Core.IO;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Documents;

/// <summary>
/// Deletes the temporary files of page drags (decision 115) instead of keeping them until the program ends: a file
/// nobody took (drag canceled or dropped nowhere) right after the drag; a dropped file after <see cref="Grace"/>,
/// because Explorer copies it on its own thread after the drop has returned (retried while it is still in use); every
/// file of a document at the latest when the document is closed. What cannot be deleted then (still being copied) goes
/// at exit or the next start (<see cref="AppTempFolder.CleanUp"/>). One registry for the process (all windows).
/// </summary>
internal static class DragExportCleanup
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, HashSet<string>> FoldersBySession = new(StringComparer.Ordinal);

    /// <summary>Time a drop target gets to copy a dropped file before it is deleted (tests shorten it).</summary>
    internal static TimeSpan Grace { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How often a delayed deletion is tried (each after <see cref="Grace"/>) while the file is in use.</summary>
    internal static int Attempts { get; set; } = 5;

    /// <summary>A drag export of the session with this token was written into <paramref name="file"/>'s own folder.</summary>
    public static void Register(string sessionToken, string file)
    {
        var folder = Path.GetDirectoryName(file);
        if (folder is null)
        {
            return;
        }

        lock (Gate)
        {
            if (!FoldersBySession.TryGetValue(sessionToken, out var folders))
            {
                FoldersBySession[sessionToken] = folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            folders.Add(folder);
        }
    }

    /// <summary>The drag of <paramref name="file"/> ended; <paramref name="dropped"/>: a target accepted it.</summary>
    public static void DragEnded(string sessionToken, string? file, bool dropped)
    {
        var folder = file is null ? null : Path.GetDirectoryName(file);
        if (folder is null || !IsRegistered(sessionToken, folder))
        {
            return;
        }

        if (!dropped && TryDelete(sessionToken, folder))
        {
            return;
        }

        DeleteLaterAsync(sessionToken, folder).Forget("drag export cleanup");
    }

    /// <summary>The document closed: its drag exports go now (in use: at exit or the next start).</summary>
    public static void SessionClosed(string sessionToken)
    {
        List<string> folders;
        lock (Gate)
        {
            if (!FoldersBySession.TryGetValue(sessionToken, out var set))
            {
                return;
            }

            folders = set.ToList();
        }

        foreach (var folder in folders)
        {
            if (!TryDelete(sessionToken, folder))
            {
                AppLog.Warning(LogCategory.Document, $"drag export: {folder} still in use when its document closed; removed at exit or next start");
            }
        }

        lock (Gate)
        {
            FoldersBySession.Remove(sessionToken); // the rest is AppTempFolder.CleanUp's
        }
    }

    /// <summary>Folders of drag exports of the session that still wait for deletion (tests).</summary>
    internal static IReadOnlyList<string> PendingFor(string sessionToken)
    {
        lock (Gate)
        {
            return FoldersBySession.TryGetValue(sessionToken, out var set) ? set.ToList() : Array.Empty<string>();
        }
    }

    private static async Task DeleteLaterAsync(string sessionToken, string folder)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            await Task.Delay(Grace).ConfigureAwait(false);
            if (!IsRegistered(sessionToken, folder) || TryDelete(sessionToken, folder))
            {
                return; // deleted (here or when the document closed)
            }
        }

        AppLog.Warning(LogCategory.Document, $"drag export: {folder} still in use; removed at exit or next start");
    }

    private static bool IsRegistered(string sessionToken, string folder)
    {
        lock (Gate)
        {
            return FoldersBySession.TryGetValue(sessionToken, out var set) && set.Contains(folder);
        }
    }

    private static bool TryDelete(string sessionToken, string folder)
    {
        if (!AppTempFolder.TryDeleteFolder(folder))
        {
            return false;
        }

        lock (Gate)
        {
            if (FoldersBySession.TryGetValue(sessionToken, out var set))
            {
                set.Remove(folder);
                if (set.Count == 0)
                {
                    FoldersBySession.Remove(sessionToken);
                }
            }
        }

        AppLog.Info(LogCategory.Document, $"drag export: {folder} deleted");
        return true;
    }
}
