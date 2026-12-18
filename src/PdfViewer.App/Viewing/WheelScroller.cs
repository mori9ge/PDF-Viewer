using System.Diagnostics;
using System.Windows.Media;
using PdfViewer.Core.Scrolling;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Applies wheel scroll distances to a view, optionally eased (<see cref="ScrollAnimation"/>, driven per frame by
/// <see cref="CompositionTarget.Rendering"/>). Each frame sets the real offset of the view, so scroll bar, current
/// page and the throttled tile/thumbnail requests follow the movement as with any other scrolling. Any other offset
/// change (scroll bar, keys, jumps, zoom) must call <see cref="Stop"/>, so the animation never fights the user.
/// </summary>
internal sealed class WheelScroller
{
    private readonly ScrollAnimation _animation = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Func<double> _current;
    private readonly Func<double> _maxOffset;
    private readonly Action<double> _apply;
    private bool _hooked;

    /// <param name="current">Current vertical offset.</param>
    /// <param name="maxOffset">Largest valid offset.</param>
    /// <param name="apply">Sets the offset without stopping the animation.</param>
    public WheelScroller(Func<double> current, Func<double> maxOffset, Action<double> apply)
    {
        _current = current;
        _maxOffset = maxOffset;
        _apply = apply;
    }

    /// <summary>Easing on (default) or off (settings dialog).</summary>
    public bool SmoothScrolling { get; set; } = true;

    public bool IsAnimating => _animation.IsRunning;

    /// <summary>End of the running animation.</summary>
    public double Target => _animation.Target;

    /// <summary>
    /// Scrolls by <paramref name="delta"/> DIPs. Whole notches are eased when enabled; small touchpad deltas are applied
    /// directly, but join a running animation's target so nothing is lost or overtaken.
    /// </summary>
    public void ScrollBy(double delta, bool ease)
    {
        if (delta == 0)
        {
            return;
        }

        if ((SmoothScrolling && ease) || _animation.IsRunning)
        {
            if (_animation.Add(_current(), delta, 0, _maxOffset(), _clock.Elapsed))
            {
                Hook();
            }
            else
            {
                Unhook();
            }

            return;
        }

        _apply(_current() + delta);
    }

    public void Stop()
    {
        _animation.Stop();
        Unhook();
    }

    private void Hook()
    {
        if (!_hooked)
        {
            _hooked = true;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    private void Unhook()
    {
        if (_hooked)
        {
            _hooked = false;
            CompositionTarget.Rendering -= OnRendering;
        }
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        var value = _animation.Evaluate(_clock.Elapsed);
        var running = _animation.IsRunning;
        _apply(value);
        if (!running)
        {
            Unhook();
        }
    }
}
