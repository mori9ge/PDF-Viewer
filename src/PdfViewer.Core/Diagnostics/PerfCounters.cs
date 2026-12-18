using System.Diagnostics;

namespace PdfViewer.Core.Diagnostics;

/// <summary>
/// Lock-free performance counters shown in the debug overlay and written to the trace log.
/// </summary>
public sealed class PerfCounters
{
    private readonly Stopwatch _sinceOpen = Stopwatch.StartNew();
    private long _timeToFirstTileTicks = -1;
    private long _tilesRendered;
    private long _tileRenderTicks;
    private long _hitTests;
    private long _hitTestTicks;
    private long _lastHitTestTicks;
    private long _maxFrameTicks;
    private long _lastFrameTicks;

    /// <summary>Restarts the "time to first tile" clock (call when a document is opened).</summary>
    public void Restart()
    {
        _sinceOpen.Restart();
        Interlocked.Exchange(ref _timeToFirstTileTicks, -1);
        Interlocked.Exchange(ref _tilesRendered, 0);
        Interlocked.Exchange(ref _tileRenderTicks, 0);
        Interlocked.Exchange(ref _hitTests, 0);
        Interlocked.Exchange(ref _hitTestTicks, 0);
        Interlocked.Exchange(ref _maxFrameTicks, 0);
    }

    public TimeSpan? TimeToFirstTile
    {
        get
        {
            var t = Interlocked.Read(ref _timeToFirstTileTicks);
            return t < 0 ? null : TimeSpan.FromTicks(t);
        }
    }

    public long TilesRendered => Interlocked.Read(ref _tilesRendered);

    public double AverageTileRenderMilliseconds =>
        TilesRendered == 0 ? 0 : TimeSpan.FromTicks(Interlocked.Read(ref _tileRenderTicks) / TilesRendered).TotalMilliseconds;

    public long HitTests => Interlocked.Read(ref _hitTests);

    public double AverageHitTestMicroseconds =>
        HitTests == 0 ? 0 : Interlocked.Read(ref _hitTestTicks) * 1_000_000.0 / Stopwatch.Frequency / HitTests;

    public double LastHitTestMicroseconds => Interlocked.Read(ref _lastHitTestTicks) * 1_000_000.0 / Stopwatch.Frequency;

    public double LastFrameMilliseconds => Interlocked.Read(ref _lastFrameTicks) * 1000.0 / Stopwatch.Frequency;

    public double MaxFrameMilliseconds => Interlocked.Read(ref _maxFrameTicks) * 1000.0 / Stopwatch.Frequency;

    /// <summary>Records one finished tile render (TimeSpan ticks).</summary>
    public void RecordTileRendered(TimeSpan duration)
    {
        Interlocked.Increment(ref _tilesRendered);
        Interlocked.Add(ref _tileRenderTicks, duration.Ticks);
        Interlocked.CompareExchange(ref _timeToFirstTileTicks, _sinceOpen.Elapsed.Ticks, -1);
    }

    /// <summary>Records a hit test duration in Stopwatch ticks.</summary>
    public void RecordHitTest(long stopwatchTicks)
    {
        Interlocked.Increment(ref _hitTests);
        Interlocked.Add(ref _hitTestTicks, stopwatchTicks);
        Interlocked.Exchange(ref _lastHitTestTicks, stopwatchTicks);
    }

    /// <summary>Records the UI-thread time of one render pass in Stopwatch ticks.</summary>
    public void RecordFrame(long stopwatchTicks)
    {
        Interlocked.Exchange(ref _lastFrameTicks, stopwatchTicks);
        long current;
        while (stopwatchTicks > (current = Interlocked.Read(ref _maxFrameTicks)) &&
               Interlocked.CompareExchange(ref _maxFrameTicks, stopwatchTicks, current) != current)
        {
        }
    }

    public void ResetMaxFrame() => Interlocked.Exchange(ref _maxFrameTicks, 0);
}
