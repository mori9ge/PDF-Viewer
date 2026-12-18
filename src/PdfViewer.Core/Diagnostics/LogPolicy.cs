namespace PdfViewer.Core.Diagnostics;

/// <summary>
/// What a build writes to the log and how it cleans an entry (decision 119). <see cref="Release"/>: only warnings and
/// errors of release-safe categories (<see cref="LogSanitizer.IsReleaseSafe"/>), directories removed from every entry.
/// <see cref="Debug"/>: everything with full paths. Both replace protected documents by their label and cut over-long
/// entries; passwords are never handed to the log in the first place (decision 93).
/// </summary>
public sealed class LogPolicy
{
    private LogPolicy(string name, string fileName, LogLevel minimumLevel, bool releaseCategoriesOnly, bool keepDirectories, bool fullUnhandledExceptions)
    {
        Name = name;
        FileName = fileName;
        MinimumLevel = minimumLevel;
        ReleaseCategoriesOnly = releaseCategoriesOnly;
        KeepDirectories = keepDirectories;
        FullUnhandledExceptions = fullUnhandledExceptions;
    }

    /// <summary>The policy of the release build.</summary>
    public static LogPolicy Release { get; } = new("release", "PdfViewer.log", LogLevel.Warning, releaseCategoriesOnly: true, keepDirectories: false, fullUnhandledExceptions: false);

    /// <summary>The policy of the debug build.</summary>
    public static LogPolicy Debug { get; } = new("debug", "PdfViewer.debug.log", LogLevel.Information, releaseCategoriesOnly: false, keepDirectories: true, fullUnhandledExceptions: true);

    public string Name { get; }

    /// <summary>
    /// Name of the log file in %TEMP% (decision 124): each build has its own, so the detailed debug log never ends up in
    /// the release log.
    /// </summary>
    public string FileName { get; }

    public LogLevel MinimumLevel { get; }

    /// <summary>Only categories the release build may write (<see cref="LogSanitizer.IsReleaseSafe"/>).</summary>
    public bool ReleaseCategoriesOnly { get; }

    /// <summary>Paths stay complete (false: only file names remain).</summary>
    public bool KeepDirectories { get; }

    /// <summary>
    /// Unhandled exceptions and failed background tasks (<see cref="AppLog.Unhandled"/>, decision 134) are written whole,
    /// with stack trace (debug); false: only type and cleaned message (<see cref="LogSanitizer.Summarize"/>, release).
    /// Explicit <see cref="AppLog.Error(string, Exception)"/> entries keep their stack trace either way.
    /// </summary>
    public bool FullUnhandledExceptions { get; }

    /// <summary>
    /// Whether <paramref name="line"/>, a line read from a log file, is something this policy could have written
    /// (decision 124): its level is not below <see cref="MinimumLevel"/> and, without <see cref="KeepDirectories"/>, it
    /// contains no directory. Continuation lines (stack traces, tables) have no level and are checked for directories
    /// only. A release log with a debug line in it is not the release build's and is deleted at the start.
    /// </summary>
    public bool CouldHaveWritten(string? line)
    {
        if (string.IsNullOrEmpty(line))
        {
            return true;
        }

        if (LogFile.TryReadLevel(line, out var level) && level < MinimumLevel)
        {
            return false;
        }

        return KeepDirectories || string.Equals(LogSanitizer.RemoveDirectories(line), line, StringComparison.Ordinal);
    }

    /// <summary>Whether an entry of this level and category is written at all (checked on the calling thread, cheap).</summary>
    public bool Allows(LogLevel level, LogCategory category) =>
        level >= MinimumLevel && (!ReleaseCategoriesOnly || LogSanitizer.IsReleaseSafe(category));

    /// <summary>
    /// The text that is written for <paramref name="message"/>: protected documents replaced by their label, then (release)
    /// directories removed, then cut to <paramref name="maxChars"/>.
    /// </summary>
    public string Prepare(string? message, IEnumerable<KeyValuePair<string, string>> protectedPaths, int maxChars = LogRotation.MaxEntryChars)
    {
        var text = LogSanitizer.Redact(message, protectedPaths);
        if (!KeepDirectories)
        {
            text = LogSanitizer.RemoveDirectories(text);
        }

        return LogSanitizer.Truncate(text, maxChars);
    }

    public override string ToString() => Name;
}
