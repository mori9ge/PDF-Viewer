namespace PdfViewer.Core.Scrolling;

/// <summary>
/// Converts mouse wheel deltas into scroll distances (DIPs). Pure functions, no UI dependency.
/// <list type="bullet">
/// <item>Main view: one notch (delta 120) scrolls <c>WheelScrollLines × 16 DIP</c> (the Windows standard line
/// height), multiplied by the user's speed factor.</item>
/// <item>Sidebar: one notch scrolls a third of a thumbnail cell, independent of WheelScrollLines (thumbnails are the
/// natural unit there; with nine lines a notch would skip whole pages).</item>
/// <item>Precision touchpads send many small deltas: they are converted proportionally (delta / 120 of a notch), with
/// no minimum step, so the sum of small deltas equals one notch of the same total delta.</item>
/// <item>WheelScrollLines = "one page per notch" (<see cref="uint.MaxValue"/>, read as -1 through WPF's int property):
/// a notch scrolls one screen (like Page Down).</item>
/// <item>Shift+wheel (<c>fast</c>) triples the factor.</item>
/// </list>
/// Results are signed offsets to add to the vertical scroll position: a positive delta (wheel away from the user)
/// scrolls up, i.e. returns a negative offset.
/// </summary>
public static class ScrollSpeedCalculator
{
    /// <summary>Wheel delta of one notch (WHEEL_DELTA).</summary>
    public const double NotchDelta = 120;

    /// <summary>Windows standard line height for wheel scrolling in DIPs.</summary>
    public const double DefaultLineHeight = 16;

    public const int MinPercent = 25;
    public const int MaxPercent = 300;
    public const int DefaultPercent = 100;

    /// <summary>Shift+wheel multiplies the factor by this.</summary>
    public const double FastMultiplier = 3;

    /// <summary>Sidebar: share of a thumbnail cell per notch at 100 %.</summary>
    public const double SidebarCellFraction = 1.0 / 3;

    /// <summary>"One page per notch": share of the viewport height (same overlap as Page Down).</summary>
    public const double PageModeViewportFraction = 0.9;

    /// <summary>
    /// True for the system setting "one screen at a time": SPI_GETWHEELSCROLLLINES returns WHEEL_PAGESCROLL
    /// (<see cref="uint.MaxValue"/>), which WPF's <c>SystemParameters.WheelScrollLines</c> (int) reports as -1.
    /// </summary>
    public static bool IsPageMode(long wheelScrollLines) => wheelScrollLines == uint.MaxValue || wheelScrollLines < 0;

    /// <summary>Clamps a speed setting to 25..300 %. NaN and infinities fall back to 100 %.</summary>
    public static double ClampPercent(double percent) =>
        double.IsFinite(percent) ? Math.Clamp(percent, MinPercent, MaxPercent) : DefaultPercent;

    /// <summary>Effective multiplier from the setting (clamped) and the fast modifier.</summary>
    public static double Factor(double percent, bool fast) => ClampPercent(percent) / 100 * (fast ? FastMultiplier : 1);

    /// <summary>DIPs of one notch at 100 % in the main view.</summary>
    /// <param name="wheelScrollLines">System lines per notch (0 disables wheel scrolling, page mode scrolls a screen).</param>
    /// <param name="viewportHeight">Visible height in DIPs (page mode).</param>
    /// <param name="lineHeight">DIPs per line.</param>
    public static double MainViewNotch(long wheelScrollLines, double viewportHeight, double lineHeight = DefaultLineHeight)
    {
        if (IsPageMode(wheelScrollLines))
        {
            return Math.Max(0, viewportHeight) * PageModeViewportFraction;
        }

        return wheelScrollLines * Math.Max(0, lineHeight);
    }

    /// <summary>DIPs of one notch at 100 % in the sidebar.</summary>
    /// <param name="wheelScrollLines">Only "page mode" and 0 (wheel disabled) are respected.</param>
    /// <param name="viewportHeight">Visible height in DIPs (page mode).</param>
    /// <param name="cellHeight">Height of a thumbnail cell (image and label) in DIPs.</param>
    public static double SidebarNotch(long wheelScrollLines, double viewportHeight, double cellHeight)
    {
        if (IsPageMode(wheelScrollLines))
        {
            return Math.Max(0, viewportHeight) * PageModeViewportFraction;
        }

        return wheelScrollLines == 0 ? 0 : Math.Max(0, cellHeight) * SidebarCellFraction;
    }

    /// <summary>Scroll offset (DIPs, positive = down) for a wheel delta, given the distance of one notch at 100 %.</summary>
    public static double Calculate(double wheelDelta, double notchDistance, double percent, bool fast = false) =>
        -wheelDelta / NotchDelta * notchDistance * Factor(percent, fast);

    /// <summary>Main view: offset for a wheel delta.</summary>
    public static double ForMainView(double wheelDelta, double percent, long wheelScrollLines, double viewportHeight, double lineHeight = DefaultLineHeight, bool fast = false) =>
        Calculate(wheelDelta, MainViewNotch(wheelScrollLines, viewportHeight, lineHeight), percent, fast);

    /// <summary>Sidebar: offset for a wheel delta.</summary>
    public static double ForSidebar(double wheelDelta, double percent, long wheelScrollLines, double viewportHeight, double cellHeight, bool fast = false) =>
        Calculate(wheelDelta, SidebarNotch(wheelScrollLines, viewportHeight, cellHeight), percent, fast);

    /// <summary>
    /// A whole-notch event (|delta| a multiple of 120) comes from a classic wheel and is eased; other deltas come from
    /// precision touchpads or high-resolution wheels, which already arrive smoothly and are applied directly.
    /// </summary>
    public static bool IsNotch(double wheelDelta) => wheelDelta != 0 && Math.Abs(wheelDelta) % NotchDelta == 0;
}
