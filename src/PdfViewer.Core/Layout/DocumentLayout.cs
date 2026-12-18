namespace PdfViewer.Core.Layout;

/// <summary>
/// Vertical continuous layout of all pages in "layout units" (WPF DIPs, 1/96 inch) at a given zoom.
/// Pages are stacked top to bottom, horizontally centered, separated by a fixed gap (in DIPs, not zoomed).
/// Built once per zoom in O(n); every query is O(1) or O(log n), so 1000+ pages cost nothing per frame.
/// </summary>
public sealed class DocumentLayout
{
    /// <summary>DIPs per PDF point at 100 % zoom (96 / 72).</summary>
    public const double DipsPerPoint = 96.0 / 72.0;

    private readonly SizeD[] _pageSizes;
    private readonly double[] _tops;
    private readonly int[]? _rotations;

    /// <param name="pageSizesInPoints">Displayed page sizes, i.e. already swapped for pages rotated by 90° or 270°.</param>
    /// <param name="zoom">Zoom factor (1 = 100 %).</param>
    /// <param name="pageGap">Gap between pages in DIPs.</param>
    /// <param name="margin">Margin around the document in DIPs.</param>
    /// <param name="rotations">
    /// Additional clockwise rotation per page (0, 90, 180, 270), used only by the page coordinate conversions
    /// (<see cref="GetPageTransform"/>); null means all 0.
    /// </param>
    public DocumentLayout(IReadOnlyList<SizeD> pageSizesInPoints, double zoom, double pageGap = 12, double margin = 12, IReadOnlyList<int>? rotations = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(zoom);
        ArgumentOutOfRangeException.ThrowIfNegative(pageGap);
        ArgumentOutOfRangeException.ThrowIfNegative(margin);
        if (rotations is not null && rotations.Count != pageSizesInPoints.Count)
        {
            throw new ArgumentException("One rotation per page is required.", nameof(rotations));
        }

        _rotations = rotations?.Select(Documents.PageRef.NormalizeRotation).ToArray();
        Zoom = zoom;
        Scale = zoom * DipsPerPoint;
        PageGap = pageGap;
        Margin = margin;
        _pageSizes = pageSizesInPoints.ToArray();
        _tops = new double[_pageSizes.Length];

        var y = margin;
        var maxWidth = 0.0;
        for (var i = 0; i < _pageSizes.Length; i++)
        {
            _tops[i] = y;
            y += _pageSizes[i].Height * Scale;
            if (i < _pageSizes.Length - 1)
            {
                y += pageGap;
            }

            maxWidth = Math.Max(maxWidth, _pageSizes[i].Width * Scale);
        }

        TotalHeight = y + margin;
        TotalWidth = maxWidth + (2 * margin);
    }

    public double Zoom { get; }

    /// <summary>Layout units (DIPs) per PDF point.</summary>
    public double Scale { get; }

    public double PageGap { get; }
    public double Margin { get; }
    public int PageCount => _pageSizes.Length;
    public double TotalWidth { get; }
    public double TotalHeight { get; }

    public SizeD GetPageSizeInPoints(int page) => _pageSizes[page];

    /// <summary>Page rectangle in layout units.</summary>
    public RectD GetPageRect(int page)
    {
        var size = _pageSizes[page];
        var w = size.Width * Scale;
        var h = size.Height * Scale;
        return new RectD((TotalWidth - w) / 2, _tops[page], w, h);
    }

    /// <summary>
    /// Index of the page at vertical position <paramref name="y"/>. A position in the gap below a page
    /// belongs to that page. Positions outside the document are clamped. Returns -1 for an empty document.
    /// </summary>
    public int GetPageIndexAt(double y)
    {
        if (_tops.Length == 0)
        {
            return -1;
        }

        // Last page whose top <= y.
        var idx = Array.BinarySearch(_tops, y);
        if (idx < 0)
        {
            idx = ~idx - 1;
        }

        return Math.Clamp(idx, 0, _tops.Length - 1);
    }

    /// <summary>
    /// Inclusive range of pages intersecting the vertical band [top, bottom].
    /// Returns (0, -1) when no page intersects.
    /// </summary>
    public (int First, int Last) GetPagesInRange(double top, double bottom)
    {
        if (_tops.Length == 0 || bottom < top)
        {
            return (0, -1);
        }

        var first = GetPageIndexAt(top);
        if (GetPageRect(first).Bottom < top)
        {
            first++; // top lies in the gap below "first"
        }

        var last = GetPageIndexAt(bottom);
        if (_tops[last] > bottom)
        {
            last--; // bottom lies above the first page (top margin)
        }

        return first <= last ? (first, last) : (0, -1);
    }

    /// <summary>Page whose rectangle contains the point, or -1.</summary>
    public int HitTestPage(PointD layoutPoint)
    {
        var page = GetPageIndexAt(layoutPoint.Y);
        return page >= 0 && GetPageRect(page).Contains(layoutPoint) ? page : -1;
    }

    /// <summary>Additional clockwise rotation of the page (0 unless the layout was built with rotations).</summary>
    public int GetPageRotation(int page) => _rotations is null ? 0 : _rotations[page];

    /// <summary>
    /// The central transformation between page coordinates (text, selection, search; the user rotation not applied)
    /// and layout units for <paramref name="page"/>. See <see cref="PageTransform"/>.
    /// </summary>
    public PageTransform GetPageTransform(int page)
    {
        var rotation = GetPageRotation(page);
        var display = _pageSizes[page];
        var unrotated = rotation is 90 or 270 ? new SizeD(display.Height, display.Width) : display;
        var r = GetPageRect(page);
        return new PageTransform(new RectD(0, 0, unrotated.Width, unrotated.Height), rotation, Scale, new PointD(r.X, r.Y));
    }

    /// <summary>Converts layout units to page coordinates (origin top-left of the unrotated page, see <see cref="PageTransform"/>).</summary>
    public PointD ToPagePoint(int page, PointD layoutPoint) => GetPageTransform(page).ToPage(layoutPoint);

    /// <summary>Converts page coordinates to layout units (applies the page's rotation).</summary>
    public PointD ToLayoutPoint(int page, PointD pagePoint) => GetPageTransform(page).ToView(pagePoint);

    /// <summary>Converts a rectangle in page coordinates (text, selection) to layout units (applies the rotation).</summary>
    public RectD ToLayoutRect(int page, RectD pageRect) => GetPageTransform(page).ToView(pageRect);

    /// <summary>
    /// Converts a rectangle in display points (the rotated page as rendered, e.g. a tile's source rectangle) to layout
    /// units: only scaled and offset, no rotation.
    /// </summary>
    public RectD DisplayToLayoutRect(int page, RectD displayRect)
    {
        var r = GetPageRect(page);
        return new RectD(r.X + (displayRect.X * Scale), r.Y + (displayRect.Y * Scale), displayRect.Width * Scale, displayRect.Height * Scale);
    }
}
