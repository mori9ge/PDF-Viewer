using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Scrolling;
using PdfViewer.Core.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Virtualized PDF view. Draws only the visible pages and tiles directly with a DrawingContext, no
/// element per page. Implements <see cref="IScrollInfo"/> so a ScrollViewer provides scroll bars and
/// keyboard scrolling while the canvas owns the (layout-unit) scroll offsets.
/// </summary>
public sealed partial class PdfCanvas : FrameworkElement, IScrollInfo, Theme.IThemedDrawing
{
    private const double LineScrollAmount = 48;
    private static readonly TimeSpan ViewportUpdateInterval = TimeSpan.FromMilliseconds(30);

    /// <summary>Lowest render level; its tiles are requested first for every visible page as instant preview.</summary>
    private static readonly int PreviewLevel = ZoomLevels.Percents[0];

    // Tile requests: previews first, then visible tiles, then prefetch (ViewportCalculator priorities >= 0).
    private const double PreviewPriority = -1e6;

    private static Brush BackgroundBrush => Theme.DesignTokens.DocumentBackgroundBrush;
    private static readonly Brush PlaceholderBrush = Theme.DesignTokens.PagePlaceholderBrush;
    private static Brush ShadowBrush => Theme.DesignTokens.PageShadowBrush;

    /// <summary>A layer with aliased edges (<see cref="RenderOptions.SetEdgeMode"/> has no effect on a <see cref="DrawingVisual"/>).</summary>
    private sealed class AliasedVisual : DrawingVisual
    {
        public AliasedVisual() => VisualEdgeMode = EdgeMode.Aliased;
    }

    /// <summary>Pages, tiles and ink: aliased edges.</summary>
    private readonly DrawingVisual _pageLayer = new AliasedVisual();

    /// <summary>Stored text boxes above the pages: smooth edges like the text of the page.</summary>
    private readonly DrawingVisual _textBoxLayer = new();

    /// <summary>Selection, frames and diagnostics above the text boxes: aliased edges.</summary>
    private readonly DrawingVisual _overlayLayer = new AliasedVisual();

    private readonly DispatcherTimer _updateTimer;
    private readonly Dictionary<int, TileGrid> _grids = new();
    private readonly List<TileSpec> _missingScratch = new();
    private DocumentSession? _session;
    private DocumentLayout _layout = new(Array.Empty<SizeD>(), 1);
    private IReadOnlyList<PageRef> _layoutPages = Array.Empty<PageRef>();
    private double _zoom = 1;
    private Vector _offset;
    private Size _viewport;
    private double _dpiScale = 1;
    private int _redrawQueued;
    private readonly WheelScroller _wheel;

    /// <summary>Horizontal wheel scrolling (WM_MOUSEHWHEEL, Shift+wheel), independent of the vertical one (diagonal gestures).</summary>
    private readonly WheelScroller _wheelX;

    void Theme.IThemedDrawing.OnThemeChanged() => InvalidateVisual();

    public PdfCanvas()
    {
        Theme.ThemeResources.Follow(this);
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);

        // Aliased edges keep adjacent tiles seamless when they are drawn at fractional scale. Set per layer, never on the
        // canvas: children inherit it and cannot switch it off again, which made the text of text boxes jagged (decision 178).
        RenderOptions.SetEdgeMode(_editorLayer, EdgeMode.Aliased);
        AddVisualChild(_pageLayer);
        AddVisualChild(_textBoxLayer);
        AddVisualChild(_overlayLayer);

        // Form field editors and text box editors on the page keep the plain WPF look (not the app's control styles, M7):
        // they must match the field's size and font exactly.
        Theme.ThemeResources.UsePlainControls(Resources);

        _updateTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = ViewportUpdateInterval };
        _updateTimer.Tick += (_, _) =>
        {
            _updateTimer.Stop();
            UpdateRequests();
        };

        // Touch pinch/pan arrive as manipulations; mouse input is unaffected.
        IsManipulationEnabled = true;
        _wheel = new WheelScroller(() => _offset.Y, () => Math.Max(0, _layout.TotalHeight - _viewport.Height), y => ApplyOffset(new Vector(_offset.X, y)));
        _wheelX = new WheelScroller(() => _offset.X, () => HorizontalScroll.MaxOffset(_layout.TotalWidth, _viewport.Width), x => ApplyOffset(new Vector(x, _offset.Y)));
        Loaded += (_, _) => ApplyDpi(VisualTreeHelper.GetDpi(this).DpiScaleX);
        InitializeHorizontalScrolling();
    }

    /// <summary>Raised when zoom, current page or document changed (for the toolbar).</summary>
    public event EventHandler? ViewChanged;

    public DocumentSession? Session => _session;

    public double Zoom => _zoom;

    public int PageCount => _session?.PageCount ?? 0;

    /// <summary>Page shown at one third of the viewport height (what the user is reading).</summary>
    public int CurrentPage => PageCount == 0 ? -1 : _layout.GetPageIndexAt(_offset.Y + (_viewport.Height / 3));

    public DocumentLayout Layout => _layout;

    /// <summary>
    /// Binds the view to a document (decision 59: one canvas per window, bound to the active tab's session). The view
    /// state the session was left with (zoom, scroll position, text selection) is restored; a session shown for the first
    /// time starts at the top, horizontally centered, with the current zoom. Call <see cref="CaptureState"/> for the old
    /// session first. Search hits are shown by the window's search controller (decision 67).
    /// </summary>
    public void SetSession(DocumentSession? session)
    {
        if (_session is not null)
        {
            _session.TileReady -= OnTileReady;
            _session.PagesChanged -= OnPagesChanged;
            _session.TextLoaded -= OnTextLoaded;
        }

        var oldSession = _session;
        _session = session;
        if (session is not null)
        {
            session.TileReady += OnTileReady;
            session.PagesChanged += OnPagesChanged;
            session.TextLoaded += OnTextLoaded;
        }

        StopWheel();
        _rotatedPages.Clear();
        _revisions.Clear();
        AttachAnnotations(oldSession, session);
        AttachForms(oldSession, session);
        AttachLinks(oldSession, session);
        OnSessionChanged();
        var view = session?.View ?? Core.Sessions.ViewState.Initial;
        if (view.IsSet && !double.IsNaN(view.Zoom))
        {
            _zoom = ZoomLevels.Clamp(view.Zoom);
        }

        RebuildLayout();

        // Documents with landscape pages are wider than their portrait pages: start horizontally centered. A state captured
        // in a viewport of another size (the tab came from another window) is restored in page coordinates (decision 88).
        var restored = view.IsSet ? Core.Sessions.ViewAnchoring.Restore(view, _layout, new SizeD(_viewport.Width, _viewport.Height)) : default;
        _offset = view.IsSet
            ? new Vector(restored.X, restored.Y)
            : new Vector(Math.Max(0, (_layout.TotalWidth - _viewport.Width) / 2), 0);
        ClampOffset();
        if (session is not null)
        {
            Selection.Restore(session.TextSelection);
        }

        ScrollOwner?.InvalidateScrollInfo();
        InvalidateVisual();
        ScheduleUpdate();
        RaiseViewChanged();
    }

    /// <summary>
    /// Stores the view state of the bound session (zoom, scroll position, current page, text selection) in the session,
    /// so <see cref="SetSession"/> can restore it; edits in progress (form field, text box) are committed first. The
    /// search is kept by the window's search controller (<c>SearchController.Detach</c>).
    /// </summary>
    public void CaptureState()
    {
        if (_session is not { } session)
        {
            return;
        }

        CommitPendingEdits();
        session.View = Core.Sessions.ViewAnchoring.Capture(_layout, _offset.X, _offset.Y, new SizeD(_viewport.Width, _viewport.Height), Math.Max(0, CurrentPage)) with { Zoom = _zoom };
        session.TextSelection = Selection.Capture();
    }

    /// <summary>Commits a form field being edited, a text box and a comment being written (before the document is left or saved).</summary>
    public void CommitPendingEdits()
    {
        CloseFormEditor(commit: true);
        CommitTextBoxEdit();
        CommitComment();
        CancelArea();
        CancelTextBoxGestures();
        CancelStroke();
    }

    /// <summary>Sets the zoom keeping the document point under <paramref name="anchor"/> (view coordinates) fixed.</summary>
    public void SetZoom(double zoom, Point? anchor = null)
    {
        zoom = ZoomLevels.Clamp(zoom);
        if (Math.Abs(zoom - _zoom) < 1e-9)
        {
            return;
        }

        var a = anchor ?? new Point(_viewport.Width / 2, _viewport.Height / 2);
        var before = ViewToLayout(a);
        var page = PageCount > 0 ? _layout.GetPageIndexAt(before.Y) : -1;
        var pagePoint = page >= 0 ? _layout.ToPagePoint(page, before) : default;

        StopWheel();
        _zoom = zoom;
        RebuildLayout();

        if (page >= 0)
        {
            // The document point under the anchor stays there; horizontally clamped, or centered when the content fits.
            var after = _layout.ToLayoutPoint(page, pagePoint);
            _offset = new Vector(HorizontalScroll.AnchoredOffset(after.X, a.X, _layout.TotalWidth, _viewport.Width), after.Y - a.Y);
        }

        ClampOffset();
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateVisual();
        ScheduleUpdate();
        RaiseViewChanged();
    }

    public void GoToPage(int pageIndex)
    {
        if (PageCount == 0)
        {
            return;
        }

        // The top edge of the page lands at the top of the viewport (the first page keeps its margin).
        pageIndex = Math.Clamp(pageIndex, 0, PageCount - 1);
        SetVerticalOffset(pageIndex == 0 ? 0 : _layout.GetPageRect(pageIndex).Top);
    }

    // ---------------------------------------------------------------- coordinates

    /// <summary>Horizontal centering when the document is narrower than the viewport.</summary>
    private double HorizontalShift => HorizontalScroll.CenteringShift(_layout.TotalWidth, _viewport.Width);

    private RectD VisibleLayoutRect => new(_offset.X - HorizontalShift, _offset.Y, _viewport.Width, _viewport.Height);

    private PointD ViewToLayout(Point p) => new(p.X + _offset.X - HorizontalShift, p.Y + _offset.Y);

    private Point LayoutToView(PointD p) => new(p.X - _offset.X + HorizontalShift, p.Y - _offset.Y);

    /// <summary>Page rectangle in view coordinates, origin snapped to device pixels so tiles stay crisp.</summary>
    private Rect PageViewRect(int page)
    {
        var r = _layout.GetPageRect(page);
        var origin = LayoutToView(new PointD(r.X, r.Y));
        var x = Math.Round(origin.X * _dpiScale) / _dpiScale;
        var y = Math.Round(origin.Y * _dpiScale) / _dpiScale;
        return new Rect(x, y, r.Width, r.Height);
    }

    /// <summary>
    /// Page coordinates (text, selection, search hits; the user rotation not applied) to view coordinates through the
    /// central <see cref="PageTransform"/>, which applies the page's rotation.
    /// </summary>
    private Rect PageTextToView(int page, Rect pageViewRect, RectD pageRect)
    {
        var r = PageTextTransform(page, pageViewRect).ToView(pageRect);
        return new Rect(r.X, r.Y, r.Width, r.Height);
    }

    /// <summary>The page transform anchored at the (device-pixel snapped) view rectangle of the page.</summary>
    private PageTransform PageTextTransform(int page, Rect pageViewRect) =>
        _layout.GetPageTransform(page) with { Origin = new PointD(pageViewRect.X, pageViewRect.Y) };

    /// <summary>Display points (rotated page as rendered, e.g. tiles) to view coordinates for a page whose view rectangle is known.</summary>
    private Rect PageToView(Rect pageViewRect, RectD pageRect) =>
        new(pageViewRect.X + (pageRect.X * _layout.Scale), pageViewRect.Y + (pageRect.Y * _layout.Scale), pageRect.Width * _layout.Scale, pageRect.Height * _layout.Scale);

    private TileGrid CurrentGrid() => GetGrid(ZoomLevels.Quantize(_zoom));

    /// <summary>Tile grid per render level for the current DPI (cleared when DPI changes).</summary>
    private TileGrid GetGrid(int level)
    {
        if (!_grids.TryGetValue(level, out var grid))
        {
            grid = new TileGrid(level, _dpiScale);
            _grids[level] = grid;
        }

        return grid;
    }

    // ---------------------------------------------------------------- rendering

    protected override void OnRender(DrawingContext drawingContext)
    {
        var start = Stopwatch.GetTimestamp();
        drawingContext.DrawRectangle(BackgroundBrush, null, new Rect(RenderSize));
        if (DrawLayers() is not { } drawn)
        {
            return;
        }

        var elapsed = Stopwatch.GetTimestamp() - start;
        drawn.Session.Perf.RecordFrame(elapsed);
        if (elapsed * 1000 / Stopwatch.Frequency > 16)
        {
            AppLog.Info(LogCategory.General, $"perf: slow frame {elapsed * 1000.0 / Stopwatch.Frequency:F1} ms (pages {drawn.First + 1}-{drawn.Last + 1})");
        }
    }

    /// <summary>Draws the visible pages into the three layers; without a document the layers become empty (null).</summary>
    private (DocumentSession Session, int First, int Last)? DrawLayers()
    {
        using var pages = _pageLayer.RenderOpen();
        using var textBoxes = _textBoxLayer.RenderOpen();
        using var overlays = _overlayLayer.RenderOpen();
        if (_session is not { } session)
        {
            return null;
        }

        var visible = VisibleLayoutRect;
        var grid = CurrentGrid();
        var (first, last) = _layout.GetPagesInRange(visible.Top, visible.Bottom);
        _searchPatches.BeginFrame();
        for (var page = first; page <= last; page++)
        {
            var pageRect = PageViewRect(page);
            pages.DrawRectangle(ShadowBrush, null, new Rect(pageRect.X + 2, pageRect.Y + 3, pageRect.Width, pageRect.Height));
            pages.DrawRectangle(PlaceholderBrush, null, pageRect);
            if (Theme.DesignTokens.PageEdgePen is { } edge)
            {
                pages.DrawRectangle(null, edge, Rect.Inflate(pageRect, 0.5, 0.5));
            }

            DrawPageTiles(pages, session, page, pageRect, grid, visible, CollectSearchHits(session, page, pageRect));
            DrawPageAnnotations(pages, textBoxes, overlays, session, page, pageRect);
            DrawPageComments(textBoxes, overlays, session, page, pageRect);
            DrawPageOverlays(overlays, session, page, pageRect);
            DrawFormFocus(overlays, page, pageRect);
            DrawTextDebug(overlays, session, page, pageRect);
        }

        if (_stroke is not null)
        {
            RenderInkPreview(); // keeps the live stroke in place while scrolling or zooming
        }

        PlaceFormEditor(); // the field editor follows scrolling, zooming and rotation
        if (_textBoxEdit is not null || _textBoxCreate is not null || _textBoxDrag is not null)
        {
            RenderTextBoxOverlay(); // ... and so do the box being edited, drawn or dragged
        }

        if (OpenComment is not null)
        {
            OpenCommentMoved?.Invoke(this, EventArgs.Empty); // ... and the card of the open comment
        }

        DrawDebugOverlay(overlays, session, grid, first, last);
        DrawTextDebugLegend(overlays);
        return (session, first, last);
    }

    private void DrawPageTiles(DrawingContext dc, DocumentSession session, int page, Rect pageViewRect, TileGrid grid, RectD visible, List<(Rect View, bool Current)> hits)
    {
        var pageLayoutRect = _layout.GetPageRect(page);
        var region = pageLayoutRect.Intersect(visible);
        if (region.IsEmpty)
        {
            return;
        }

        var size = session.PageSizes[page];
        var pageRef = session.PageAt(page);
        var revision = session.TileRevision(pageRef);
        var previousRevision = TrackRevision(pageRef, revision);
        var regionPts = new RectD((region.X - pageLayoutRect.X) / _layout.Scale, (region.Y - pageLayoutRect.Y) / _layout.Scale, region.Width / _layout.Scale, region.Height / _layout.Scale);

        // Which tiles of the current level are missing?
        var missing = _missingScratch;
        missing.Clear();
        var (c0, c1, r0, r1) = grid.GetTileRange(regionPts, size);
        for (var row = r0; row <= r1; row++)
        {
            for (var col = c0; col <= c1; col++)
            {
                var spec = grid.GetTile(pageRef, col, row, size, revision);
                if (!session.Tiles.Contains(spec.Key))
                {
                    missing.Add(spec);
                }
            }
        }

        // Fallback: scaled tiles of other levels, coarse to fine, only where current tiles are missing.
        // Together with the preview level this means a page never flashes white while sharp tiles load.
        if (missing.Count > 0)
        {
            // Lowest layer: tiles of the page's previous rotation, drawn rotated (right after rotating a page).
            if (_rotatedPages.Contains(Core.Text.PageTextCache.Key(pageRef)))
            {
                DrawRotatedFallback(dc, session, pageRef, pageViewRect, size, missing, revision);
            }

            foreach (var level in ZoomLevels.Percents)
            {
                if (level != grid.ZoomLevel)
                {
                    DrawFallbackLevel(dc, session, pageRef, pageViewRect, size, GetGrid(level), missing, revision, hits);
                }
            }

            // Highlights just changed: the sharp tiles of the previous state stay visible (on top of the blurry
            // fallback) until the new ones arrive, so marking or undoing never flickers.
            if (previousRevision is { } previous)
            {
                DrawFallbackLevel(dc, session, pageRef, pageViewRect, size, grid, missing, previous, hits);
            }
        }

        // Current level on top. TryGet (not Peek) so the cache hit rate reflects what the user sees.
        for (var row = r0; row <= r1; row++)
        {
            for (var col = c0; col <= c1; col++)
            {
                var spec = grid.GetTile(pageRef, col, row, size, revision);
                if (session.Tiles.TryGet(spec.Key, out var bitmap))
                {
                    var tileView = PageToView(pageViewRect, spec.SourceRect);
                    dc.DrawImage(bitmap, tileView);
                    if (hits.Count > 0)
                    {
                        DrawSearchPatches(dc, bitmap, tileView, hits);
                    }
                }
            }
        }
    }

    /// <summary>Current and previous highlight revision per source page (fallback while new tiles render).</summary>
    private readonly Dictionary<PageRef, (long Current, long Previous)> _revisions = new();

    /// <summary>Records the page's current highlight revision; returns the one before if it changed, else null.</summary>
    private long? TrackRevision(PageRef pageRef, long revision)
    {
        var key = AnnotationStore.Key(pageRef);
        if (!_revisions.TryGetValue(key, out var r))
        {
            _revisions[key] = (revision, revision);
            return null;
        }

        if (r.Current != revision)
        {
            r = (revision, r.Current);
            _revisions[key] = r;
        }

        return r.Previous != revision ? r.Previous : null;
    }

    private void DrawFallbackLevel(DrawingContext dc, DocumentSession session, PageRef pageRef, Rect pageViewRect, SizeD size, TileGrid levelGrid, List<TileSpec> missing, long revision, List<(Rect View, bool Current)> hits)
    {
        foreach (var hole in missing)
        {
            var (c0, c1, r0, r1) = levelGrid.GetTileRange(hole.SourceRect, size);
            for (var row = r0; row <= r1; row++)
            {
                for (var col = c0; col <= c1; col++)
                {
                    var key = new TileKey(pageRef, col, row, levelGrid.ZoomLevel, revision);
                    if (session.Tiles.TryPeek(key, out var bitmap))
                    {
                        // Clip to the hole: neighbouring sharp tiles must not be covered by a blurry one.
                        var spec = levelGrid.GetTile(pageRef, col, row, size);
                        var tileView = PageToView(pageViewRect, spec.SourceRect);
                        dc.PushClip(new RectangleGeometry(PageToView(pageViewRect, hole.SourceRect)));
                        dc.DrawImage(bitmap, tileView);
                        if (hits.Count > 0)
                        {
                            DrawSearchPatches(dc, bitmap, tileView, hits); // blurry until the sharp tile arrives, like the tile itself
                        }

                        dc.Pop();
                    }
                }
            }
        }
    }

    /// <summary>
    /// Fallback after rotating a page: cached tiles of the same source page in another rotation (any level, coarse to
    /// fine) are drawn rotated into the holes until the sharp tiles of the new rotation arrive. Tile rectangles are
    /// mapped between the rotations with <see cref="PageTransform.RotateDisplayRect"/>.
    /// </summary>
    private void DrawRotatedFallback(DrawingContext dc, DocumentSession session, PageRef pageRef, Rect pageViewRect, SizeD size, List<TileSpec> missing, long revision)
    {
        var unrotated = pageRef.SwapsSides ? new SizeD(size.Height, size.Width) : size;
        for (var other = 0; other < 360; other += 90)
        {
            if (other == pageRef.Rotation)
            {
                continue;
            }

            var otherRef = pageRef with { Rotation = other };
            var otherSize = otherRef.Apply(unrotated);
            var angle = PageRef.NormalizeRotation(pageRef.Rotation - other);
            foreach (var level in ZoomLevels.Percents)
            {
                var levelGrid = GetGrid(level);
                foreach (var hole in missing)
                {
                    var holeInOther = PageTransform.RotateDisplayRect(hole.SourceRect, unrotated, pageRef.Rotation, other);
                    var (c0, c1, r0, r1) = levelGrid.GetTileRange(holeInOther, otherSize);
                    for (var row = r0; row <= r1; row++)
                    {
                        for (var col = c0; col <= c1; col++)
                        {
                            if (!session.Tiles.TryPeek(new TileKey(otherRef, col, row, level, revision), out var bitmap))
                            {
                                continue;
                            }

                            var spec = levelGrid.GetTile(otherRef, col, row, otherSize);
                            var target = PageToView(pageViewRect, PageTransform.RotateDisplayRect(spec.SourceRect, unrotated, other, pageRef.Rotation));
                            dc.PushClip(new RectangleGeometry(PageToView(pageViewRect, hole.SourceRect)));
                            DrawImageRotated(dc, bitmap, target, angle);
                            dc.Pop();
                        }
                    }
                }
            }
        }
    }

    /// <summary>Draws <paramref name="image"/> rotated clockwise by <paramref name="angle"/> so that it fills <paramref name="target"/>.</summary>
    internal static void DrawImageRotated(DrawingContext dc, ImageSource image, Rect target, int angle)
    {
        if (angle == 0)
        {
            dc.DrawImage(image, target);
            return;
        }

        var center = new Point(target.X + (target.Width / 2), target.Y + (target.Height / 2));
        var (w, h) = angle is 90 or 270 ? (target.Height, target.Width) : (target.Width, target.Height);
        dc.PushTransform(new RotateTransform(angle, center.X, center.Y));
        dc.DrawImage(image, new Rect(center.X - (w / 2), center.Y - (h / 2), w, h));
        dc.Pop();
    }

    private void UpdateRequests()
    {
        var session = _session;
        if (session is null || _viewport.Width <= 0 || _viewport.Height <= 0)
        {
            return;
        }

        var grid = CurrentGrid();
        long RevisionAt(int p) => session.TileRevision(session.PageAt(p));
        var requests = ViewportCalculator.Calculate(_layout, VisibleLayoutRect, grid, session.PageAt, prefetchFactor: 0.5, revisionAt: RevisionAt);

        // Low-resolution previews of the visible pages come first: cheap (one small tile per page) and
        // they give the fallback display something to show immediately while sharp tiles render.
        if (grid.ZoomLevel != PreviewLevel)
        {
            var previewGrid = GetGrid(PreviewLevel);
            foreach (var r in ViewportCalculator.Calculate(_layout, VisibleLayoutRect, previewGrid, session.PageAt, prefetchFactor: 0, revisionAt: RevisionAt))
            {
                requests.Add(r with { Priority = PreviewPriority + r.Priority });
            }
        }

        session.Scheduler.Update(requests.Where(r => !session.Tiles.Contains(r.Tile.Key) && !session.IsFailed(r.Tile.Key)));

        // Scrolling or zooming gives tile rendering the turn before the background index; the index follows the page in view.
        var moved = _offset != _lastRequestOffset || _zoom != _lastRequestZoom;
        _lastRequestOffset = _offset;
        _lastRequestZoom = _zoom;
        session.NoteViewport(CurrentPage, interaction: moved);

        // Text of visible pages (and one page around) is loaded in the background for hit testing.
        var visible = VisibleLayoutRect;
        var (first, last) = _layout.GetPagesInRange(visible.Top - visible.Height, visible.Bottom + visible.Height);
        session.Text.SetWanted(Enumerable.Range(first, Math.Max(0, last - first + 1)).Select(p => (p, (double)Math.Abs(p - CurrentPage))));
        RequestVisibleLinks(session);
    }

    /// <summary>Offset and zoom of the last tile request (did the view move since?).</summary>
    private Vector _lastRequestOffset;
    private double _lastRequestZoom;

    private void ScheduleUpdate()
    {
        // Throttled, not debounced: during continuous scrolling requests still go out every interval.
        if (!_updateTimer.IsEnabled)
        {
            _updateTimer.Start();
        }
    }

    private void OnTileReady(TileKey key) => QueueRedraw();

    private void OnTextLoaded(PageText text)
    {
        QueueRedraw();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            OnPageTextAvailable(text);
            RevealPendingSearchHit();
        });
    }

    /// <summary>Coalesces redraw requests from worker threads into one InvalidateVisual per frame.</summary>
    private void QueueRedraw()
    {
        if (Interlocked.Exchange(ref _redrawQueued, 1) == 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                Interlocked.Exchange(ref _redrawQueued, 0);
                InvalidateVisual();
            });
        }
    }

    private void RebuildLayout()
    {
        _layoutPages = _session?.Model.Pages ?? Array.Empty<PageRef>();
        var sizes = _session?.PageSizes ?? Array.Empty<SizeD>();
        var rotations = sizes.Count == _layoutPages.Count ? _layoutPages.Select(p => p.Rotation).ToArray() : null;
        _layout = new DocumentLayout(sizes, _zoom, rotations: rotations);
        ClampOffset();
        ScrollOwner?.InvalidateScrollInfo();
    }

    /// <summary>
    /// The page list changed (pages moved, inserted, deleted or rotated). Only the layout is rebuilt: tiles and texts
    /// are cached per source page and stay valid, so unchanged pages appear immediately without re-rendering.
    /// The page being read (at one third of the viewport, see <see cref="CurrentPage"/>) keeps its screen position,
    /// wherever it moved to; if it was deleted, the page now at its index is shown. Text selection and search hits
    /// address displayed page numbers and are therefore cleared; an open search runs again (<see cref="SearchInvalidated"/>).
    /// </summary>
    private void OnPagesChanged(object? sender, PageListChangedEventArgs e)
    {
        var oldPages = _layoutPages;
        var anchorY = _offset.Y + (_viewport.Height / 3);
        var anchorIndex = oldPages.Count > 0 ? _layout.GetPageIndexAt(anchorY) : -1;
        var within = anchorIndex >= 0 ? anchorY - _layout.GetPageRect(anchorIndex).Top : 0;
        var anchorHeight = anchorIndex >= 0 ? _layout.GetPageRect(anchorIndex).Height : 0;
        var anchorRef = anchorIndex >= 0 ? oldPages[anchorIndex] : default;
        RememberRotatedPages(oldPages, _session?.Model.Pages ?? Array.Empty<PageRef>());

        StopWheel();
        EndDrag();
        _linkClick.Cancel();
        HideLinkTip();
        OnPagesChangedForForms();
        CommitTextBoxEdit();
        CommitComment(); // it stands at a page of the old list
        CancelArea();
        CancelTextBoxGestures();
        Selection.Clear();
        _selectionRects.Clear();
        ClearSearch();
        _textDebugGeometry.Clear();
        _textDebugLogged.Clear();
        RebuildLayout();

        if (anchorIndex >= 0 && PageCount > 0)
        {
            var newIndex = FindNear(_layoutPages, anchorRef, anchorIndex);
            if (newIndex >= 0)
            {
                // Same page (same size): same position on screen.
                _offset = new Vector(_offset.X, _layout.GetPageRect(newIndex).Top + within - (_viewport.Height / 3));
            }
            else if (anchorIndex < PageCount && IsSameSourcePage(_layoutPages[anchorIndex], anchorRef))
            {
                // The page was rotated (new PageRef, new height): it stays the current page, and the point at one
                // third of the viewport keeps its relative position within the page, so the view does not jump.
                var rect = _layout.GetPageRect(anchorIndex);
                var ratio = anchorHeight > 0 ? Math.Clamp(within / anchorHeight, 0, 1) : 0;
                _offset = new Vector(_offset.X, rect.Top + (ratio * rect.Height) - (_viewport.Height / 3));
            }
            else
            {
                // The page was deleted: show the page now at its index.
                newIndex = Math.Clamp(anchorIndex, 0, PageCount - 1);
                var rect = _layout.GetPageRect(newIndex);
                _offset = new Vector(_offset.X, rect.Top + Math.Clamp(within, 0, rect.Height) - (_viewport.Height / 3));
            }

            ClampOffset();
        }

        ScrollOwner?.InvalidateScrollInfo();
        InvalidateVisual();
        ScheduleUpdate();
        RaiseViewChanged();
        RaiseSearchInvalidated(); // an open search runs again on the new page list
    }

    private static bool IsSameSourcePage(PageRef a, PageRef b) => a.SourceId == b.SourceId && a.SourcePageIndex == b.SourcePageIndex;

    /// <summary>
    /// Source pages shown in more than one rotation in this session (key: rotation 0). Only these look for tiles of
    /// another rotation as fallback, so unrotated pages pay nothing for it.
    /// </summary>
    private readonly HashSet<PageRef> _rotatedPages = new();

    /// <summary>Rotating never moves pages, so a rotated page is at the same index with another rotation.</summary>
    private void RememberRotatedPages(IReadOnlyList<PageRef> oldPages, IReadOnlyList<PageRef> newPages)
    {
        if (oldPages.Count != newPages.Count)
        {
            return;
        }

        for (var i = 0; i < newPages.Count; i++)
        {
            if (oldPages[i].Rotation != newPages[i].Rotation && IsSameSourcePage(oldPages[i], newPages[i]))
            {
                _rotatedPages.Add(Core.Text.PageTextCache.Key(newPages[i]));
            }
        }
    }

    /// <summary>Index of <paramref name="page"/> closest to <paramref name="near"/>, or -1.</summary>
    private static int FindNear(IReadOnlyList<PageRef> pages, PageRef page, int near)
    {
        for (var d = 0; d < pages.Count; d++)
        {
            if (near - d >= 0 && near - d < pages.Count && pages[near - d] == page)
            {
                return near - d;
            }

            if (near + d < pages.Count && pages[near + d] == page)
            {
                return near + d;
            }

            if (near - d < 0 && near + d >= pages.Count)
            {
                break;
            }
        }

        return -1;
    }

    private void RaiseViewChanged() => ViewChanged?.Invoke(this, EventArgs.Empty);

    private static T Freeze<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    // ---------------------------------------------------------------- layout

    protected override Size MeasureOverride(Size availableSize)
    {
        _editorLayer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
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
            ScheduleUpdate();
            RaiseViewChanged();
        }

        _editorLayer.Arrange(new Rect(finalSize));
        return finalSize;
    }

    // ---------------------------------------------------------------- IScrollInfo

    public bool CanVerticallyScroll { get; set; } = true;
    public bool CanHorizontallyScroll { get; set; } = true;
    public double ExtentWidth => _viewport.Width + HorizontalScroll.MaxOffset(_layout.TotalWidth, _viewport.Width);
    public double ExtentHeight => _layout.TotalHeight;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => _offset.X;
    public double VerticalOffset => _offset.Y;
    public ScrollViewer? ScrollOwner { get; set; }

    public void LineUp() => SetVerticalOffset(_offset.Y - LineScrollAmount);
    public void LineDown() => SetVerticalOffset(_offset.Y + LineScrollAmount);
    public void LineLeft() => SetHorizontalOffset(_offset.X - LineScrollAmount);
    public void LineRight() => SetHorizontalOffset(_offset.X + LineScrollAmount);
    public void PageUp() => SetVerticalOffset(_offset.Y - (_viewport.Height * 0.9));
    public void PageDown() => SetVerticalOffset(_offset.Y + (_viewport.Height * 0.9));
    public void PageLeft() => SetHorizontalOffset(_offset.X - (_viewport.Width * 0.9));
    public void PageRight() => SetHorizontalOffset(_offset.X + (_viewport.Width * 0.9));
    // Normally the canvas handles the wheel itself (OnMouseWheel); these are only reached if the ScrollViewer gets it.
    public void MouseWheelUp() => ScrollByWheel(ScrollSpeedCalculator.NotchDelta, fast: false);
    public void MouseWheelDown() => ScrollByWheel(-ScrollSpeedCalculator.NotchDelta, fast: false);
    public void MouseWheelLeft() => ScrollHorizontallyByWheel(-ScrollSpeedCalculator.NotchDelta);
    public void MouseWheelRight() => ScrollHorizontallyByWheel(ScrollSpeedCalculator.NotchDelta);

    public void SetHorizontalOffset(double offset) => SetOffset(new Vector(offset, _offset.Y));

    public void SetVerticalOffset(double offset) => SetOffset(new Vector(_offset.X, offset));

    public Rect MakeVisible(Visual visual, Rect rectangle) => rectangle;

    /// <summary>Every offset change except a wheel animation step stops a running wheel animation.</summary>
    private void SetOffset(Vector offset)
    {
        StopWheel();
        ApplyOffset(offset);
    }

    private void ApplyOffset(Vector offset)
    {
        var oldPage = CurrentPage;
        _offset = offset;
        ClampOffset();
        HideLinkTip(); // the link moved away from under the pointer
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateVisual();
        ScheduleUpdate();
        if (CurrentPage != oldPage)
        {
            RaiseViewChanged();
        }
    }

    private void ClampOffset()
    {
        var maxY = Math.Max(0, _layout.TotalHeight - _viewport.Height);
        var y = double.IsNaN(_offset.Y) ? 0 : Math.Clamp(_offset.Y, 0, maxY);
        _offset = new Vector(HorizontalScroll.Clamp(_offset.X, _layout.TotalWidth, _viewport.Width), y);
    }
}
