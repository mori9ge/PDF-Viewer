namespace PdfViewer.Core.Scrolling;

/// <summary>
/// Horizontal scrolling of the main view (phase J1). Pure functions over the content width (layout units, i.e. the
/// widest page plus margins) and the viewport width (DIPs):
/// <list type="bullet">
/// <item>Offset range: [0, content − viewport]; content narrower than the viewport has no range (offset 0) and is
/// centered by <see cref="CenteringShift"/>.</item>
/// <item>Zoom anchor: the layout point under the pointer (or the viewport center) keeps its view position.</item>
/// <item>Wheel deltas: WM_MOUSEHWHEEL (tilt wheel, precision touchpads) and Shift+wheel are converted like vertical
/// deltas (<see cref="ScrollSpeedCalculator"/>): proportional, no minimum step, the same notch distance and speed factor,
/// so a diagonal touchpad gesture moves the content in the direction of the fingers.</item>
/// </list>
/// Results of the wheel conversions are signed offsets to add to the horizontal scroll position (positive = to the right).
/// </summary>
public static class HorizontalScroll
{
    /// <summary>Content at most this much wider than the viewport counts as fitting (layout rounding).</summary>
    public const double FitTolerance = 0.5;

    /// <summary>True when the content is wider than the viewport, i.e. there is something to scroll horizontally.</summary>
    public static bool CanScroll(double contentWidth, double viewportWidth) => contentWidth - viewportWidth > FitTolerance;

    /// <summary>Largest valid horizontal offset (0 when the content fits).</summary>
    public static double MaxOffset(double contentWidth, double viewportWidth) =>
        CanScroll(contentWidth, viewportWidth) ? contentWidth - viewportWidth : 0;

    /// <summary>Clamps an offset to the valid range; NaN becomes 0.</summary>
    public static double Clamp(double offset, double contentWidth, double viewportWidth) =>
        double.IsNaN(offset) ? 0 : Math.Clamp(offset, 0, MaxOffset(contentWidth, viewportWidth));

    /// <summary>Left shift of the content that centers it when it is narrower than the viewport, else 0.</summary>
    public static double CenteringShift(double contentWidth, double viewportWidth) =>
        Math.Max(0, (viewportWidth - contentWidth) / 2);

    /// <summary>Layout x of a view x.</summary>
    public static double ViewToLayout(double viewX, double offset, double contentWidth, double viewportWidth) =>
        viewX + offset - CenteringShift(contentWidth, viewportWidth);

    /// <summary>
    /// Offset after a zoom that keeps the layout point <paramref name="anchorLayoutX"/> (already converted to the new
    /// zoom) at view position <paramref name="anchorViewX"/>, clamped to the new range. When the new content fits the
    /// viewport the result is 0 (centered), whatever the anchor.
    /// </summary>
    public static double AnchoredOffset(double anchorLayoutX, double anchorViewX, double contentWidth, double viewportWidth) =>
        Clamp(anchorLayoutX + CenteringShift(contentWidth, viewportWidth) - anchorViewX, contentWidth, viewportWidth);

    /// <summary>
    /// DIPs of one notch at 100 %: the same distance as vertically (<see cref="ScrollSpeedCalculator.MainViewNotch"/>,
    /// <c>WheelScrollLines × 16 DIP</c>), so diagonal gestures keep their angle; "one page per notch" scrolls 90 % of the
    /// viewport width.
    /// </summary>
    public static double Notch(long wheelScrollLines, double viewportWidth, double lineHeight = ScrollSpeedCalculator.DefaultLineHeight) =>
        ScrollSpeedCalculator.MainViewNotch(wheelScrollLines, viewportWidth, lineHeight);

    /// <summary>
    /// WM_MOUSEHWHEEL: a positive delta (tilt to the right, or the touchpad gesture Windows maps to it) scrolls to the
    /// right. Windows already applies the user's touchpad direction setting to the delta.
    /// </summary>
    public static double ForHorizontalWheel(double hwheelDelta, double percent, long wheelScrollLines, double viewportWidth, double lineHeight = ScrollSpeedCalculator.DefaultLineHeight) =>
        hwheelDelta / ScrollSpeedCalculator.NotchDelta * Notch(wheelScrollLines, viewportWidth, lineHeight) * ScrollSpeedCalculator.Factor(percent, fast: false);

    /// <summary>
    /// Shift+wheel (vertical wheel with Shift): wheel away from the user (positive delta) scrolls to the left, as in the
    /// Windows shell and browsers.
    /// </summary>
    public static double ForShiftWheel(double wheelDelta, double percent, long wheelScrollLines, double viewportWidth, double lineHeight = ScrollSpeedCalculator.DefaultLineHeight) =>
        -ForHorizontalWheel(wheelDelta, percent, wheelScrollLines, viewportWidth, lineHeight);
}
