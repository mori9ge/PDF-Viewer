namespace PdfViewer.Core.Diagnostics;

/// <summary>
/// The log of the process (decisions 119, 120): every part (Core, Pdfium, App) writes here with a level and a
/// <see cref="LogCategory"/> that says what user content the text may carry. The App starts it with the policy of its
/// build (<see cref="LogPolicy.Release"/> or <see cref="LogPolicy.Debug"/>); without <see cref="Start"/> (unit tests,
/// library use) nothing is written. Every method returns at once and never throws: the text is queued, cleaned and
/// written by the background thread of <see cref="LogFile"/>. Passwords are never passed here (decision 93).
/// </summary>
public static class AppLog
{
    private static volatile LogFile? _file;

    /// <summary>The current log file, or null when logging is off.</summary>
    public static LogFile? File => _file;

    /// <summary>Uses <paramref name="file"/> from now on; a previous file is flushed and closed.</summary>
    public static void Start(LogFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var previous = Interlocked.Exchange(ref _file, file);
        if (previous is not null && !ReferenceEquals(previous, file))
        {
            previous.Dispose();
        }
    }

    /// <summary>Writes what is queued (at most <paramref name="timeout"/>) and stops logging.</summary>
    public static void Stop(TimeSpan timeout)
    {
        var file = Interlocked.Exchange(ref _file, null);
        if (file is not null)
        {
            file.Flush(timeout);
            file.Dispose();
        }
    }

    /// <summary>Waits until everything queued is written (exit, unhandled exception, tests).</summary>
    public static bool Flush(TimeSpan timeout) => _file?.Flush(timeout) ?? true;

    /// <summary>
    /// Whether an entry of this level and category would be written. Check it before building an expensive text (the
    /// F4 character table), so the release build does not even create it.
    /// </summary>
    public static bool IsEnabled(LogLevel level, LogCategory category) => _file is { } f && f.Policy.Allows(level, category);

    /// <summary>Timings, counts, states (debug build only).</summary>
    public static void Info(LogCategory category, string message) => _file?.Enqueue(LogLevel.Information, category, message);

    public static void Warning(LogCategory category, string message) => _file?.Enqueue(LogLevel.Warning, category, message);

    public static void Error(LogCategory category, string message) => _file?.Enqueue(LogLevel.Error, category, message);

    /// <summary>An error with the complete exception (type, message, stack trace; directories are removed in release).</summary>
    public static void Error(string message, Exception exception) =>
        _file?.Enqueue(LogLevel.Error, LogCategory.Exception, message, exception);

    /// <summary>
    /// An unhandled exception or a failed background task (decision 134): the debug build writes the whole exception
    /// with stack trace, the release build only type and cleaned message (<see cref="LogPolicy.FullUnhandledExceptions"/>,
    /// <see cref="LogSanitizer.Summarize"/>). <paramref name="message"/> is a fixed English text without user content.
    /// </summary>
    public static void Unhandled(string message, Exception exception)
    {
        if (_file is not { } file)
        {
            return;
        }

        if (file.Policy.FullUnhandledExceptions)
        {
            file.Enqueue(LogLevel.Error, LogCategory.Exception, message, exception);
        }
        else if (file.Policy.Allows(LogLevel.Error, LogCategory.Exception))
        {
            file.Enqueue(LogLevel.Error, LogCategory.Exception, message + ": " + LogSanitizer.Summarize(exception));
        }
    }

    /// <summary>The documents whose names never reach the log (<see cref="ProtectedDocuments.Shared"/>).</summary>
    public static ProtectedDocuments Protected => ProtectedDocuments.Shared;
}
