namespace PdfViewer.Core.Updates;

/// <summary>
/// When the next automatic check is due (decision 150): shortly after the start, then every <see cref="Interval"/>, and
/// after failures (offline, rate limit) with growing distance up to <see cref="LongestInterval"/>.
/// </summary>
public static class UpdateSchedule
{
    /// <summary>The first check waits until the start and the first document are through.</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    public static readonly TimeSpan LongestInterval = TimeSpan.FromHours(24);

    /// <summary>Distance to the next check after <paramref name="failures"/> failures in a row: 6 h, 12 h, then 24 h.</summary>
    public static TimeSpan IntervalAfter(int failures)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(failures);
        var interval = Interval;
        for (var i = 0; i < failures && interval < LongestInterval; i++)
        {
            interval *= 2;
        }

        return interval < LongestInterval ? interval : LongestInterval;
    }

    /// <summary>The time of the next check, from the start of the program, the last check (null: none yet) and the failures since.</summary>
    public static DateTimeOffset NextCheck(DateTimeOffset started, DateTimeOffset? lastCheck, int failures) =>
        lastCheck is { } last ? last + IntervalAfter(failures) : started + FirstDelay;

    /// <summary>
    /// How long to wait from <paramref name="now"/>: nothing if the time has passed (the computer slept), and never longer
    /// than one interval if the clock was set back.
    /// </summary>
    public static TimeSpan Wait(DateTimeOffset now, DateTimeOffset started, DateTimeOffset? lastCheck, int failures)
    {
        var wait = NextCheck(started, lastCheck, failures) - now;
        var longest = lastCheck is null ? FirstDelay : IntervalAfter(failures);
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait > longest ? longest : wait;
    }
}
