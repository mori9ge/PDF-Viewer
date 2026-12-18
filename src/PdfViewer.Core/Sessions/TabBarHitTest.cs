namespace PdfViewer.Core.Sessions;

/// <summary>The tab bar that would take dropped tabs: its window, its geometry and the insertion position (0..Count).</summary>
/// <param name="Window">Identity of the window that owns the bar.</param>
/// <param name="Bar">The bar as it is now.</param>
/// <param name="Index">Insertion position at the pointer (<see cref="TabBarGeometry.InsertionIndexAt"/>).</param>
public sealed record TabBarHit(object Window, TabBarGeometry Bar, int Index);

/// <summary>
/// Which tab bar takes tabs dropped at the pointer (decision 88). ONE hit test for both ways of moving tabs into another
/// window: a torn-off tab (<see cref="TabDragController"/>, decision 85) and a whole window moved by its title bar
/// (<see cref="WindowDockPolicy"/>). Only the pointer position counts, never how much the window areas overlap.
/// <list type="bullet">
/// <item>The windows come topmost first (z order), in physical screen pixels: those whose frame contains the pointer or
/// lies within <see cref="SearchMargin"/> of it. The moved window is skipped (it is always under the pointer).</item>
/// <item>A window of the app that takes tabs now has a bar: the pointer inside it or within <see cref="EnterTolerance"/>
/// around it hits it; the bar hit last keeps it up to <see cref="LeaveTolerance"/> (entering and leaving at different
/// distances: no flicker at the edge).</item>
/// <item>Any other window whose frame contains the pointer covers everything below it: no hit (a foreign window on top,
/// the content of a window of the app below its bar, a window that takes no tabs now).</item>
/// </list>
/// Tolerances are DIP, converted with the scale of the bar they apply to (per-monitor DPI, several monitors).
/// </summary>
public static class TabBarHitTest
{
    /// <summary>A bar is hit when the pointer is inside it or at most this far around it (DIP).</summary>
    public const double EnterTolerance = 8;

    /// <summary>The bar hit last stays hit until the pointer is farther than this around it (DIP).</summary>
    public const double LeaveTolerance = 12;

    /// <summary>
    /// How far around the pointer (physical pixels) the app collects windows: the leave tolerance at up to 400 %, so a
    /// bar whose window frame ends just before the pointer is still considered.
    /// </summary>
    public const double SearchMargin = LeaveTolerance * 4;

    /// <summary>The bar that takes tabs dropped at <paramref name="position"/>, or null.</summary>
    /// <param name="position">Pointer position (screen pixels).</param>
    /// <param name="windows">Windows at or near the pointer, topmost first.</param>
    /// <param name="excluded">The window being moved (never its own target), or null.</param>
    /// <param name="current">The window whose bar was hit last (it keeps the hit up to <see cref="LeaveTolerance"/>), or null.</param>
    public static TabBarHit? Find(PointD position, IReadOnlyList<TabDropWindow> windows, object? excluded, object? current = null)
    {
        ArgumentNullException.ThrowIfNull(windows);
        foreach (var window in windows)
        {
            if (excluded is not null && Equals(window.Id, excluded))
            {
                continue;
            }

            if (window.Bar is { } bar)
            {
                var tolerance = (current is not null && Equals(window.Id, current) ? LeaveTolerance : EnterTolerance) * bar.Scale;
                if (bar.Bar.Inflate(tolerance, tolerance).Contains(position))
                {
                    return new TabBarHit(window.Id, bar, bar.InsertionIndexAt(position.X));
                }
            }

            if (window.Bounds.Contains(position))
            {
                return null; // covers every window below it
            }
        }

        return null;
    }
}
