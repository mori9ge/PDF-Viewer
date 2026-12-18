using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Scheduling;

/// <summary>Identifies a rendered thumbnail: page, bitmap size in device pixels and highlight revision (see <see cref="Rendering.TileKey"/>).</summary>
public readonly record struct ThumbnailKey(PageRef Page, int PixelWidth, int PixelHeight, long AnnotationRevision = 0)
{
    public long ByteSize => (long)PixelWidth * PixelHeight * 4;

    public override string ToString() => $"thumb {Page} {PixelWidth}x{PixelHeight}";
}

/// <summary>
/// Renders sidebar thumbnails with low priority: one worker, and every job first waits until
/// <paramref name="waitForPriorityWork"/> completes (the main view's tile scheduler is idle). Main view tiles
/// therefore always go first; thumbnails fill the gaps. Cancellation (fast scrolling in the sidebar) works like in
/// <see cref="JobScheduler{TKey, TRequest, TResult}"/>, also while a job is still waiting.
/// </summary>
public sealed class ThumbnailScheduler<TBitmap> : JobScheduler<ThumbnailKey, ThumbnailKey, TBitmap>
{
    /// <param name="render">Renders the thumbnail (worker thread).</param>
    /// <param name="completed">Receives finished thumbnails (worker thread).</param>
    /// <param name="waitForPriorityWork">Returns a task that completes when higher-priority work is done.</param>
    /// <param name="failed">Receives render failures.</param>
    public ThumbnailScheduler(
        Func<ThumbnailKey, CancellationToken, TBitmap> render,
        Action<ThumbnailKey, TBitmap> completed,
        Func<Task> waitForPriorityWork,
        Action<ThumbnailKey, Exception>? failed = null)
        : base((key, ct) => RenderAfterPriorityWork(key, render, waitForPriorityWork, ct), completed, maxConcurrency: 1, failed)
    {
    }

    /// <summary>Makes the scheduler work on exactly these thumbnails; everything else is canceled.</summary>
    public void Update(IEnumerable<(ThumbnailKey Key, double Priority)> wanted) =>
        SetWanted(wanted.Select(w => (w.Key, w.Key, w.Priority)));

    private static TBitmap RenderAfterPriorityWork(ThumbnailKey key, Func<ThumbnailKey, CancellationToken, TBitmap> render, Func<Task> waitForPriorityWork, CancellationToken ct)
    {
        // Re-check after waiting: new main-view work may have arrived while this job was waking up.
        for (var round = 0; round < 3; round++)
        {
            var wait = waitForPriorityWork();
            if (wait.IsCompleted)
            {
                break;
            }

            wait.Wait(ct);
        }

        ct.ThrowIfCancellationRequested();
        return render(key, ct);
    }
}
