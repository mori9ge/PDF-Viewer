using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.Core;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Scrolling;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Page sidebar: vertically scrolling thumbnails with page numbers. Virtualized like <see cref="PdfCanvas"/>: no
/// element per page, only the visible cells are drawn with a DrawingContext; layout queries are O(log n).
/// Implements <see cref="IScrollInfo"/> so the hosting ScrollViewer provides the scroll bar.
/// </summary>
public sealed partial class ThumbnailPanel : FrameworkElement, IScrollInfo, Theme.IThemedDrawing
{
    /// <summary>Thumbnail widths (DIPs) of the three size steps; a narrow sidebar shows them smaller (<see cref="ThumbnailLayout.FitWidth"/>).</summary>
    public static readonly IReadOnlyList<double> SizeSteps = new[] { 96.0, 144.0, 200.0 };

    private const double LineScrollAmount = 40;

    /// <summary>
    /// Always kept free for the scroll bar (14 DIPs in Controls.xaml, rounded to device pixels), shown or not: smaller
    /// thumbnails may need no scroll bar, and if they grew then, it would come back, and so on without end.
    /// </summary>
    private const double ScrollBarSpace = 15;

    private static Brush BackgroundBrush => Theme.DesignTokens.LayerBackgroundBrush;
    private static readonly Brush PlaceholderBrush = Theme.DesignTokens.PagePlaceholderBrush;
    private static Brush ShadowBrush => Theme.DesignTokens.PageShadowBrush;
    private static Brush LabelBrush => Theme.DesignTokens.TextSecondaryBrush;
    private static readonly Typeface LabelTypeface = Theme.DesignTokens.LabelTypeface;
    private static readonly Typeface CurrentLabelTypeface = new(Theme.DesignTokens.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private IReadOnlyList<SizeD> _pageSizes = Array.Empty<SizeD>();
    private ThumbnailLayout _layout = new(Array.Empty<SizeD>(), SizeSteps[1]);
    private int _sizeStep = 1;
    private double _sidebarWidth;
    private ScrollViewer? _scrollOwner;
    private double _offsetY;
    private Size _viewport;
    private double _dpiScale = 1;
    private readonly WheelScroller _wheel;

    void Theme.IThemedDrawing.OnThemeChanged() => InvalidateVisual();

    public ThumbnailPanel()
    {
        Theme.ThemeResources.Follow(this);
        Focusable = true;
        AllowDrop = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) => _dpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _wheel = new WheelScroller(() => _offsetY, () => MaxOffset, ApplyVerticalOffset);
        InitializeInteraction();
    }

    /// <summary>Thumbnail size step (0..2, see <see cref="SizeSteps"/>).</summary>
    public int SizeStep
    {
        get => _sizeStep;
        set
        {
            value = Math.Clamp(value, 0, SizeSteps.Count - 1);
            if (value == _sizeStep)
            {
                return;
            }

            // Keep the cell at the top of the viewport in place.
            var topPage = _layout.GetPageAt(_offsetY);
            _sizeStep = value;
            RebuildLayout();
            if (topPage >= 0)
            {
                SetVerticalOffset(_layout.GetCellRect(Math.Min(topPage, _layout.PageCount - 1)).Top);
            }

            SizeStepChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when the user changed the thumbnail size.</summary>
    public event EventHandler? SizeStepChanged;

    public int PageCount => _pageSizes.Count;

    public ThumbnailLayout Layout => _layout;

    /// <summary>Shows the pages with the given display sizes (in points). Resets scrolling.</summary>
    public void SetPages(IReadOnlyList<SizeD> pageSizes)
    {
        _wheel.Stop();
        _pageSizes = pageSizes;
        _offsetY = 0;
        RebuildLayout();
        OnPagesReset();
    }

    // ---------------------------------------------------------------- coordinates

    /// <summary>Horizontal start of the layout column (images are centered in the viewport).</summary>
    private double ColumnX => Math.Max(0, (_viewport.Width - _layout.TotalWidth) / 2);

    private Rect ImageViewRect(int page)
    {
        var r = _layout.GetImageRect(page);
        var x = Math.Round((ColumnX + r.X) * _dpiScale) / _dpiScale;
        var y = Math.Round((r.Y - _offsetY) * _dpiScale) / _dpiScale;
        return new Rect(x, y, r.Width, r.Height);
    }

    /// <summary>Where the image of a page is drawn (scripted UI test).</summary>
    internal Rect ImageViewRectForTest(int page) => ImageViewRect(page);

    private Rect CellViewRect(int page)
    {
        var r = _layout.GetCellRect(page);
        return new Rect(0, r.Y - _offsetY, Math.Max(_viewport.Width, 0), r.Height);
    }

    /// <summary>A cell as drawn for highlights: inset from the sidebar edges, so it reads as a rounded entry (M7).</summary>
    private static Rect Inset(Rect cell) =>
        new(cell.X + Theme.DesignTokens.Space2, cell.Y + 1, Math.Max(0, cell.Width - (2 * Theme.DesignTokens.Space2)), Math.Max(0, cell.Height - 2));

    private Rect LabelViewRect(int page)
    {
        var r = _layout.GetLabelRect(page);
        return new Rect(0, r.Y - _offsetY, Math.Max(_viewport.Width, 0), r.Height);
    }

    private PointD ViewToLayout(Point p) => new(p.X - ColumnX, p.Y + _offsetY);

    // ---------------------------------------------------------------- rendering

    /// <summary>Longest UI-thread time of one render pass since the last reset (diagnostics).</summary>
    public double MaxFrameMilliseconds { get; private set; }

    public void ResetMaxFrame() => MaxFrameMilliseconds = 0;

    protected override void OnRender(DrawingContext drawingContext)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        RenderCells(drawingContext);
        var ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        MaxFrameMilliseconds = Math.Max(MaxFrameMilliseconds, ms);
        if (ms > 16)
        {
            AppLog.Info(LogCategory.General, $"perf: slow sidebar frame {ms:F1} ms");
        }
    }

    private void RenderCells(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(BackgroundBrush, null, new Rect(RenderSize));
        var (first, last) = _layout.GetPagesInRange(_offsetY, _offsetY + _viewport.Height);
        for (var page = first; page <= last; page++)
        {
            DrawCellBackground(drawingContext, page);
            var image = ImageViewRect(page);
            drawingContext.DrawRectangle(ShadowBrush, null, new Rect(image.X + 0.5, image.Y + 1.5, image.Width, image.Height));
            drawingContext.DrawRectangle(PlaceholderBrush, null, image);
            if (Theme.DesignTokens.PageEdgePen is { } edge)
            {
                drawingContext.DrawRectangle(null, edge, Rect.Inflate(image, 0.5, 0.5));
            }

            DrawThumbnail(drawingContext, page, image);
            DrawCellForeground(drawingContext, page, image);
            DrawLabel(drawingContext, page);
        }

        DrawDragOverlay(drawingContext);
    }

    private void DrawLabel(DrawingContext dc, int page)
    {
        var label = LabelViewRect(page);
        var current = page == CurrentPage;
        var text = new FormattedText((page + 1).ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, current ? CurrentLabelTypeface : LabelTypeface, Theme.DesignTokens.FontSizeCaption, current ? Theme.DesignTokens.AccentBrush : LabelBrush, _dpiScale);
        dc.DrawText(text, new Point(label.X + ((label.Width - text.Width) / 2), label.Y + ((label.Height - text.Height) / 2)));
    }

    /// <summary>Image width of the size step, limited by the sidebar.</summary>
    private double ImageWidth => ThumbnailLayout.FitWidth(SizeSteps[_sizeStep], _sidebarWidth - ScrollBarSpace);

    /// <summary>
    /// The sidebar became narrower or wider: the thumbnails follow, the page at the top stays. Raised inside the layout pass, so
    /// the new size is on screen with the same frame.
    /// </summary>
    private void OnScrollOwnerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || e.NewSize.Width <= 0)
        {
            return; // hidden: keep the layout for when it is shown again
        }

        _sidebarWidth = e.NewSize.Width;
        if (Math.Abs(ImageWidth - _layout.ThumbnailWidth) < 0.01)
        {
            return;
        }

        _wheel.Stop();
        var anchor = _layout.GetAnchor(_offsetY);
        RebuildLayout();
        _offsetY = _layout.GetOffset(anchor);
        ClampOffset();
        ScrollOwner?.InvalidateScrollInfo();
    }

    private void RebuildLayout()
    {
        _layout = new ThumbnailLayout(_pageSizes, ImageWidth);
        ClampOffset();
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateVisual();
        OnLayoutChanged();
    }

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    // ---------------------------------------------------------------- layout

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? _layout.TotalWidth : availableSize.Width;
        var h = double.IsInfinity(availableSize.Height) ? _layout.TotalHeight : availableSize.Height;
        return new Size(w, h);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_viewport != finalSize)
        {
            _viewport = finalSize;
            ClampOffset();
            ScrollOwner?.InvalidateScrollInfo();
            OnViewportChanged();
        }

        return finalSize;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _dpiScale = newDpi.DpiScaleX;
        OnLayoutChanged();
        InvalidateVisual();
    }

    // ---------------------------------------------------------------- IScrollInfo (vertical only)

    public bool CanVerticallyScroll { get; set; } = true;
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _viewport.Width;
    public double ExtentHeight => _layout.TotalHeight;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => _offsetY;
    public ScrollViewer? ScrollOwner
    {
        get => _scrollOwner;
        set
        {
            if (ReferenceEquals(_scrollOwner, value))
            {
                return;
            }

            if (_scrollOwner is not null)
            {
                _scrollOwner.SizeChanged -= OnScrollOwnerSizeChanged;
            }

            _scrollOwner = value;
            if (value is not null)
            {
                value.SizeChanged += OnScrollOwnerSizeChanged;
            }
        }
    }


    public void LineUp() => SetVerticalOffset(_offsetY - LineScrollAmount);
    public void LineDown() => SetVerticalOffset(_offsetY + LineScrollAmount);
    public void LineLeft()
    {
    }

    public void LineRight()
    {
    }

    public void PageUp() => SetVerticalOffset(_offsetY - (_viewport.Height * 0.9));
    public void PageDown() => SetVerticalOffset(_offsetY + (_viewport.Height * 0.9));
    public void PageLeft()
    {
    }

    public void PageRight()
    {
    }

    // Normally the panel handles the wheel itself (OnMouseWheel); these are only reached if the ScrollViewer gets it.
    public void MouseWheelUp() => ScrollByWheel(ScrollSpeedCalculator.NotchDelta, fast: false);
    public void MouseWheelDown() => ScrollByWheel(-ScrollSpeedCalculator.NotchDelta, fast: false);
    public void MouseWheelLeft()
    {
    }

    public void MouseWheelRight()
    {
    }

    public void SetHorizontalOffset(double offset)
    {
    }

    /// <summary>Every offset change except a wheel animation step stops a running wheel animation.</summary>
    public void SetVerticalOffset(double offset)
    {
        _wheel.Stop();
        ApplyVerticalOffset(offset);
    }

    private void ApplyVerticalOffset(double offset)
    {
        var old = _offsetY;
        _offsetY = offset;
        ClampOffset();
        if (Math.Abs(old - _offsetY) < 0.01)
        {
            return;
        }

        ScrollOwner?.InvalidateScrollInfo();
        InvalidateVisual();
        OnViewportChanged();
    }

    public Rect MakeVisible(Visual visual, Rect rectangle) => rectangle;

    /// <summary>Scrolls minimally so the cell of <paramref name="page"/> is fully visible.</summary>
    public void ScrollIntoView(int page)
    {
        if (page < 0 || page >= PageCount || _viewport.Height <= 0)
        {
            return;
        }

        var cell = _layout.GetCellRect(page);
        if (cell.Top < _offsetY)
        {
            SetVerticalOffset(cell.Top);
        }
        else if (cell.Bottom > _offsetY + _viewport.Height)
        {
            SetVerticalOffset(cell.Bottom - _viewport.Height);
        }
    }

    private void ClampOffset() => _offsetY = Math.Clamp(_offsetY, 0, MaxOffset);

    private double MaxOffset => Math.Max(0, _layout.TotalHeight - _viewport.Height);

    // ---------------------------------------------------------------- wheel

    /// <summary>
    /// Wheel scrolling handled by the panel itself (see <see cref="PdfCanvas"/>): proportional to the delta, a third
    /// of a thumbnail cell per notch at 100 %, Shift+wheel three times as far, optionally eased.
    /// </summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Handled || PageCount == 0)
        {
            return;
        }

        ScrollByWheel(e.Delta, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
        e.Handled = true;
    }

    /// <summary>Sidebar wheel speed in percent (25..300, settings dialog).</summary>
    public double WheelSpeedPercent { get; set; } = ScrollSpeedCalculator.DefaultPercent;

    /// <summary>Eases whole wheel notches (settings dialog).</summary>
    public bool SmoothScrolling
    {
        get => _wheel.SmoothScrolling;
        set => _wheel.SmoothScrolling = value;
    }

    /// <summary>Number of wheel events applied (diagnostics: detects double processing of one event).</summary>
    internal int WheelScrollSteps { get; private set; }

    /// <summary>A wheel animation is running (UI test).</summary>
    internal bool IsWheelAnimating => _wheel.IsAnimating;

    private double _loggedWheelNotch = double.NaN;

    private void ScrollByWheel(double delta, bool fast)
    {
        WheelScrollSteps++;
        if (PageCount == 0)
        {
            return;
        }

        var top = Math.Clamp(_layout.GetPageAt(_offsetY), 0, PageCount - 1);
        var cellHeight = _layout.GetCellRect(top).Height;
        var lines = SystemParameters.WheelScrollLines;
        var offset = ScrollSpeedCalculator.ForSidebar(delta, WheelSpeedPercent, lines, _viewport.Height, cellHeight, fast);
        var notch = ScrollSpeedCalculator.SidebarNotch(lines, _viewport.Height, cellHeight) * ScrollSpeedCalculator.Factor(WheelSpeedPercent, fast);
        if (Math.Abs(notch - _loggedWheelNotch) > 0.01)
        {
            _loggedWheelNotch = notch;
            AppLog.Info(LogCategory.General, string.Create(CultureInfo.InvariantCulture,
                $"wheel: sidebar {notch:F1} DIP per notch (cell {cellHeight:F0} DIP, WheelScrollLines {lines}, speed {WheelSpeedPercent:F0} %, fast {fast})"));
        }

        _wheel.ScrollBy(offset, ScrollSpeedCalculator.IsNotch(delta));
    }

    // ---------------------------------------------------------------- hooks implemented by the other partial files

    partial void InitializeInteraction();

    partial void OnPagesReset();

    partial void OnLayoutChanged();

    partial void OnViewportChanged();

    partial void DrawCellBackground(DrawingContext dc, int page);

    partial void DrawThumbnail(DrawingContext dc, int page, Rect imageRect);

    partial void DrawCellForeground(DrawingContext dc, int page, Rect imageRect);

    partial void DrawDragOverlay(DrawingContext dc);
}
