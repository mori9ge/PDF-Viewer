namespace PdfViewer.Core.Diagnostics;

/// <summary>One step of a rotation: delete <see cref="From"/> (when <see cref="To"/> is null) or move it to <see cref="To"/>.</summary>
public readonly record struct LogFileStep(string From, string? To);

/// <summary>
/// When and how the log file rotates (decision 119), pure logic without I/O. The log is <c>PdfViewer.log</c>; when the
/// next entry would make it larger than <see cref="MaxFileBytes"/>, it becomes <c>PdfViewer.1.log</c>, the former
/// <c>.1</c> becomes <c>.2</c> and the oldest is deleted. At most <see cref="MaxArchives"/> old files plus the current
/// one exist, so the log never takes more than three megabytes.
/// </summary>
public static class LogRotation
{
    /// <summary>
    /// Size limit of one log file: 1 MiB. The release log holds only warnings and errors, a few hundred bytes each, so
    /// one file covers thousands of entries; the debug log (timings of every search, tile, tab switch) fills it in a
    /// long session, and the archives keep the run before.
    /// </summary>
    public const long MaxFileBytes = 1024 * 1024;

    /// <summary>Old files kept besides the current one (two: the session before is still there after a restart).</summary>
    public const int MaxArchives = 2;

    /// <summary>
    /// Longest entry in characters (16,384, at most 48 KiB in UTF-8): a full stack trace fits; a larger entry is cut
    /// (<see cref="LogSanitizer.Truncate"/>), so a single entry can never exceed the file limit.
    /// </summary>
    public const int MaxEntryChars = 16 * 1024;

    /// <summary>
    /// Whether the file must rotate before <paramref name="appendBytes"/> more bytes are written to a file of
    /// <paramref name="currentBytes"/>: yes when it would grow beyond <paramref name="maxBytes"/>. An empty file never
    /// rotates (an entry larger than the limit is cut before, see <see cref="MaxEntryChars"/>).
    /// </summary>
    public static bool ShouldRotate(long currentBytes, long appendBytes, long maxBytes = MaxFileBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(currentBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(appendBytes);
        return currentBytes > 0 && currentBytes + appendBytes > maxBytes;
    }

    /// <summary>
    /// Path of old file <paramref name="number"/> (1 = newest): <c>dir\PdfViewer.log</c> → <c>dir\PdfViewer.1.log</c>.
    /// </summary>
    public static string ArchivePath(string path, int number)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        var directory = Path.GetDirectoryName(path) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(path) + "." + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + Path.GetExtension(path);
        return Path.Combine(directory, name);
    }

    /// <summary>All files of the log: the current one first, then the archives from newest to oldest.</summary>
    public static IReadOnlyList<string> AllFiles(string path, int archives = MaxArchives)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(archives);
        var files = new List<string>(archives + 1) { path };
        for (var i = 1; i <= archives; i++)
        {
            files.Add(ArchivePath(path, i));
        }

        return files;
    }

    /// <summary>
    /// The steps of one rotation, in order: delete the oldest archive, move every archive one number up, move the
    /// current file to <c>.1</c>. With no archives the current file is only deleted.
    /// </summary>
    public static IReadOnlyList<LogFileStep> Plan(string path, int archives = MaxArchives)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(archives);
        if (archives == 0)
        {
            return new[] { new LogFileStep(path, null) };
        }

        var steps = new List<LogFileStep>(archives + 1) { new(ArchivePath(path, archives), null) };
        for (var i = archives - 1; i >= 1; i--)
        {
            steps.Add(new LogFileStep(ArchivePath(path, i), ArchivePath(path, i + 1)));
        }

        steps.Add(new LogFileStep(path, ArchivePath(path, 1)));
        return steps;
    }
}
