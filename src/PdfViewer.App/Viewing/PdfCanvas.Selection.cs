using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Viewing;

/// <summary>Text selection: mouse interaction, keyboard, clipboard and the highlight overlay.</summary>
public sealed partial class PdfCanvas
{
    /// <summary>Distance in view units (DIPs) within which the pointer counts as "over text".</summary>
    private const double TextHoverTolerance = 3;

    /// <summary>Autoscroll starts when the pointer is this close to (or beyond) the edge while dragging.</summary>
    private const double AutoScrollEdge = 24;

    private static readonly Brush SelectionBrush = Theme.DesignTokens.TextSelectionBrush;

    private readonly Dictionary<int, List<RectD>> _selectionRects = new();
    private int _selectionRectsVersion = -1;
    private DispatcherTimer? _autoScrollTimer;
    private bool _dragging;
    private bool _dragStartPending;
    private Point _lastMouse;
    private Point _dragStartPoint;
    private CancellationTokenSource? _copyCts;

    /// <summary>Raised with short user messages (e.g. "123 Zeichen kopiert").</summary>
    public event EventHandler<string>? StatusMessage;

    public SelectionModel Selection { get; } = new();

    // ---------------------------------------------------------------- lifecycle hooks

    private void OnSessionChanged()
    {
        EndDrag();
        _copyCts?.Cancel();
        Selection.Clear();
        _selectionRects.Clear();
        ClearSearch();
        _grids.Clear();
        _textDebugGeometry.Clear();
        _textDebugLogged.Clear();
        _textDebugPage = -1;
        EnsureSelectionHooks();
    }

    private bool _selectionHooked;

    private void EnsureSelectionHooks()
    {
        if (_selectionHooked)
        {
            return;
        }

        _selectionHooked = true;
        Selection.Changed += (_, _) => InvalidateVisual();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => CopySelectionAsync().Forget("copy selection"), (_, e) => e.CanExecute = !Selection.IsEmpty));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.SelectAll, (_, _) => SelectAll(), (_, e) => e.CanExecute = PageCount > 0));

        // The items depend on what is under the pointer (selection, annotation): built when the menu opens.
        var menu = new ContextMenu();
        AddDefaultItems(menu);
        ContextMenu = menu;
        ContextMenuOpening += OnContextMenuOpening;
    }

    /// <summary>A page's text arrived: continue a drag that waited for it and refresh the cursor.</summary>
    private void OnPageTextAvailable(PageText text)
    {
        if (_dragging)
        {
            UpdateDragSelection();
        }
        else if (IsMouseOver)
        {
            UpdateCursor(Mouse.GetPosition(this));
        }
    }

    // ---------------------------------------------------------------- overlay

    private void DrawPageOverlays(DrawingContext dc, DocumentSession session, int page, Rect pageViewRect)
    {
        // Search hits are not an overlay: they are multiplied into the tiles as they are drawn (DrawPageTiles, L1).

        if (!Selection.IntersectsPage(page) || !session.Text.TryGet(page, out var text) || !text.HasText)
        {
            return;
        }

        if (_selectionRectsVersion != Selection.Version)
        {
            _selectionRects.Clear();
            _selectionRectsVersion = Selection.Version;
        }

        // Rects are in page points and independent of zoom: computed once per selection change,
        // scaled to the current zoom while drawing (so zooming never recomputes text geometry).
        if (!_selectionRects.TryGetValue(page, out var rects))
        {
            rects = Selection.GetPageRects(page, text);
            _selectionRects[page] = rects;
        }

        foreach (var r in rects)
        {
            dc.DrawRectangle(SelectionBrush, null, PageTextToView(page, pageViewRect, r));
        }
    }

    // ---------------------------------------------------------------- hit testing

    /// <summary>Page under a view point; between pages the nearer page, outside the document the first/last.</summary>
    private (int Page, PointD PagePoint) ViewToPage(Point viewPoint)
    {
        var layoutPoint = ViewToLayout(viewPoint);
        var page = _layout.GetPageIndexAt(layoutPoint.Y);
        var rect = _layout.GetPageRect(page);
        if (layoutPoint.Y > rect.Bottom && page + 1 < PageCount &&
            layoutPoint.Y - rect.Bottom > _layout.GetPageRect(page + 1).Top - layoutPoint.Y)
        {
            page++;
        }

        return (page, _layout.ToPagePoint(page, layoutPoint));
    }

    /// <summary>
    /// Synchronous hit test against already loaded text only. If the page text is missing it is requested
    /// (background) and false is returned; the caller retries when <see cref="OnPageTextAvailable"/> fires.
    /// </summary>
    /// <param name="stream">Restricts the hit to one text stream (a drag stays in the stream it started in).</param>
    /// <param name="fixedPage">Hit tests this page regardless of the pointer position (drags in non-main streams).</param>
    private bool TryHitText(Point viewPoint, double maxDistanceView, out int page, out PageText? text, out TextHit hit, int? stream = null, int? fixedPage = null)
    {
        hit = default;
        text = null;
        page = -1;
        var session = _session;
        if (session is null || PageCount == 0)
        {
            return false;
        }

        PointD pagePoint;
        if (fixedPage is { } fp && fp >= 0 && fp < PageCount)
        {
            page = fp;
            pagePoint = _layout.ToPagePoint(fp, ViewToLayout(viewPoint));
        }
        else
        {
            (page, pagePoint) = ViewToPage(viewPoint);
        }
        if (!session.Text.TryGet(page, out var pageText))
        {
            session.Text.Request(page, -1);
            return false;
        }

        text = pageText;
        var start = Stopwatch.GetTimestamp();
        var result = pageText.HitTest(pagePoint, maxDistanceView / _layout.Scale, stream);
        session.Perf.RecordHitTest(Stopwatch.GetTimestamp() - start);
        if (result is not { } h)
        {
            return false;
        }

        hit = h;
        return true;
    }

    private void UpdateCursor(Point viewPoint)
    {
        if (ToolCursor(viewPoint) is { } toolCursor)
        {
            Cursor = toolCursor;
            HideLinkTip();
            return;
        }

        // Links after form fields, text boxes and annotations (whose cursors ToolCursor sets), before text (J4.3).
        if (LinkCursorAt(viewPoint) is { } linkCursor)
        {
            Cursor = linkCursor;
            return;
        }

        var overText = TryHitText(viewPoint, TextHoverTolerance, out _, out _, out _);
        Cursor = overText ? Cursors.IBeam : null;
    }

    // ---------------------------------------------------------------- mouse

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (ToolPress(e.GetPosition(this), e.ClickCount))
        {
            if (Tools.CapturesPointer || _textBoxDrag is not null || _textBoxEdit is { IsSelecting: true })
            {
                CaptureMouse();
            }

            e.Handled = true;
            return;
        }

        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (HandlePress(e.GetPosition(this), e.ClickCount, shift))
        {
            if (_dragging)
            {
                CaptureMouse(); // keep receiving moves outside the control (autoscroll)
            }

            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (ToolMove(e.GetPosition(this)))
        {
            return;
        }

        HandleMove(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging)
        {
            HandleRelease();
            e.Handled = true;
        }

        // Tools (pen, eraser) and the highlighter mode act on release, after the text drag has ended.
        if (ToolRelease(e.GetPosition(this)))
        {
            e.Handled = true;
        }

        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    /// <summary>Left button pressed at a view point. Shared by mouse input and the scripted UI test.</summary>
    internal bool HandlePress(Point p, int clickCount, bool shift)
    {
        if (_session is null)
        {
            return false;
        }

        var extend = shift && Selection.Anchor is not null;
        var onText = TryHitText(p, TextHoverTolerance, out var page, out var text, out var hit);

        if (clickCount == 2 && onText && text is not null)
        {
            // A double click on the space after a word selects that word, not the space.
            var position = text.ReadingPositionOf(hit.CharIndex);
            if (char.IsWhiteSpace(text.Text[hit.CharIndex]) && position > text.Lines[hit.LineIndex].Start)
            {
                position--;
            }

            Selection.SelectWord(page, text, position);
            return true;
        }

        if (clickCount >= 3 && onText && text is not null)
        {
            Selection.SelectLine(page, text, text.ReadingPositionOf(hit.CharIndex));
            return true;
        }

        if (extend)
        {
            // Shift+click extends from the existing anchor (to the nearest character, even off text).
            _lastMouse = p;
            UpdateDragSelection();
        }
        else if (onText)
        {
            Selection.Start(new TextPosition(page, hit.Caret), hit.Stream);
        }
        else
        {
            // Click into empty space clears the selection. If the page text is still loading, the drag
            // start is remembered and applied when the text arrives.
            Selection.Clear();
            _dragStartPending = page >= 0 && !_session.Text.TryGet(page, out _);
            _dragStartPoint = p;
            if (!_dragStartPending)
            {
                return false;
            }
        }

        _dragging = true;
        _lastMouse = p;
        return true;
    }

    /// <summary>Pointer moved to a view point (may lie outside the control while dragging).</summary>
    internal void HandleMove(Point p)
    {
        TrackLinkDrag(p);
        if (!_dragging)
        {
            UpdateCursor(p);
            TrackTextDebugPage(p);
            return;
        }

        _lastMouse = p;
        UpdateDragSelection();
        var needsAutoScroll = p.Y < AutoScrollEdge || p.Y > ActualHeight - AutoScrollEdge || p.X < 0 || p.X > ActualWidth;
        if (needsAutoScroll)
        {
            StartAutoScroll();
        }
    }

    internal void HandleRelease() => EndDrag();

    /// <summary>View point of a position given in page points (used by the scripted UI test).</summary>
    internal Point PageToViewPoint(int page, PointD pagePoint) => LayoutToView(_layout.ToLayoutPoint(page, pagePoint));

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
        if (_stroke is not null)
        {
            FinishStroke(); // capture lost mid-stroke (e.g. Alt+Tab): keep what was drawn
        }

        if (_textBoxCreate is not null || _textBoxDrag is not null)
        {
            CancelTextBoxGestures();
            InvalidateVisual();
        }

        _erasing = false;
    }

    private void EndDrag()
    {
        _dragging = false;
        _dragStartPending = false;
        _autoScrollTimer?.Stop();
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    /// <summary>Moves the selection focus to the character nearest to the last mouse position.</summary>
    private void UpdateDragSelection()
    {
        // While dragging, the nearest character counts, however far away (margins, gaps between pages).
        if (_dragStartPending)
        {
            // The mouse went down before the page text was loaded: anchor at the original point now.
            if (!TryHitText(_dragStartPoint, double.PositiveInfinity, out var startPage, out _, out var startHit))
            {
                return;
            }

            _dragStartPending = false;
            Selection.Start(new TextPosition(startPage, startHit.Caret), startHit.Stream);
        }

        // The focus stays in the anchor's stream. Main-stream selections may span pages; selections in other
        // streams (e.g. rotated margin text) stay on the anchor's page.
        var stream = Selection.Stream;
        int? fixedPage = stream != 0 && Selection.Anchor is { } anchor ? anchor.Page : null;
        if (!TryHitText(_lastMouse, double.PositiveInfinity, out var page, out _, out var hit, stream, fixedPage))
        {
            return; // text not loaded yet (requested) or page without text: keep the current focus
        }

        Selection.ExtendTo(new TextPosition(page, hit.Caret));
    }

    private void StartAutoScroll()
    {
        if (_autoScrollTimer is null)
        {
            _autoScrollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
            _autoScrollTimer.Tick += (_, _) => AutoScrollTick();
        }

        if (!_autoScrollTimer.IsEnabled)
        {
            _autoScrollTimer.Start();
        }
    }

    private void AutoScrollTick()
    {
        if (!_dragging)
        {
            _autoScrollTimer?.Stop();
            return;
        }

        static double Speed(double distanceBeyondEdge) => Math.Clamp(distanceBeyondEdge * 0.6, 2, 80);

        var p = _lastMouse;
        double dy = 0, dx = 0;
        if (p.Y < AutoScrollEdge)
        {
            dy = -Speed(AutoScrollEdge - p.Y);
        }
        else if (p.Y > ActualHeight - AutoScrollEdge)
        {
            dy = Speed(p.Y - (ActualHeight - AutoScrollEdge));
        }

        if (p.X < 0)
        {
            dx = -Speed(-p.X);
        }
        else if (p.X > ActualWidth)
        {
            dx = Speed(p.X - ActualWidth);
        }

        if (dx == 0 && dy == 0)
        {
            _autoScrollTimer?.Stop();
            return;
        }

        SetOffset(new Vector(_offset.X + dx, _offset.Y + dy));
        UpdateDragSelection();
    }

    // ---------------------------------------------------------------- keyboard / clipboard

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || IsFromEditor(e.OriginalSource))
        {
            return; // a form field or text box editor uses its keys itself
        }

        if (e.Key == Key.Escape && !Selection.IsEmpty)
        {
            Selection.Clear();
            e.Handled = true;
        }
        else if (HandleScrollKey(e.Key))
        {
            e.Handled = true;
        }
    }

    public void SelectAll()
    {
        Selection.SelectAll(PageCount);
    }

    /// <summary>
    /// Copies the selection. Missing page texts are loaded in the background first, so the UI never blocks,
    /// not even for Ctrl+A on a large document.
    /// </summary>
    public async Task CopySelectionAsync()
    {
        var session = _session;
        if (session is null || Selection.IsEmpty)
        {
            return;
        }

        _copyCts?.Cancel();
        using var cts = new CancellationTokenSource();
        _copyCts = cts;
        string text;
        try
        {
            StatusMessage?.Invoke(this, "Text wird kopiert …");
            text = await SelectionText.BuildAsync(Selection, session.Text.GetAsync, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (_copyCts == cts)
            {
                _copyCts = null;
            }
        }

        if (text.Length == 0)
        {
            StatusMessage?.Invoke(this, "Die Auswahl enthält keinen Text");
            return;
        }

        StatusMessage?.Invoke(this, await SetClipboardTextAsync(text)
            ? $"{text.Length:N0} Zeichen kopiert"
            : "Zwischenablage ist gesperrt – bitte erneut versuchen");
    }

    /// <summary>Clipboard.SetText with retries: another process may hold the clipboard open briefly.</summary>
    private static async Task<bool> SetClipboardTextAsync(string text)
    {
        const int attempts = 5;
        for (var i = 0; i < attempts; i++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch (COMException ex) when (i < attempts - 1)
            {
                AppLog.Info(LogCategory.General, $"Clipboard busy (0x{ex.HResult:X8}), retry {i + 1}");
                await Task.Delay(60);
            }
            catch (COMException ex)
            {
                AppLog.Warning(LogCategory.Exception, $"Clipboard unavailable: {ex.Message}");
            }
        }

        return false;
    }
}
