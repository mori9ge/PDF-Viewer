using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>The log file of this build (decisions 119, 124), for the app and for an install hook that has an error to report.</summary>
internal static class ProcessLog
{
    public static LogFile Create(LogFileOptions? options = null)
    {
#if DEBUG
        var policy = LogPolicy.Debug;
#else
        var policy = LogPolicy.Release;
#endif
        return new LogFile(LogFile.DefaultPathFor(policy), policy, options: options);
    }
}
