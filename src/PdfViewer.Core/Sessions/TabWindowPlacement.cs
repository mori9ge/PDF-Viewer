namespace PdfViewer.Core.Sessions;

/// <summary>
/// Where a window that carries a dragged tab goes (decision 85), in physical screen pixels: under the pointer so that
/// the grabbed point of the tab stays under it, with the title bar always reachable on the monitor, and after dropping
/// inside the visible area. Pure arithmetic; the app reads work areas and scales from Windows.
/// </summary>
public static class TabWindowPlacement
{
    /// <summary>How much of a dropped window stays inside the work area horizontally, and of its top vertically (DIP).</summary>
    public const double MinVisible = 120;

    /// <summary>
    /// Top left of the window so that the point <paramref name="anchor"/> (DIP from the window's top left) lies under
    /// <paramref name="position"/>; <paramref name="scale"/> is the window's current scale (pixels per DIP).
    /// </summary>
    public static PointD UnderPointer(PointD position, PointD anchor, double scale) =>
        new(position.X - (anchor.X * scale), position.Y - (anchor.Y * scale));

    /// <summary>
    /// The grabbed point on a tab whose width changed (a tab of a crowded bar becomes the only, wider tab of a new
    /// window): at the same relative position, inside the tab.
    /// </summary>
    public static double ScaleGrab(double grab, double oldWidth, double newWidth) =>
        oldWidth > 0 ? Math.Clamp(grab / oldWidth, 0, 1) * newWidth : Math.Clamp(grab, 0, Math.Max(0, newWidth));

    /// <summary>While dragging: the window's top (its title bar) never goes above the work area of the monitor under the pointer.</summary>
    public static PointD KeepTitleBarOnScreen(PointD topLeft, RectD workArea) =>
        workArea.IsEmpty ? topLeft : new PointD(topLeft.X, Math.Max(topLeft.Y, workArea.Top));

    /// <summary>
    /// After dropping: the window keeps at least <paramref name="minVisible"/> pixels inside the work area horizontally,
    /// and its title bar stays inside vertically (top not above the work area, not lower than <paramref name="minVisible"/>
    /// above its bottom). Only moved, never resized.
    /// </summary>
    public static RectD KeepVisible(RectD frame, RectD workArea, double minVisible)
    {
        if (workArea.IsEmpty)
        {
            return frame;
        }

        var visible = Math.Min(minVisible, Math.Min(workArea.Width, frame.Width));
        var dx = frame.Right < workArea.Left + visible ? workArea.Left + visible - frame.Right
            : frame.Left > workArea.Right - visible ? workArea.Right - visible - frame.Left
            : 0;
        var dy = frame.Top < workArea.Top ? workArea.Top - frame.Top
            : frame.Top > workArea.Bottom - Math.Min(minVisible, workArea.Height) ? workArea.Bottom - Math.Min(minVisible, workArea.Height) - frame.Top
            : 0;
        return frame.Offset(dx, dy);
    }
}
