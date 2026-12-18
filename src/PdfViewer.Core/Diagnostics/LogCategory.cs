namespace PdfViewer.Core.Diagnostics;

/// <summary>Severity of a log entry (decision 119). The release build writes only <see cref="Warning"/> and <see cref="Error"/>.</summary>
public enum LogLevel
{
    /// <summary>Timings, counts and states for development (debug build only).</summary>
    Information,

    /// <summary>Something failed and the program went on (a page, a file, a printer).</summary>
    Warning,

    /// <summary>An operation the user started failed, or an unexpected exception.</summary>
    Error,
}

/// <summary>
/// What user content a log entry may carry (decision 119). The category decides whether the release build writes the
/// entry at all (<see cref="LogSanitizer.IsReleaseSafe"/>); every written entry is cleaned the same way whatever its
/// category (directories removed, protected documents replaced), so a wrong category never leaks a path.
/// </summary>
public enum LogCategory
{
    /// <summary>No user content: counts, timings, states, page numbers, error types.</summary>
    General,

    /// <summary>File or document names and paths, tab names, window titles, printer names.</summary>
    Document,

    /// <summary>Exception messages and stack traces (they may contain paths).</summary>
    Exception,

    /// <summary>Search terms typed by the user. Never in the release log.</summary>
    SearchTerm,

    /// <summary>Text of a page (F4 character table). Never in the release log.</summary>
    PageText,

    /// <summary>Input and drag-and-drop traces (diagnostic switches). Never in the release log.</summary>
    InputTrace,
}
