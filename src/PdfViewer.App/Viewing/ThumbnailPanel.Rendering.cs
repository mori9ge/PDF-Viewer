using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core.Scheduling;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Thumbnail rendering: requests the visible cells plus one viewport of buffer above and below (throttled), cancels
/// everything else, draws cached thumbnails and a placeholder (or a cached thumbnail of another size) otherwise.
/// </summary>
public sealed partial class ThumbnailPanel
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(40);

    private DispatcherTimer? _updateTimer;
    private DocumentSession? _session;
    private int _redrawQueued;

    public DocumentSession? Session => _session;

    /// <summary>Shows the pages of a session (or nothing for null).</summary>
    public void SetSession(DocumentSession? session)
    {
        if (_session is not null)
        {
            _session.ThumbnailReady -= OnThumbnailReady;
            _session.PagesChanged -= OnSessionPagesChanged;
            _session.AnnotationsImported -= OnAnnotationsImported;
            _session.Model.AnnotationsChanged -= OnAnnotationsChanged;
            _session.Model.FormValuesChanged -= OnFormValuesChanged;
            _session.FormDisplayChanged -= OnFormDisplayChanged;
            _session.Reloaded -= OnFormDisplayChanged;
        }

        _session = session;
        if (session is not null)
        {
            session.ThumbnailReady += OnThumbnailReady;
            session.PagesChanged += OnSessionPagesChanged;
            session.AnnotationsImported += OnAnnotationsImported;
            session.Model.AnnotationsChanged += OnAnnotationsChanged;
            session.Model.FormValuesChanged += OnFormValuesChanged;
            session.FormDisplayChanged += OnFormDisplayChanged;
            session.Reloaded += OnFormDisplayChanged; // everything visible is requested again
        }

        SetPages(session?.PageSizes ?? Array.Empty<Core.SizeD>());
        if (session is not null && !ReferenceEquals(session.Sidebar, Core.Sessions.SidebarState.Initial))
        {
            // The tab is shown again: selection and scroll position as it was left.
            var state = session.Sidebar;
            Selection.Restore(PageCount, state.SelectedPages, state.Anchor, state.Focus);
            _offsetY = state.Top is { } top ? _layout.GetOffset(top) : state.OffsetY;
            ClampOffset();
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateVisual();
            ScheduleUpdate();
        }
    }

    /// <summary>Stores selection and scroll position in the bound session (its tab is being left).</summary>
    public void CaptureState()
    {
        if (_session is { } session)
        {
            session.Sidebar = new Core.Sessions.SidebarState(Selection.SelectedPages.ToArray(), Selection.Anchor, Selection.Focus, _offsetY) { Top = _layout.GetAnchor(_offsetY) };
        }
    }

    /// <summary>
    /// Thumbnail key of a page at the current size step and DPI. The size of the step counts, not the width drawn: a narrow
    /// sidebar scales the same thumbnail down, so dragging the splitter renders nothing and it is sharp again when widened.
    /// </summary>
    private ThumbnailKey KeyFor(int page, int sizeStep) => KeyFor(_session!.PageAt(page), _pageSizes[page], sizeStep);

    /// <summary>The thumbnail of a page is rendered with at least the pixels it is drawn with (scripted UI test).</summary>
    internal bool IsSharpForTest(int page) =>
        _session is { } session && session.ThumbnailCache.TryPeek(KeyFor(page, _sizeStep), out var bitmap) && bitmap.PixelWidth >= Math.Floor(ImageViewRect(page).Width * _dpiScale);

    private ThumbnailKey KeyFor(Core.Documents.PageRef pageRef, Core.SizeD displaySize, int sizeStep)
    {
        var image = Core.Layout.ThumbnailLayout.FitImage(displaySize, SizeSteps[sizeStep]);
        return new ThumbnailKey(pageRef, Math.Max(1, (int)Math.Round(image.Width * _dpiScale)), Math.Max(1, (int)Math.Round(image.Height * _dpiScale)), _session!.TileRevision(pageRef));
    }

    /// <summary>
    /// Fallback right after rotating a page: a cached thumbnail of the same source page in another rotation (any size),
    /// drawn rotated into the cell until the thumbnail of the new rotation is rendered.
    /// </summary>
    private bool DrawRotatedThumbnail(DrawingContext dc, DocumentSession session, int page, Rect imageRect)
    {
        var pageRef = session.PageAt(page);
        var size = _pageSizes[page];
        for (var other = 0; other < 360; other += 90)
        {
            if (other == pageRef.Rotation)
            {
                continue;
            }

            var otherRef = pageRef with { Rotation = other };
            var swap = (pageRef.QuarterTurns + otherRef.QuarterTurns) % 2 == 1;
            var otherSize = swap ? new Core.SizeD(size.Height, size.Width) : size;
            for (var step = SizeSteps.Count - 1; step >= 0; step--)
            {
                if (session.ThumbnailCache.TryPeek(KeyFor(otherRef, otherSize, step), out var bitmap))
                {
                    PdfCanvas.DrawImageRotated(dc, bitmap, imageRect, Core.Documents.PageRef.NormalizeRotation(pageRef.Rotation - other));
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Highlight revision of the thumbnail last drawn per source page (fallback while a new one renders).</summary>
    private readonly Dictionary<Core.Documents.PageRef, long> _drawnRevision = new();

    partial void DrawThumbnail(DrawingContext dc, int page, Rect imageRect)
    {
        if (_session is not { } session)
        {
            return;
        }

        var pageRef = session.PageAt(page);
        var storeKey = Core.Annotations.AnnotationStore.Key(pageRef);
        var key = KeyFor(page, _sizeStep);
        if (session.ThumbnailCache.TryGet(key, out var bitmap))
        {
            dc.DrawImage(bitmap, imageRect);
            _drawnRevision[storeKey] = key.AnnotationRevision;
        }
        else if (!DrawFallbackThumbnail(dc, session, page, imageRect, key.AnnotationRevision)
            && !(_drawnRevision.TryGetValue(storeKey, out var previous) && DrawFallbackThumbnail(dc, session, page, imageRect, previous)))
        {
            DrawRotatedThumbnail(dc, session, page, imageRect);
        }

        // Ink and text boxes as vector on top (thumbnails contain only the multiplied highlights), through the page transform.
        var annotations = session.Model.GetAnnotations(pageRef);
        var ink = AnnotationVisuals.GetInkDrawing(annotations);
        var boxes = TextBoxVisuals.GetPageDrawing(annotations);
        if (ink is not null || boxes is not null)
        {
            var display = _pageSizes[page];
            var unrotated = pageRef.SwapsSides ? new Core.SizeD(display.Height, display.Width) : display;
            var transform = new Core.Layout.PageTransform(new Core.RectD(0, 0, unrotated.Width, unrotated.Height), pageRef.Rotation, imageRect.Width / display.Width, new Core.PointD(imageRect.X, imageRect.Y));
            var m = transform.ToViewMatrix();
            dc.PushClip(new RectangleGeometry(imageRect));
            dc.PushTransform(new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
            if (ink is not null)
            {
                dc.DrawDrawing(ink);
            }

            if (boxes is not null)
            {
                dc.DrawDrawing(boxes);
            }

            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>A cached thumbnail of another size (and the given highlight revision), scaled.</summary>
    private bool DrawFallbackThumbnail(DrawingContext dc, DocumentSession session, int page, Rect imageRect, long revision)
    {
        for (var step = SizeSteps.Count - 1; step >= 0; step--)
        {
            if (session.ThumbnailCache.TryPeek(KeyFor(page, step) with { AnnotationRevision = revision }, out var other))
            {
                dc.DrawImage(other, imageRect);
                return true;
            }
        }

        return false;
    }

    /// <summary>Worker thread (PDFium lock held): only post.</summary>
    private void OnAnnotationsImported(Core.Documents.PageRef page) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
    {
        InvalidateVisual();
        ScheduleUpdate();
    });

    private void OnAnnotationsChanged(object? sender, Core.Documents.AnnotationsChangedEventArgs e)
    {
        InvalidateVisual();
        ScheduleUpdate();
    }

    // Form values and the field highlight are rendered into thumbnails (part of the key): request again.
    private void OnFormValuesChanged(object? sender, Core.Documents.FormValuesChangedEventArgs e)
    {
        InvalidateVisual();
        ScheduleUpdate();
    }

    private void OnFormDisplayChanged(object? sender, EventArgs e)
    {
        InvalidateVisual();
        ScheduleUpdate();
    }

    partial void OnViewportChanged() => ScheduleUpdate();

    partial void OnLayoutChanged() => ScheduleUpdate();

    private void ScheduleUpdate()
    {
        if (_updateTimer is null)
        {
            _updateTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = UpdateInterval };
            _updateTimer.Tick += (_, _) =>
            {
                _updateTimer.Stop();
                UpdateRequests();
            };
        }

        // Throttled like the main view: requests go out regularly even while scrolling continuously.
        if (!_updateTimer.IsEnabled)
        {
            _updateTimer.Start();
        }
    }

    private void UpdateRequests()
    {
        if (_session is not { } session || _viewport.Height <= 0 || PageCount == 0 || !IsVisible)
        {
            _session?.ThumbnailScheduler.Update(Array.Empty<(ThumbnailKey, double)>());
            return;
        }

        var visibleTop = _offsetY;
        var visibleBottom = _offsetY + _viewport.Height;
        var center = (visibleTop + visibleBottom) / 2;
        var (first, last) = _layout.GetPagesInRange(visibleTop - _viewport.Height, visibleBottom + _viewport.Height);
        var wanted = new List<(ThumbnailKey, double)>();
        for (var page = first; page <= last; page++)
        {
            var key = KeyFor(page, _sizeStep);
            if (session.ThumbnailCache.Contains(key) || session.IsThumbnailFailed(key))
            {
                continue;
            }

            // Visible cells first (by distance to the center), the buffer afterwards.
            var cell = _layout.GetCellRect(page);
            var visible = cell.Bottom >= visibleTop && cell.Top <= visibleBottom;
            wanted.Add((key, (visible ? 0 : 1e9) + Math.Abs(cell.Center.Y - center)));
        }

        session.ThumbnailScheduler.Update(wanted);
    }

    private void OnThumbnailReady(ThumbnailKey key)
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

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsVisibleProperty)
        {
            ScheduleUpdate(); // hidden sidebar: cancel all thumbnail jobs; shown again: request
        }
    }
}
