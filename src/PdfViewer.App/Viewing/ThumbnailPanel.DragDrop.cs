using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>Arguments of <see cref="ThumbnailPanel.FilesDropped"/>.</summary>
public sealed class FilesDroppedEventArgs : EventArgs
{
    internal FilesDroppedEventArgs(DroppedItems items, int insertionIndex)
    {
        Items = items;
        InsertionIndex = insertionIndex;
    }

    /// <summary>The dropped files (empty for image data without a file, see <see cref="Items"/>).</summary>
    public IReadOnlyList<string> Files => Items.Files;

    /// <summary>The files, or image data that becomes a file in the background.</summary>
    internal DroppedItems Items { get; }

    /// <summary>Slot (0..PageCount) at the insertion marker.</summary>
    public int InsertionIndex { get; }
}

/// <summary>
/// Drag and drop in the sidebar.
/// <list type="bullet">
/// <item>Source: dragging selected pages starts only after the system minimum distance
/// (<see cref="SystemParameters.MinimumHorizontalDragDistance"/>), so clicks never become drags. A preview window
/// (thumbnail, stacked with a count for several pages) follows the cursor. Esc cancels (OLE default).</item>
/// <item>Target: an insertion marker between the cells, autoscroll near the top and bottom edge. Pages of this
/// document are moved (<see cref="PageListModel.Move"/>); files (PDF, images) are inserted at the marker.</item>
/// </list>
/// </summary>
public sealed partial class ThumbnailPanel
{
    private const double AutoScrollZone = 36;

    private static readonly Pen MarkerPen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.Accent, 3);
    private static readonly Brush MarkerBrush = Theme.DesignTokens.AccentBrush;

    private int _dragCandidatePage = -1;
    private Point _dragStartPoint;
    private int _dropSlot = -1;
    private double _autoScrollSpeed;
    private DispatcherTimer? _autoScrollTimer;
    private DragPreviewWindow? _preview;

    /// <summary>Files (Explorer, other applications) were dropped onto the sidebar.</summary>
    public event EventHandler<FilesDroppedEventArgs>? FilesDropped;

    /// <summary>Whether pages may be changed right now (false while saving).</summary>
    public Func<bool>? CanEditPages { get; set; }

    /// <summary>
    /// Decides about dropped files (<see cref="DropRouter"/>, phase O1): whether they may be inserted now. Null: always.
    /// A refusal shows the "not allowed" cursor and raises <see cref="DropRefused"/> with a short hint.
    /// </summary>
    public Func<IReadOnlyList<string>, DropDecision>? RouteFiles { get; set; }

    /// <summary>A drag over the sidebar is refused; the argument is the hint for the status bar (may be empty).</summary>
    public event EventHandler<string>? DropRefused;

    /// <summary>
    /// Creates a PDF file with the given pages (display indices, PageRefs) for dragging out to Explorer; returns its path
    /// or null on failure. Null property: no file drag.
    /// </summary>
    public Func<IReadOnlyList<int>, IReadOnlyList<PageRef>, string?>? CreateExportFile { get; set; }

    /// <summary>Selections up to this many pages are exported at drag start (fallback), larger ones lazily. 0 = lazy.</summary>
    public int EagerExportMaxPages { get; set; }

    /// <summary>
    /// Whether the dragged pages may be offered as a file at all, asked when a drag starts (decision 114: pages of a
    /// protected document without owner rights are never offered; the drag still reorders within the sidebar). Null: yes.
    /// </summary>
    public Func<bool>? CanExportFile { get; set; }

    /// <summary>
    /// A page drag ended: the session token, the export file (null if none was made) and whether a target took it. The window
    /// deletes the file (decision 115).
    /// </summary>
    public event Action<string, string?, bool>? PageDragEnded;

    /// <summary>The data object of the running drag (diagnostics and tests).</summary>
    internal PageDragData? CurrentDragData { get; private set; }

    private bool CanEdit => _session is not null && (CanEditPages?.Invoke() ?? true);

    partial void BeginPotentialDrag(int page, MouseButtonEventArgs e)
    {
        _dragCandidatePage = Selection.IsSelected(page) ? page : -1;
        _dragStartPoint = e.GetPosition(this);
    }

    partial void EndPotentialDrag() => _dragCandidatePage = -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragCandidatePage < 0 || e.LeftButton != MouseButtonState.Pressed || IsDragInProgress)
        {
            return;
        }

        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragCandidatePage = -1;
        CancelPendingCollapse();
        StartPageDrag();
    }

    /// <summary>Starts the OLE drag of the selected pages (blocks until the drop; the UI keeps rendering).</summary>
    private void StartPageDrag()
    {
        if (_session is not { } session || Selection.Count == 0)
        {
            return;
        }

        var indices = Selection.SelectedPages.ToList();
        var pages = indices.Select(i => session.Model.Pages[i]).ToList(); // snapshot: also unsaved changes
        var export = CanExportFile?.Invoke() == false ? null : CreateExportFile;
        Func<string?>? factory = export is null ? null : () => export(indices, pages);
        string? eagerFile = null;
        if (factory is not null && indices.Count <= EagerExportMaxPages)
        {
            // Fallback for drop targets that do not request delayed data: create the file now.
            eagerFile = factory();
            var eager = eagerFile;
            factory = () => eager;
        }

        var data = new PageDragData(session.Token, indices, factory);
        CurrentDragData = data;
        IsDragInProgress = true;
        _preview = new DragPreviewWindow(indices.Take(3).Select(PreviewBitmap).ToList(), indices.Count);
        _preview.FollowCursor();
        _preview.Show();
        GiveFeedback += OnGiveFeedback;
        var effect = DragDropEffects.None;
        try
        {
            effect = DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Move);
            AppLog.Info(LogCategory.General, $"page drag: {indices.Count} page(s), effect {effect}, file created {data.FileCreated}, file requests {data.FileRequests}");
        }
        finally
        {
            GiveFeedback -= OnGiveFeedback;
            _preview.Close();
            _preview = null;
            IsDragInProgress = false;
            CurrentDragData = null;
            HideDropMarker();

            // A file only counts as taken if a target asked for it and accepted the drop.
            PageDragEnded?.Invoke(session.Token, data.ExportedFile ?? eagerFile, effect != DragDropEffects.None && data.FileRequests > 0);
        }
    }

    private BitmapSource? PreviewBitmap(int page)
    {
        if (_session is not { } session)
        {
            return null;
        }

        for (var step = SizeSteps.Count - 1; step >= 0; step--)
        {
            if (session.ThumbnailCache.TryPeek(KeyFor(page, step), out var bmp))
            {
                return bmp;
            }
        }

        return null;
    }

    private void OnGiveFeedback(object sender, GiveFeedbackEventArgs e)
    {
        _preview?.FollowCursor();
        e.UseDefaultCursors = true;
        e.Handled = true;
    }

    // ---------------------------------------------------------------- drop target

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        UpdateDrop(e);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        UpdateDrop(e);
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        HideDropMarker();
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        e.Effects = CompleteDrop(e.Data);
        e.Handled = true;
    }

    /// <summary>Performs the drop at the current marker: moves own pages or reports dropped files.</summary>
    internal DragDropEffects CompleteDrop(IDataObject data)
    {
        var slot = _dropSlot;
        var kind = Classify(data, out var indices);
        HideDropMarker();
        if (slot < 0)
        {
            return DragDropEffects.None;
        }

        if (kind == DropKind.OwnPages)
        {
            _session!.Model.Move(indices, slot);
            Focus();
            return DragDropEffects.Move;
        }

        if (kind == DropKind.Files && DroppedData.Materialize(data) is { IsEmpty: false } items)
        {
            // Insert after the drop completed, so the source application is not blocked by our dialogs.
            Dispatcher.BeginInvoke(() => FilesDropped?.Invoke(this, new FilesDroppedEventArgs(items, slot)));
            return DragDropEffects.Copy;
        }

        return DragDropEffects.None;
    }

    private enum DropKind
    {
        None,
        OwnPages,
        Files,
    }

    /// <summary>What is dragged. Never reads FileDrop of a page drag (that would create the export file).</summary>
    private DropKind Classify(IDataObject data, out int[] indices)
    {
        indices = Array.Empty<int>();
        if (data.GetDataPresent(PageDragData.Format))
        {
            // Pages of this document are moved; pages from another window/document arrive as a file.
            if (PageDragData.TryParse(data.GetData(PageDragData.Format), out var token, out indices) && _session is not null && token == _session.Token)
            {
                return DropKind.OwnPages;
            }

            indices = Array.Empty<int>();
        }

        return DroppedData.IsPresent(data) ? DropKind.Files : DropKind.None;
    }

    /// <summary>Asks <see cref="RouteFiles"/> whether dragged files may be inserted; reports a refusal once per drag.</summary>
    private bool FilesAllowed(IDataObject data)
    {
        if (RouteFiles is not { } route)
        {
            return true;
        }

        var decision = route(DroppedData.Peek(data));
        if (decision.IsAllowed)
        {
            _refusedData = null;
            return true;
        }

        if (!ReferenceEquals(_refusedData, data))
        {
            _refusedData = data;
            DropRefused?.Invoke(this, DropRouter.Hint(decision) ?? string.Empty);
        }

        return false;
    }

    /// <summary>The data object whose refusal was reported last (DragOver repeats every few milliseconds).</summary>
    private IDataObject? _refusedData;

    /// <summary>DragEnter/DragOver at the event's position (also forwarded from the sidebar header, there y &lt; 0).</summary>
    internal void UpdateDrop(DragEventArgs e)
    {
        e.Handled = true;
        var y = e.GetPosition(this).Y;
        UpdateAutoScroll(y);
        e.Effects = EvaluateDrop(e.Data, y);
    }

    /// <summary>
    /// Effect and insertion marker for data dragged over the view position <paramref name="y"/>. Own pages: Move,
    /// unless the drop would not change anything; files: Copy. Nothing while saving.
    /// </summary>
    internal DragDropEffects EvaluateDrop(IDataObject data, double y)
    {
        var kind = Classify(data, out var indices);
        if (kind == DropKind.None || (kind == DropKind.OwnPages && !CanEdit) || (kind == DropKind.Files && !FilesAllowed(data)))
        {
            SetDropSlot(-1);
            return DragDropEffects.None;
        }

        var slot = PageCount == 0 ? 0 : _layout.GetInsertionIndex(y + _offsetY);
        if (kind == DropKind.OwnPages && PageMove.IsNoOp(PageCount, indices, slot))
        {
            // Dropping onto the own position changes nothing: no marker, no effect.
            SetDropSlot(-1);
            return DragDropEffects.None;
        }

        SetDropSlot(slot);
        return kind == DropKind.OwnPages ? DragDropEffects.Move : DragDropEffects.Copy;
    }

    /// <summary>View Y of the insertion marker for a slot (UI test).</summary>
    internal double InsertionViewY(int slot) => _layout.GetInsertionMarkerY(slot) - _offsetY;

    private void SetDropSlot(int slot)
    {
        if (slot != _dropSlot)
        {
            _dropSlot = slot;
            InvalidateVisual();
        }
    }

    private void HideDropMarker()
    {
        SetDropSlot(-1);
        _autoScrollTimer?.Stop();
        _autoScrollSpeed = 0;
    }

    partial void DrawDragOverlay(DrawingContext dc)
    {
        if (_dropSlot < 0)
        {
            return;
        }

        var y = Math.Round((_layout.GetInsertionMarkerY(_dropSlot) - _offsetY) * _dpiScale) / _dpiScale;
        var left = ColumnX + 4;
        var right = ColumnX + _layout.TotalWidth - 4;
        dc.DrawLine(MarkerPen, new Point(left, y), new Point(right, y));

        // Small triangles at both ends make the marker easy to spot.
        foreach (var (x, dir) in new[] { (left, 1.0), (right, -1.0) })
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, y - 6), true, true);
                c.LineTo(new Point(x + (7 * dir), y), true, false);
                c.LineTo(new Point(x, y + 6), true, false);
            }

            g.Freeze();
            dc.DrawGeometry(MarkerBrush, null, g);
        }
    }

    /// <summary>Scrolls while the pointer is near the top or bottom edge; faster the closer it gets.</summary>
    private void UpdateAutoScroll(double y)
    {
        _autoScrollSpeed = y < AutoScrollZone
            ? -Math.Clamp((AutoScrollZone - y) * 0.8, 2, 30)
            : y > _viewport.Height - AutoScrollZone
                ? Math.Clamp((y - (_viewport.Height - AutoScrollZone)) * 0.8, 2, 30)
                : 0;

        if (_autoScrollSpeed == 0)
        {
            _autoScrollTimer?.Stop();
            return;
        }

        if (_autoScrollTimer is null)
        {
            _autoScrollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
            _autoScrollTimer.Tick += (_, _) =>
            {
                if (_autoScrollSpeed == 0)
                {
                    _autoScrollTimer.Stop();
                    return;
                }

                SetVerticalOffset(_offsetY + _autoScrollSpeed);
                if (_dropSlot >= 0 && Mouse.PrimaryDevice is { } mouse)
                {
                    // Keep the marker under the pointer while the content scrolls beneath it.
                    var pos = mouse.GetPosition(this);
                    SetDropSlot(_layout.GetInsertionIndex(pos.Y + _offsetY));
                }
            };
        }

        if (!_autoScrollTimer.IsEnabled)
        {
            _autoScrollTimer.Start();
        }
    }
}
