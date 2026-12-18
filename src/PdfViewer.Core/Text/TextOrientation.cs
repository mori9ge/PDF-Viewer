namespace PdfViewer.Core.Text;

/// <summary>Direction in which text reads on the displayed (already rotated) page.</summary>
public enum TextOrientation
{
    /// <summary>Left to right, lines stacked downwards (normal page).</summary>
    Normal = 0,

    /// <summary>Top to bottom, lines stacked leftwards (content rotated 90° clockwise).</summary>
    Rotated90 = 90,

    /// <summary>Right to left upside down, lines stacked upwards.</summary>
    Rotated180 = 180,

    /// <summary>Bottom to top, lines stacked rightwards (content rotated 270° clockwise).</summary>
    Rotated270 = 270,
}

/// <summary>
/// Maps display coordinates (x, y) to a "reading frame" (u, v) in which text always reads along +u and
/// lines follow each other along +v. Line detection, sorting and hit testing work in this frame only,
/// so rotated pages need no special cases. Rectangles map back with <see cref="ToDisplay(TextOrientation, double, double, double, double)"/>.
/// </summary>
public static class ReadingFrame
{
    public static (double U, double V) ToFrame(TextOrientation o, double x, double y) => o switch
    {
        TextOrientation.Rotated90 => (y, -x),
        TextOrientation.Rotated180 => (-x, -y),
        TextOrientation.Rotated270 => (-y, x),
        _ => (x, y),
    };

    public static (double X, double Y) ToDisplay(TextOrientation o, double u, double v) => o switch
    {
        TextOrientation.Rotated90 => (-v, u),
        TextOrientation.Rotated180 => (-u, -v),
        TextOrientation.Rotated270 => (v, -u),
        _ => (u, v),
    };

    /// <summary>Box in frame coordinates (u0 &lt;= u1, v0 &lt;= v1).</summary>
    public static (double U0, double V0, double U1, double V1) ToFrame(TextOrientation o, CharBox b)
    {
        var (ua, va) = ToFrame(o, b.Left, b.Top);
        var (ub, vb) = ToFrame(o, b.Right, b.Bottom);
        return (Math.Min(ua, ub), Math.Min(va, vb), Math.Max(ua, ub), Math.Max(va, vb));
    }

    /// <summary>Frame rectangle back to a display rectangle.</summary>
    public static RectD ToDisplay(TextOrientation o, double u0, double v0, double u1, double v1)
    {
        var (xa, ya) = ToDisplay(o, u0, v0);
        var (xb, yb) = ToDisplay(o, u1, v1);
        return RectD.FromLtrb(Math.Min(xa, xb), Math.Min(ya, yb), Math.Max(xa, xb), Math.Max(ya, yb));
    }
}
