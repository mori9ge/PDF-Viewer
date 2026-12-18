using System.IO;
using System.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// Tests that read the process log (<see cref="AppLog"/> is one per process) run alone, so no other test starts, stops or
/// fills the log meanwhile.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AppLogTestGroup
{
    public const string Name = "AppLog (not parallel)";
}

/// <summary>
/// Sends <see cref="AppLog"/> to a log file in a folder of its own for the duration of a test (decision 119), with the
/// policy of a build; <see cref="Text"/> waits for the writer and returns all files of the log.
/// </summary>
internal sealed class LogCapture : IDisposable
{
    public LogCapture(LogPolicy policy, LogFileOptions? options = null)
    {
        Folder = Path.Combine(Path.GetTempPath(), "PdfViewerLog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        File = new LogFile(System.IO.Path.Combine(Folder, "PdfViewer.log"), policy, options: options);
        AppLog.Start(File);
    }

    public string Folder { get; }

    public LogFile File { get; }

    /// <summary>The text of every file of the log (oldest archive first).</summary>
    public string Text()
    {
        Assert.True(AppLog.Flush(TimeSpan.FromSeconds(10)), "log not written in time");
        var text = new StringBuilder();
        foreach (var file in LogRotation.AllFiles(File.Path, 5).Reverse())
        {
            if (System.IO.File.Exists(file))
            {
                // Background work may log on: the writer opens the file again at any time, so share it for writing (decision 137).
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                text.Append(reader.ReadToEnd());
            }
        }

        return text.ToString();
    }

    public void Dispose()
    {
        AppLog.Stop(TimeSpan.FromSeconds(10));
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
            // a virus scanner may still hold a file; the folder is in %TEMP%
        }
    }
}
