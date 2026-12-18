namespace PdfViewer.Core.Annotations;

/// <summary>Grips of a selected text box: the four corners, the four edge centers, the body (move).</summary>
public enum TextBoxHandle
{
    None,
    Body,
    Left,
    Top,
    Right,
    Bottom,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>
/// Geometry of text boxes in page coordinates (pure, tested): drawing a box in any direction, minimum and default size,
/// keeping it on its page, moving, resizing with the grips. The page box is the visible page (0, 0, width, height).
/// </summary>
public static class TextBoxGeometry
{
    public const double MinWidth = 20;
    public const double MinHeight = 12;

    /// <summary>Drags shorter than this (points) are a click: the box gets <see cref="DefaultSize"/>.</summary>
    public const double ClickDistance = 4;

    /// <summary>Size of a box created by a click (or a drag below the minimum size).</summary>
    public static readonly SizeD DefaultSize = new(200, 40);

    /// <summary>
    /// The box for a drag from <paramref name="start"/> to <paramref name="end"/> (page coordinates of the page where the
    /// drag began): normalized for every direction and limited to the page. A click, or a box smaller than the minimum
    /// size, gives the default size starting at the press point (in the drawn text direction, so it grows right and
    /// down on screen for <paramref name="rotation"/> of the page view).
    /// </summary>
    public static RectD FromDrag(PointD start, PointD end, RectD pageBox, int rotation = 0)
    {
        var a = Clamp(start, pageBox);
        var b = Clamp(end, pageBox);
        var rect = RectD.FromLtrb(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        var isClick = Math.Abs(b.X - a.X) < ClickDistance && Math.Abs(b.Y - a.Y) < ClickDistance;
        if (isClick || rect.Width < MinWidth || rect.Height < MinHeight)
        {
            // Default size, growing from the press point to the right and down as seen on screen. In page coordinates
            // screen-right is +x (0), -y (90), -x (180), +y (270); screen-down is +y, +x, -y, -x.
            var size = rotation is 90 or 270 ? new SizeD(DefaultSize.Height, DefaultSize.Width) : DefaultSize;
            var x = rotation is 180 or 270 ? a.X - size.Width : a.X;
            var y = rotation is 90 or 180 ? a.Y - size.Height : a.Y;
            rect = isClick ? new RectD(x, y, size.Width, size.Height)
                : new RectD(rect.X, rect.Y, Math.Max(rect.Width, MinWidth), Math.Max(rect.Height, MinHeight));
        }

        return KeepOnPage(rect, pageBox);
    }

    /// <summary>Moves the rectangle inside the page (shrinking it only if it is larger than the page).</summary>
    public static RectD KeepOnPage(RectD rect, RectD pageBox)
    {
        var w = Math.Min(rect.Width, pageBox.Width);
        var h = Math.Min(rect.Height, pageBox.Height);
        var x = Math.Clamp(rect.X, pageBox.Left, pageBox.Right - w);
        var y = Math.Clamp(rect.Y, pageBox.Top, pageBox.Bottom - h);
        return new RectD(x, y, w, h);
    }

    /// <summary>Moves by (dx, dy) and keeps the box on the page.</summary>
    public static RectD Move(RectD rect, double dx, double dy, RectD pageBox) => KeepOnPage(rect.Offset(dx, dy), pageBox);

    /// <summary>
    /// Resizes with a grip: the dragged edges follow (dx, dy), the opposite edges stay; never below the minimum size and
    /// never beyond the page.
    /// </summary>
    public static RectD Resize(RectD rect, TextBoxHandle handle, double dx, double dy, RectD pageBox)
    {
        double l = rect.Left, t = rect.Top, r = rect.Right, b = rect.Bottom;
        if (handle is TextBoxHandle.Left or TextBoxHandle.TopLeft or TextBoxHandle.BottomLeft)
        {
            l = Math.Clamp(l + dx, pageBox.Left, r - MinWidth);
        }

        if (handle is TextBoxHandle.Right or TextBoxHandle.TopRight or TextBoxHandle.BottomRight)
        {
            r = Math.Clamp(r + dx, l + MinWidth, pageBox.Right);
        }

        if (handle is TextBoxHandle.Top or TextBoxHandle.TopLeft or TextBoxHandle.TopRight)
        {
            t = Math.Clamp(t + dy, pageBox.Top, b - MinHeight);
        }

        if (handle is TextBoxHandle.Bottom or TextBoxHandle.BottomLeft or TextBoxHandle.BottomRight)
        {
            b = Math.Clamp(b + dy, t + MinHeight, pageBox.Bottom);
        }

        return handle == TextBoxHandle.Body ? Move(rect, dx, dy, pageBox) : RectD.FromLtrb(l, t, r, b);
    }

    /// <summary>Centers of the eight grips in page coordinates.</summary>
    public static IEnumerable<(TextBoxHandle Handle, PointD Center)> Handles(RectD rect)
    {
        var cx = rect.Center.X;
        var cy = rect.Center.Y;
        yield return (TextBoxHandle.TopLeft, new PointD(rect.Left, rect.Top));
        yield return (TextBoxHandle.TopRight, new PointD(rect.Right, rect.Top));
        yield return (TextBoxHandle.BottomLeft, new PointD(rect.Left, rect.Bottom));
        yield return (TextBoxHandle.BottomRight, new PointD(rect.Right, rect.Bottom));
        yield return (TextBoxHandle.Top, new PointD(cx, rect.Top));
        yield return (TextBoxHandle.Bottom, new PointD(cx, rect.Bottom));
        yield return (TextBoxHandle.Left, new PointD(rect.Left, cy));
        yield return (TextBoxHandle.Right, new PointD(rect.Right, cy));
    }

    /// <summary>
    /// The grip under a point (page coordinates): corners before edge centers, then the body; None outside.
    /// <paramref name="tolerance"/> is the grip radius in points (a few screen pixels at the current zoom).
    /// </summary>
    public static TextBoxHandle HitHandle(RectD rect, PointD point, double tolerance)
    {
        foreach (var (handle, center) in Handles(rect))
        {
            if (Math.Abs(point.X - center.X) <= tolerance && Math.Abs(point.Y - center.Y) <= tolerance)
            {
                return handle;
            }
        }

        return rect.Contains(point) ? TextBoxHandle.Body : TextBoxHandle.None;
    }

    private static PointD Clamp(PointD p, RectD box) => new(Math.Clamp(p.X, box.Left, box.Right), Math.Clamp(p.Y, box.Top, box.Bottom));
}
