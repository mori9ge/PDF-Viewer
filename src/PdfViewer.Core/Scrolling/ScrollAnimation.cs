namespace PdfViewer.Core.Scrolling;

/// <summary>
/// Short ease-out animation of a scroll offset (wheel easing). Several quick notches add up to one target instead of
/// overtaking each other: a new delta extends the current target and restarts the easing from the current position.
/// Pure state machine driven by explicit timestamps, so it is testable without a UI clock.
/// <para>
/// The animated value is the real scroll offset of every frame (the views apply it like any other scroll), so the
/// scroll bar always shows the true position and the throttled viewport updates keep running while it moves.
/// </para>
/// </summary>
public sealed class ScrollAnimation
{
    /// <summary>Default duration of one easing (between 100 and 150 ms).</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromMilliseconds(120);

    private readonly TimeSpan _duration;
    private double _from;
    private TimeSpan _start;

    public ScrollAnimation()
        : this(DefaultDuration)
    {
    }

    public ScrollAnimation(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        _duration = duration;
    }

    public bool IsRunning { get; private set; }

    /// <summary>Where the running animation ends.</summary>
    public double Target { get; private set; }

    /// <summary>
    /// Adds <paramref name="delta"/> to the target (or to <paramref name="current"/> if nothing runs), clamped to
    /// [<paramref name="min"/>, <paramref name="max"/>], and restarts the easing from <paramref name="current"/>.
    /// Returns false if the target did not change (e.g. already at the end): then nothing runs.
    /// </summary>
    public bool Add(double current, double delta, double min, double max, TimeSpan now)
    {
        var baseValue = IsRunning ? Target : current;
        var target = Math.Clamp(baseValue + delta, min, Math.Max(min, max));
        if (Math.Abs(target - current) < 0.01)
        {
            Stop();
            return false;
        }

        _from = current;
        _start = now;
        Target = target;
        IsRunning = true;
        return true;
    }

    /// <summary>Value at <paramref name="now"/>; the last call returns exactly <see cref="Target"/> and stops.</summary>
    public double Evaluate(TimeSpan now)
    {
        if (!IsRunning)
        {
            return Target;
        }

        var t = (now - _start).TotalMilliseconds / _duration.TotalMilliseconds;
        if (t >= 1)
        {
            IsRunning = false;
            return Target;
        }

        return _from + ((Target - _from) * Ease(Math.Max(0, t)));
    }

    public void Stop() => IsRunning = false;

    /// <summary>Cubic ease-out: fast start (immediate response to the wheel), soft landing.</summary>
    public static double Ease(double t)
    {
        var u = 1 - Math.Clamp(t, 0, 1);
        return 1 - (u * u * u);
    }
}
