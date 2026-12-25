using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// The worker for the next document (decision 168). One is started with the app, so the first file does not wait for a process
/// start; it belongs to the first document that is opened. No other worker runs ahead: every process belongs to an open
/// document, and closing the last tab leaves none behind.
/// </summary>
public static class WorkerPool
{
    private static readonly object Gate = new();
    private static Task<WorkerConnection>? _waiting;
    private static bool _stopped;

    /// <summary>Starts the first worker in the background. A failure shows when a file is opened.</summary>
    public static void Prepare()
    {
        lock (Gate)
        {
            if (!_stopped)
            {
                _waiting ??= Task.Run(static () => WorkerConnection.Start());
            }
        }
    }

    /// <summary>The prepared worker, or a new one.</summary>
    /// <exception cref="SandboxStartException">No worker could be started.</exception>
    internal static WorkerConnection Take()
    {
        Task<WorkerConnection>? waiting;
        lock (Gate)
        {
            waiting = _waiting;
            _waiting = null;
        }

        if (waiting is not null)
        {
            try
            {
                var prepared = waiting.GetAwaiter().GetResult();
                if (prepared.IsAlive)
                {
                    return prepared;
                }

                prepared.Dispose();
            }
            catch (SandboxStartException)
            {
                // tried again right now, with a message if it fails again
            }
        }

        return WorkerConnection.Start();
    }

    /// <summary>The app ends: an unused worker goes too (Windows would end it with the app anyway).</summary>
    public static void Stop()
    {
        Task<WorkerConnection>? waiting;
        lock (Gate)
        {
            _stopped = true;
            waiting = _waiting;
            _waiting = null;
        }

        waiting?.ContinueWith(
            static t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    t.Result.Dispose();
                }
                else
                {
                    _ = t.Exception; // it never started
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default).Forget("end prepared PDF worker");
    }
}
