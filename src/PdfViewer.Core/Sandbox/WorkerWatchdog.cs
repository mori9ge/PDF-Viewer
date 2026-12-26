namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Time limits of a worker (decision 165). The worker works through its requests one after another, so what counts is the time
/// without any answer while requests are waiting, not the age of a single request. Pure logic on a clock given in; not
/// thread-safe, the owner locks.
/// </summary>
public sealed class WorkerWatchdog
{
    /// <summary>Starting: also when a virus scanner reads the files for the first time.</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);

    /// <summary>Opening and page sizes: measured 15 s for a million pages (decision 107).</summary>
    public static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(180);

    /// <summary>One tile, page text, outline.</summary>
    public static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(60);

    /// <summary>Assembling: a single PDFium call (importing all pages of a source) reports nothing meanwhile. The user can cancel.</summary>
    public static readonly TimeSpan AssembleLimit = TimeSpan.FromSeconds(300);

    /// <summary>Drawing a page for the printer, at its full resolution; it reports nothing meanwhile. The user can cancel.</summary>
    public static readonly TimeSpan PrintLimit = TimeSpan.FromSeconds(180);

    /// <summary>A longer gap between two checks means the computer slept or the process was stopped: it does not count.</summary>
    public static readonly TimeSpan MaxCheckGap = TimeSpan.FromSeconds(5);

    private readonly Dictionary<int, TimeSpan> _limits = new();
    private TimeSpan _lastProgress;
    private TimeSpan _lastCheck;

    /// <summary>Requests without an answer.</summary>
    public int Waiting => _limits.Count;

    /// <summary>Replaces the limits (tests).</summary>
    public TimeSpan? LimitOverride { get; set; }

    public static TimeSpan LimitFor(WorkerMessage kind) => kind switch
    {
        WorkerMessage.Hello => StartLimit,
        WorkerMessage.Open or WorkerMessage.PageSizes => OpenLimit,
        WorkerMessage.Assemble or WorkerMessage.PreparePrint => AssembleLimit,
        WorkerMessage.PrintPage or WorkerMessage.PrintBand => PrintLimit,
        _ => RequestLimit,
    };

    public void OnSent(int requestId, WorkerMessage kind, TimeSpan now)
    {
        if (_limits.Count == 0)
        {
            _lastProgress = now; // idle until now
        }

        _limits[requestId] = LimitFor(kind);
    }

    public void OnAnswered(int requestId, TimeSpan now)
    {
        _limits.Remove(requestId);
        _lastProgress = now;
    }

    /// <summary>A sign of life that is no answer: progress, or a part of a file or page.</summary>
    public void OnProgress(TimeSpan now) => _lastProgress = now;

    /// <summary>True if the worker is stuck. Call it regularly (about every second).</summary>
    public bool IsExpired(TimeSpan now)
    {
        var gap = now - _lastCheck;
        if (_lastCheck != TimeSpan.Zero && gap > MaxCheckGap)
        {
            _lastProgress += gap;
        }

        _lastCheck = now;
        if (_limits.Count == 0)
        {
            return false;
        }

        // The longest limit of what waits: a tile sent while the document is still being opened waits for that.
        var limit = LimitOverride ?? _limits.Values.Max();
        return now - _lastProgress > limit;
    }
}
