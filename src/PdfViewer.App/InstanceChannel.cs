using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Single instance (phase I5.5, decision 64): a second start hands its files to the running instance over a named pipe
/// and ends; the running instance opens them by the open setting (tab or window). The pipe is per user
/// (<see cref="PipeOptions.CurrentUserOnly"/>) and per session. If anything goes wrong (no instance, timeout, the
/// instance does not answer), the second start simply opens its files itself. <c>PDFVIEWER_MULTI_INSTANCE=1</c> turns
/// this off (every start is its own process, as before).
/// </summary>
internal static partial class InstanceChannel
{
    private const string Hello = "PDFVIEWER-OPEN-1";
    private const string Ok = "OK";
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(3);
    private static CancellationTokenSource? _server;

    private static string PipeName => PipeNameForTest ?? $"PdfViewer.{Environment.UserDomainName}.{Environment.UserName}.{Process.GetCurrentProcess().SessionId}";

    /// <summary>Own pipe name for tests (never talk to a PdfViewer the developer has open).</summary>
    internal static string? PipeNameForTest { get; set; }

    /// <summary>Single instance is off for this start (environment variable).</summary>
    public static bool Disabled => Environment.GetEnvironmentVariable("PDFVIEWER_MULTI_INSTANCE") == "1";

    /// <summary>
    /// Second start: sends the files (absolute paths; none = "open a window") to a running instance. True when that
    /// instance confirmed; then this process ends.
    /// </summary>
    public static bool TrySend(IReadOnlyList<string> files)
    {
        if (Disabled)
        {
            return false;
        }

        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect((int)ConnectTimeout.TotalMilliseconds);
            _ = AllowSetForegroundWindow(-1); // the running instance may bring its window to the front
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
            writer.WriteLine(Hello);
            foreach (var file in files)
            {
                writer.WriteLine(Path.GetFullPath(file));
            }

            writer.WriteLine();
            var answer = reader.ReadLineAsync().WaitAsync(AnswerTimeout).GetAwaiter().GetResult();
            AppLog.Info(LogCategory.General, $"instance: {files.Count} file(s) handed to the running instance: {answer}");
            return answer == Ok;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            AppLog.Info(LogCategory.General, $"instance: no running instance takes the files ({ex.GetType().Name}); opening here");
            return false;
        }
    }

    /// <summary>First start: listens for later starts. <paramref name="open"/> runs on a worker thread (dispatch to the UI).</summary>
    public static void StartServer(Action<IReadOnlyList<string>> open)
    {
        if (Disabled || _server is not null)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _server = cts;
        BackgroundTasks.Run(() => ServeAsync(open, cts.Token), "instance pipe server");
    }

    public static void StopServer()
    {
        _server?.Cancel();
        _server = null;
    }

    private static async Task ServeAsync(Action<IReadOnlyList<string>> open, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(ct);
                using var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
                if (await reader.ReadLineAsync(ct) != Hello)
                {
                    continue;
                }

                var files = new List<string>();
                while (await reader.ReadLineAsync(ct) is { Length: > 0 } line && files.Count < 1000)
                {
                    files.Add(line);
                }

                open(files);
                await writer.WriteLineAsync(Ok.AsMemory(), ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException ex)
            {
                // Another instance owns the pipe name (started at the same moment) or the client went away.
                AppLog.Info(LogCategory.General, $"instance: pipe: {ex.Message}");
                if (ex.HResult == unchecked((int)0x800700E7))
                {
                    return; // ERROR_PIPE_BUSY: not the first instance; it serves alone
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                AppLog.Warning(LogCategory.Exception, $"instance: pipe not available: {ex.Message}");
                return;
            }
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);
}
