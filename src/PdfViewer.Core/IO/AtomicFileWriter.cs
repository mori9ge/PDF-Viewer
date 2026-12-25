namespace PdfViewer.Core.IO;

/// <summary>
/// Writes a file so that the previous version is never damaged: the content goes into a temporary file in the same
/// directory (same volume), is flushed to disk, and only then replaces the target in one step
/// (<see cref="File.Replace(string, string, string?, bool)"/>, i.e. Win32 ReplaceFile; for a new file a move).
/// If writing fails or is canceled, the temporary file is deleted and the target is left exactly as it was.
/// </summary>
public static class AtomicFileWriter
{
    /// <summary>Marker in temporary file names (to find leftovers of a crashed save).</summary>
    public const string TempMarker = ".~pdfviewer-";

    /// <param name="targetPath">File to create or replace.</param>
    /// <param name="write">Writes the complete content into the stream (called on the calling thread).</param>
    /// <param name="check">Judges the finished temporary file (its path) before it replaces the target; if it throws, the target stays.</param>
    /// <param name="cancellationToken">Checked before replacing; also passed to <paramref name="write"/>.</param>
    public static void Write(string targetPath, Action<Stream, CancellationToken> write, Action<string> check, CancellationToken cancellationToken) =>
        WriteCore(targetPath, write, check, cancellationToken);

    /// <inheritdoc cref="Write(string, Action{Stream, CancellationToken}, Action{string}, CancellationToken)"/>
    public static void Write(string targetPath, Action<Stream, CancellationToken> write, CancellationToken cancellationToken = default) =>
        WriteCore(targetPath, write, null, cancellationToken);

    private static void WriteCore(string targetPath, Action<Stream, CancellationToken> write, Action<string>? check, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(targetPath);
        var directory = Path.GetDirectoryName(fullPath) ?? throw new ArgumentException("Kein Zielordner.", nameof(targetPath));
        var tempPath = Path.Combine(directory, Path.GetFileName(fullPath) + TempMarker + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.None))
            {
                write(stream, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            check?.Invoke(tempPath);
            cancellationToken.ThrowIfCancellationRequested();
            ReplaceWithRetry(tempPath, fullPath, cancellationToken);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>
    /// Swaps the finished temporary file in. A target that another process holds for a moment (a virus scanner checking
    /// the file just written, another instance saving the settings at the same time) makes ReplaceFile fail with a
    /// sharing violation or ERROR_UNABLE_TO_REMOVE_REPLACED; the swap is retried a few times (about 1.5 s in total). The
    /// target is never damaged meanwhile; if it stays locked, the error is reported.
    /// </summary>
    private static void ReplaceWithRetry(string tempPath, string fullPath, CancellationToken cancellationToken)
    {
        var delay = 50;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(fullPath))
                {
                    // ReplaceFile keeps the target's attributes, ACLs and creation time and swaps in one step.
                    File.Replace(tempPath, fullPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, fullPath);
                }

                RemoveReplaceBackups(fullPath); // left by an interrupted replace (this or a concurrent writer)

                return;
            }
            catch (IOException ex) when (attempt < MaxReplaceAttempts && IsTransientLock(ex))
            {
                cancellationToken.WaitHandle.WaitOne(delay);
                cancellationToken.ThrowIfCancellationRequested();
                delay *= 2;
            }
        }
    }

    private const int MaxReplaceAttempts = 6;

    /// <summary>
    /// Sharing/lock violation, "unable to remove replaced", "unable to move replacement" (1176, 1177: with 1177 the
    /// target was moved aside, so the next attempt moves the new file in) or "file exists" (a concurrent writer created
    /// the target).
    /// </summary>
    private static bool IsTransientLock(IOException ex) => (ex.HResult & 0xFFFF) is 32 or 33 or 1175 or 1176 or 1177 or 80 or 183;

    /// <summary>
    /// An interrupted ReplaceFile leaves the former target under a name like <c>file~RF1a2b.TMP</c> next to it; after a
    /// successful retry these are old versions and are deleted (files still in use are skipped).
    /// </summary>
    private static void RemoveReplaceBackups(string fullPath)
    {
        var directory = Path.GetDirectoryName(fullPath);
        if (directory is null)
        {
            return;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, Path.GetFileName(fullPath) + "~RF*.TMP"))
            {
                TryDelete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    /// <summary>Deletes leftovers of crashed saves next to <paramref name="targetPath"/> that are older than <paramref name="minAge"/>.</summary>
    public static int CleanUpLeftovers(string targetPath, TimeSpan minAge)
    {
        var fullPath = Path.GetFullPath(targetPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (directory is null || !Directory.Exists(directory))
        {
            return 0;
        }

        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(directory, Path.GetFileName(fullPath) + TempMarker + "*.tmp"))
        {
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) >= minAge && TryDelete(file))
            {
                removed++;
            }
        }

        return removed;
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
