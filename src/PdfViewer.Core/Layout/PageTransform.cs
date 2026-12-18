namespace PdfViewer.Core.Layout;

/// <summary>
/// The one transformation between page coordinates and view (layout) coordinates. It is the only place that knows the
/// user's additional rotation (<see cref="Documents.PageRef.Rotation"/>):
/// <list type="bullet">
/// <item><b>Page coordinates</b>: points, origin top-left of <see cref="PageBox"/>, Y down; the page's own /Rotate and
/// its CropBox are already applied (what PDFium delivers at rotation 0). <see cref="Text.PageText"/>, selection and
/// search hits live here, so they stay valid when the user rotates a page.</item>
/// <item><b>View coordinates</b>: the page box rotated clockwise by <see cref="Rotation"/>, scaled by
/// <see cref="Scale"/> and placed at <see cref="Origin"/> (top-left corner of the displayed page).</item>
/// </list>
/// Rotations are multiples of 90°, so rectangles stay axis-parallel and the mapping is exact.
/// <see cref="PageBox"/> may have an offset (e.g. a CropBox that does not start at 0,0); in the viewer page
/// coordinates are already relative to the CropBox, so its offset is 0 there.
/// </summary>
/// <param name="PageBox">Visible page area in page coordinates (points).</param>
/// <param name="Rotation">Additional clockwise rotation: 0, 90, 180 or 270.</param>
/// <param name="Scale">View units per point.</param>
/// <param name="Origin">View position of the displayed page's top-left corner.</param>
public readonly record struct PageTransform(RectD PageBox, int Rotation, double Scale, PointD Origin)
{
    /// <summary>Size of the displayed page in points (width and height swap for 90° and 270°).</summary>
    public SizeD DisplaySize => Rotation is 90 or 270 ? new SizeD(PageBox.Height, PageBox.Width) : new SizeD(PageBox.Width, PageBox.Height);

    /// <summary>Page coordinates to view coordinates.</summary>
    public PointD ToView(PointD page)
    {
        var x = page.X - PageBox.X;
        var y = page.Y - PageBox.Y;
        var w = PageBox.Width;
        var h = PageBox.Height;
        var (dx, dy) = Rotation switch
        {
            90 => (h - y, x),
            180 => (w - x, h - y),
            270 => (y, w - x),
            _ => (x, y),
        };
        return new PointD(Origin.X + (dx * Scale), Origin.Y + (dy * Scale));
    }

    /// <summary>View coordinates to page coordinates (inverse of <see cref="ToView(PointD)"/>).</summary>
    public PointD ToPage(PointD view)
    {
        var dx = (view.X - Origin.X) / Scale;
        var dy = (view.Y - Origin.Y) / Scale;
        var w = PageBox.Width;
        var h = PageBox.Height;
        var (x, y) = Rotation switch
        {
            90 => (dy, h - dx),
            180 => (w - dx, h - dy),
            270 => (w - dy, dx),
            _ => (dx, dy),
        };
        return new PointD(x + PageBox.X, y + PageBox.Y);
    }

    /// <summary>Page rectangle to view rectangle (still axis-parallel).</summary>
    public RectD ToView(RectD page) => Bounds(ToView(new PointD(page.Left, page.Top)), ToView(new PointD(page.Right, page.Bottom)));

    /// <summary>View rectangle to page rectangle.</summary>
    public RectD ToPage(RectD view) => Bounds(ToPage(new PointD(view.Left, view.Top)), ToPage(new PointD(view.Right, view.Bottom)));

    /// <summary>
    /// The mapping as an affine matrix in WPF's row-vector convention: x' = x·M11 + y·M21 + OffsetX,
    /// y' = x·M12 + y·M22 + OffsetY (for drawing page geometry with one transform).
    /// </summary>
    public (double M11, double M12, double M21, double M22, double OffsetX, double OffsetY) ToViewMatrix()
    {
        var o = ToView(new PointD(0, 0));
        var ex = ToView(new PointD(1, 0));
        var ey = ToView(new PointD(0, 1));
        return (ex.X - o.X, ex.Y - o.Y, ey.X - o.X, ey.Y - o.Y, o.X, o.Y);
    }

    /// <summary>
    /// Rotates a rectangle given in the displayed coordinates of rotation <paramref name="fromRotation"/> into the
    /// displayed coordinates of rotation <paramref name="toRotation"/> (both in points, page box at 0,0). Used to draw
    /// cached tiles and thumbnails of another rotation as a fallback.
    /// </summary>
    /// <param name="unrotatedSize">Page size at rotation 0.</param>
    public static RectD RotateDisplayRect(RectD rect, SizeD unrotatedSize, int fromRotation, int toRotation)
    {
        var box = new RectD(0, 0, unrotatedSize.Width, unrotatedSize.Height);
        var page = new PageTransform(box, fromRotation, 1, default).ToPage(rect);
        return new PageTransform(box, toRotation, 1, default).ToView(page);
    }

    private static RectD Bounds(PointD a, PointD b) =>
        RectD.FromLtrb(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
}
