namespace PdfViewer.Core;

/// <summary>A point in double precision. Coordinate system depends on context (page points or layout DIPs).</summary>
public readonly record struct PointD(double X, double Y);

/// <summary>A size in double precision.</summary>
public readonly record struct SizeD(double Width, double Height);

/// <summary>
/// Axis-aligned rectangle (origin top-left, Y grows downwards). Independent of WPF so Core stays UI-free.
/// </summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public static RectD Empty => new(0, 0, 0, 0);

    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool IsEmpty => !(Width > 0) || !(Height > 0);
    public PointD Center => new(X + (Width / 2), Y + (Height / 2));

    public static RectD FromLtrb(double left, double top, double right, double bottom) =>
        new(left, top, right - left, bottom - top);

    /// <summary>True when both rectangles share a region of positive area.</summary>
    public bool IntersectsWith(RectD other) =>
        !IsEmpty && !other.IsEmpty &&
        other.Left < Right && other.Right > Left && other.Top < Bottom && other.Bottom > Top;

    public RectD Intersect(RectD other)
    {
        var l = Math.Max(Left, other.Left);
        var t = Math.Max(Top, other.Top);
        var r = Math.Min(Right, other.Right);
        var b = Math.Min(Bottom, other.Bottom);
        return r > l && b > t ? FromLtrb(l, t, r, b) : Empty;
    }

    public RectD Union(RectD other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return FromLtrb(
            Math.Min(Left, other.Left),
            Math.Min(Top, other.Top),
            Math.Max(Right, other.Right),
            Math.Max(Bottom, other.Bottom));
    }

    public bool Contains(PointD p) => p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom;

    public RectD Inflate(double dx, double dy) => FromLtrb(Left - dx, Top - dy, Right + dx, Bottom + dy);

    public RectD Offset(double dx, double dy) => new(X + dx, Y + dy, Width, Height);

    public RectD Scale(double factor) => new(X * factor, Y * factor, Width * factor, Height * factor);

    /// <summary>Euclidean distance from the point to the rectangle (0 when inside).</summary>
    public double DistanceTo(PointD p)
    {
        var dx = p.X < Left ? Left - p.X : p.X > Right ? p.X - Right : 0;
        var dy = p.Y < Top ? Top - p.Y : p.Y > Bottom ? p.Y - Bottom : 0;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
