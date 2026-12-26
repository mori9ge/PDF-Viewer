namespace PdfViewer.Core.Layout;

/// <summary>
/// The place at the top of the sidebar independent of the thumbnail width: a page and how far into its cell (0..1).
/// </summary>
public readonly record struct ThumbnailAnchor(int Page, double Fraction);

/// <summary>
/// Vertical layout of the thumbnail sidebar in DIPs. Every page gets a cell with a fixed height derived from its
/// aspect ratio: the image fits into <see cref="ThumbnailWidth"/> × (<see cref="ThumbnailWidth"/> × <see cref="MaxAspect"/>),
/// the page number label sits below it. Reuses <see cref="DocumentLayout"/> (prefix sums, binary search, O(log n)
/// queries) by feeding it the image sizes at scale 1 and the label height as page gap.
/// <para>
/// A cell spans from <see cref="CellPadding"/> above its image to the end of its label, so cells are contiguous:
/// every Y inside the content belongs to exactly one cell.
/// </para>
/// </summary>
public sealed class ThumbnailLayout
{
    /// <summary>Very tall pages are limited to this height/width ratio.</summary>
    public const double MaxAspect = 1.6;

    /// <summary>Part of the cell above the image (room for the selection frame).</summary>
    public const double CellPadding = 5;

    /// <summary>Free space on either side of an image: the rounded highlight of the cell stays visible around it.</summary>
    public const double SideSpace = 12;

    /// <summary>Smallest image width, however narrow the sidebar is.</summary>
    public const double MinThumbnailWidth = 16;

    private readonly DocumentLayout _layout;

    /// <param name="pageSizesInPoints">Display sizes of the pages.</param>
    /// <param name="thumbnailWidth">Maximum image width in DIPs.</param>
    /// <param name="labelHeight">Space between two images: page number label plus padding.</param>
    /// <param name="margin">Space above the first and below the last cell.</param>
    public ThumbnailLayout(IReadOnlyList<SizeD> pageSizesInPoints, double thumbnailWidth, double labelHeight = 28, double margin = 10)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(thumbnailWidth);
        ArgumentOutOfRangeException.ThrowIfLessThan(labelHeight, CellPadding * 2);
        ThumbnailWidth = thumbnailWidth;
        LabelHeight = labelHeight;

        // DocumentLayout scales by zoom × DipsPerPoint: zoom = 1 / DipsPerPoint keeps the sizes in DIPs.
        var imageSizes = pageSizesInPoints.Select(s => FitImage(s, thumbnailWidth)).ToArray();
        _layout = new DocumentLayout(imageSizes, 1 / DocumentLayout.DipsPerPoint, labelHeight, margin);
    }

    public double ThumbnailWidth { get; }

    public double LabelHeight { get; }

    public int PageCount => _layout.PageCount;

    /// <summary>Content height including the label below the last image.</summary>
    public double TotalHeight => _layout.TotalHeight + LabelHeight;

    /// <summary>Content width: the widest image plus margins.</summary>
    public double TotalWidth => _layout.TotalWidth;

    /// <summary>
    /// Image width for a sidebar: the width of the chosen size step, less if the sidebar is too narrow for it (decision 179).
    /// Whole DIPs, so dragging the splitter by a fraction does not build a new layout. An unknown available width (not laid out
    /// yet, hidden: zero or not finite) keeps the preferred one.
    /// </summary>
    public static double FitWidth(double preferredWidth, double availableWidth) =>
        double.IsFinite(availableWidth) && availableWidth > 0
            ? Math.Max(Math.Min(MinThumbnailWidth, preferredWidth), Math.Min(preferredWidth, Math.Floor(availableWidth - (2 * SideSpace))))
            : preferredWidth;

    /// <summary>Image size in DIPs for a page of the given size.</summary>
    public static SizeD FitImage(SizeD pageSize, double thumbnailWidth)
    {
        if (pageSize.Width <= 0 || pageSize.Height <= 0)
        {
            return new SizeD(thumbnailWidth, thumbnailWidth * Math.Sqrt(2));
        }

        var aspect = pageSize.Height / pageSize.Width;
        return aspect <= MaxAspect
            ? new SizeD(thumbnailWidth, thumbnailWidth * aspect)
            : new SizeD(thumbnailWidth * MaxAspect / aspect, thumbnailWidth * MaxAspect);
    }

    /// <summary>Image rectangle; X is relative to a column of <see cref="TotalWidth"/> (the view centers it).</summary>
    public RectD GetImageRect(int page) => _layout.GetPageRect(page);

    /// <summary>Whole cell (padding, image, label), full layout width.</summary>
    public RectD GetCellRect(int page)
    {
        var image = _layout.GetPageRect(page);
        return RectD.FromLtrb(0, image.Top - CellPadding, TotalWidth, image.Bottom + LabelHeight - CellPadding);
    }

    /// <summary>Rectangle of the page number label below the image.</summary>
    public RectD GetLabelRect(int page)
    {
        var image = _layout.GetPageRect(page);
        return RectD.FromLtrb(0, image.Bottom, TotalWidth, image.Bottom + LabelHeight - (2 * CellPadding));
    }

    /// <summary>Cell at a vertical position, clamped to the first/last cell; -1 without pages.</summary>
    public int GetPageAt(double y) => PageCount == 0 ? -1 : _layout.GetPageIndexAt(y + CellPadding);

    /// <summary>What is shown at a scroll offset, to find the same place again in a layout of another width.</summary>
    public ThumbnailAnchor GetAnchor(double offset)
    {
        if (PageCount == 0)
        {
            return default;
        }

        var page = GetPageAt(offset);
        var cell = GetCellRect(page);
        return new ThumbnailAnchor(page, Math.Clamp((offset - cell.Top) / cell.Height, 0, 1));
    }

    /// <summary>Scroll offset of an anchor (not clamped to the end of the content); the very top stays the very top.</summary>
    public double GetOffset(ThumbnailAnchor anchor)
    {
        if (PageCount == 0 || anchor is { Page: <= 0, Fraction: <= 0 })
        {
            return 0;
        }

        var cell = GetCellRect(Math.Min(anchor.Page, PageCount - 1));
        return cell.Top + (anchor.Fraction * cell.Height);
    }

    /// <summary>Inclusive range of cells intersecting [top, bottom]; (0, -1) if none.</summary>
    public (int First, int Last) GetPagesInRange(double top, double bottom)
    {
        if (PageCount == 0 || bottom < top || bottom < GetCellRect(0).Top || top > GetCellRect(PageCount - 1).Bottom)
        {
            return (0, -1);
        }

        return (GetPageAt(top), GetPageAt(bottom));
    }

    /// <summary>Cell containing the point vertically, or -1 above the first / below the last cell.</summary>
    public int HitTest(PointD point)
    {
        if (PageCount == 0)
        {
            return -1;
        }

        var page = GetPageAt(point.Y);
        var cell = GetCellRect(page);
        return point.Y >= cell.Top && point.Y <= cell.Bottom ? page : -1;
    }

    /// <summary>
    /// Insertion slot (0..PageCount) for a drop at <paramref name="y"/>: before the cell if the pointer is in the upper
    /// half of its image, after it otherwise.
    /// </summary>
    public int GetInsertionIndex(double y)
    {
        if (PageCount == 0)
        {
            return 0;
        }

        var page = GetPageAt(y);
        var image = GetImageRect(page);
        return y < image.Top + (image.Height / 2) ? page : page + 1;
    }

    /// <summary>Y of the insertion marker for a slot: the boundary between two cells.</summary>
    public double GetInsertionMarkerY(int slot)
    {
        if (PageCount == 0)
        {
            return _layout.Margin;
        }

        return slot >= PageCount ? GetCellRect(PageCount - 1).Bottom : GetCellRect(Math.Max(0, slot)).Top;
    }
}
