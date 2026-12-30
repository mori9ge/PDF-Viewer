using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Annotations in the main view: ink overlay and selection frame, tool modes (select, highlighter, pen, eraser),
/// highlighting the text selection, freehand drawing with a live preview, erasing, selecting and deleting annotations,
/// and the context menu. Model and geometry live in Core (<see cref="PageListModel"/>, <see cref="StrokeRecorder"/>,
/// <see cref="ToolModeState"/>); all page coordinates go through the central <see cref="Core.Layout.PageTransform"/>.
/// </summary>
public sealed partial class PdfCanvas
{
    /// <summary>Reach of hit tests in view units (DIPs), converted to points with the current zoom.</summary>
    private const double AnnotationHitTolerance = 4;

    /// <summary>Point reduction tolerance for strokes in view units: below half a screen pixel, invisible.</summary>
    private const double StrokeTolerance = 0.4;

    private readonly DrawingVisual _inkPreview = new AliasedVisual();
    private StrokeRecorder? _stroke;
    private int _strokePage = -1;
    private bool _erasing;
    private (int DisplayPage, PageRef Page, Annotation Annotation)? _pressAnnotation;

    /// <summary>Exclusive tool mode (toolbar, Esc).</summary>
    public ToolModeState Tools { get; } = CreateTools();

    public AnnotationColor HighlightColor { get; set; } = AnnotationPalette.DefaultHighlight;

    public AnnotationColor PenColor { get; set; } = AnnotationPalette.DefaultPen;

    public double PenWidth { get; set; } = AnnotationPalette.DefaultPenWidth;

    public double PenOpacity { get; set; } = 1;

    /// <summary>True while saving: annotations are shown but cannot be changed (the saved state must be unambiguous).</summary>
    public bool AnnotationsLocked { get; set; }

    /// <summary>The selected annotation (source page key and id), or null.</summary>
    public (PageRef Page, long Id)? SelectedAnnotation { get; private set; }

    /// <summary>Raised when the selected annotation changed (toolbar state).</summary>
    public event EventHandler? SelectedAnnotationChanged;

    private static ToolModeState CreateTools() => new();

    // ---------------------------------------------------------------- lifecycle

    private bool _annotationHooked;

    private void EnsureAnnotationHooks()
    {
        if (_annotationHooked)
        {
            return;
        }

        _annotationHooked = true;
        AddVisualChild(_inkPreview);
        Tools.Changed += (_, _) => OnToolModeChanged();
    }

    // Children: the layers drawn by OnRender, the live ink stroke, the text box overlay, the layer of the form and text box editors.
    protected override int VisualChildrenCount => 4 + (_textBoxHooked ? 1 : 0) + (_editorLayerAdded ? 1 : 0);

    protected override Visual GetVisualChild(int index) => index switch
    {
        0 => _pageLayer,
        1 => _textBoxLayer,
        2 => _overlayLayer,
        3 => _inkPreview,
        4 when _textBoxHooked => _textBoxOverlay,
        4 or 5 when _editorLayerAdded => _editorLayer,
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    private void AttachAnnotations(DocumentSession? old, DocumentSession? session)
    {
        EnsureAnnotationHooks();
        if (old is not null)
        {
            old.AnnotationsImported -= OnAnnotationsImported;
            old.Model.AnnotationsChanged -= OnAnnotationsChanged;
        }

        if (session is not null)
        {
            session.AnnotationsImported += OnAnnotationsImported;
            session.Model.AnnotationsChanged += OnAnnotationsChanged;
        }

        CancelStroke();
        AttachTextBoxes();
        CancelComment(); // CaptureState has committed it for the document it belongs to
        CancelArea();
        _commentSearch?.Cancel();
        SetSelectedAnnotation(null);
    }

    /// <summary>Worker thread, under the PDFium lock: only post.</summary>
    private void OnAnnotationsImported(PageRef page) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
    {
        InvalidateVisual();
        ScheduleUpdate();
    });

    private void OnAnnotationsChanged(object? sender, AnnotationsChangedEventArgs e)
    {
        if (SelectedAnnotation is { } selected && _session is { } s && s.Model.GetAnnotations(selected.Page).Find(selected.Id) is null)
        {
            SetSelectedAnnotation(null);
        }

        if (_session is { } current)
        {
            RefreshOpenComment(current);
        }

        InvalidateVisual();
        ScheduleUpdate();
    }

    private void OnToolModeChanged()
    {
        CancelStroke();
        CancelArea();
        CommitComment();
        CommitTextBoxEdit();
        CancelTextBoxGestures();
        _erasing = false;
        _linkClick.Cancel();
        if (Tools.Mode != ToolMode.Select)
        {
            EndFormFocus(commit: true);
        }

        if (Tools.CapturesPointer)
        {
            EndDrag();
            Selection.Clear();
            SetSelectedAnnotation(null);
        }

        // Touch must arrive as mouse input while drawing; otherwise touch pans and pinches.
        IsManipulationEnabled = !Tools.CapturesPointer;
        UpdateCursor(Mouse.GetPosition(this));
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>
    /// Ink of a page (vector, through the page transform), its text boxes (in their own layer with smooth edges, decision 178)
    /// and the frame of the selected annotation above both.
    /// </summary>
    private void DrawPageAnnotations(DrawingContext inkLayer, DrawingContext textBoxLayer, DrawingContext overlays, DocumentSession session, int page, Rect pageViewRect)
    {
        var pageRef = session.PageAt(page);
        var annotations = session.Model.GetAnnotations(pageRef);
        if (annotations.Count == 0)
        {
            return;
        }

        var transform = PageTextTransform(page, pageViewRect);
        var ink = AnnotationVisuals.GetInkDrawing(annotations);
        if (ink is not null)
        {
            PushPage(inkLayer, transform, pageViewRect);
            inkLayer.DrawDrawing(ink);
            inkLayer.Pop();
            inkLayer.Pop();
        }

        if (annotations.Items.Any(a => a is TextBoxAnnotation))
        {
            PushPage(textBoxLayer, transform, pageViewRect);
            DrawTextBoxes(textBoxLayer, annotations); // vector like ink (decision 44)
            textBoxLayer.Pop();
            textBoxLayer.Pop();
        }

        if (SelectedAnnotation is { } selected && selected.Page == AnnotationStore.Key(pageRef) && annotations.Find(selected.Id) is { } annotation)
        {
            if (annotation is TextBoxAnnotation box)
            {
                DrawTextBoxSelection(overlays, transform, box);
            }
            else
            {
                var r = transform.ToView(annotation.Bounds).Inflate(3, 3);
                overlays.DrawRectangle(null, AnnotationVisuals.SelectionPen, new Rect(r.X, r.Y, r.Width, r.Height));
            }
        }
    }

    /// <summary>Page coordinates, clipped at the page edge (two pushes).</summary>
    private static void PushPage(DrawingContext dc, Core.Layout.PageTransform transform, Rect pageViewRect)
    {
        var m = transform.ToViewMatrix();
        dc.PushClip(new RectangleGeometry(pageViewRect));
        dc.PushTransform(new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
    }

    // ---------------------------------------------------------------- hit testing

    /// <summary>The topmost annotation under a view point (optionally only ink), with its page.</summary>
    private (int DisplayPage, PageRef Page, Annotation Annotation)? HitAnnotation(Point viewPoint, bool inkOnly = false)
    {
        if (_session is not { } session || PageCount == 0)
        {
            return null;
        }

        var layoutPoint = ViewToLayout(viewPoint);
        var page = _layout.HitTestPage(layoutPoint);
        if (page < 0)
        {
            return null;
        }

        var pageRef = session.PageAt(page);
        if (!inkOnly && HitCommentSign(session, page, viewPoint) is { } signed)
        {
            return (page, AnnotationStore.Key(pageRef), signed);
        }

        var hit = session.Model.GetAnnotations(pageRef).HitTest(_layout.ToPagePoint(page, layoutPoint), AnnotationHitTolerance / _layout.Scale, inkOnly ? a => a is InkAnnotation : a => a is not TextBoxAnnotation);

        // A rectangle of another program around a link must not cover it; its comment opens beside the link and by its sign.
        return hit is null || (hit is ForeignComment && HitLink(viewPoint) is not null) ? null : (page, AnnotationStore.Key(pageRef), hit);
    }

    /// <summary>The pointer is on the sign of a comment (which counts more than the text below).</summary>
    private bool IsOnCommentSign(Point viewPoint) =>
        _session is { } session && PageCount > 0 && _layout.HitTestPage(ViewToLayout(viewPoint)) is >= 0 and var page && HitCommentSign(session, page, viewPoint) is not null;

    private void SetSelectedAnnotation((PageRef Page, long Id)? selection)
    {
        if (SelectedAnnotation == selection)
        {
            return;
        }

        SelectedAnnotation = selection;
        InvalidateVisual();
        SelectedAnnotationChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes the selected annotation (Del). Returns false if nothing is selected.</summary>
    public bool DeleteSelectedAnnotation()
    {
        if (AnnotationsLocked || SelectedAnnotation is not { } selected || _session is not { } session)
        {
            return false;
        }

        if (session.Model.GetAnnotations(selected.Page).Find(selected.Id) is { IsReadOnly: true })
        {
            StatusMessage?.Invoke(this, "Diese Anmerkung ist schreibgeschützt oder stammt aus einem anderen Programm und bleibt erhalten");
            return true;
        }

        CancelComment();
        SetSelectedAnnotation(null);
        return session.Model.RemoveAnnotation(selected.Page, selected.Id);
    }

    // ---------------------------------------------------------------- highlighting

    /// <summary>
    /// Turns the text selection into highlights: one <see cref="HighlightAnnotation"/> per page, one quad per line
    /// (the line rectangles of the selection merged), all pages as one undo step. The selection is cleared afterwards.
    /// Missing page texts (e.g. after Ctrl+A) are loaded in the background first. Returns the number of annotations.
    /// </summary>
    public async Task<int> HighlightSelectionAsync(AnnotationColor color)
    {
        var items = await MarksOfSelectionAsync(color);
        if (items.Count > 0 && _session is { } session)
        {
            session.Model.AddAnnotations(items);
            Selection.Clear();
        }

        return items.Count;
    }

    /// <summary>One highlight per page of the selection, not added yet; empty if there is none or the document changed meanwhile.</summary>
    private async Task<IReadOnlyList<(PageRef Page, Annotation Annotation)>> MarksOfSelectionAsync(AnnotationColor color)
    {
        if (AnnotationsLocked || _session is not { } session || Selection.Range is not { } range || Selection.IsEmpty)
        {
            return Array.Empty<(PageRef, Annotation)>();
        }

        var pages = session.Model.Pages;
        var items = new List<(PageRef Page, Annotation Annotation)>();
        for (var page = range.Start.Page; page <= range.End.Page && page < pages.Count; page++)
        {
            if (!Selection.IntersectsPage(page))
            {
                continue;
            }

            var text = await session.Text.GetAsync(page);
            var lines = InkGeometry.MergeLines(Selection.GetPageRects(page, text));
            if (lines.Count > 0)
            {
                items.Add((pages[page], new HighlightAnnotation(AnnotationIds.Next(), color, lines.Select(Quad.FromRect).ToList())));
            }
        }

        // The document or the page list may have changed while texts were loading.
        return _session == session && ReferenceEquals(session.Model.Pages, pages) ? items : Array.Empty<(PageRef, Annotation)>();
    }

    // ---------------------------------------------------------------- pointer: tools

    /// <summary>
    /// Left button pressed in pen or eraser mode (mouse, pen and touch arrive here). Returns true if a tool took the
    /// press. In select mode it remembers an annotation under the pointer: a click on it selects it.
    /// </summary>
    internal bool ToolPress(Point p, int clickCount)
    {
        _pressAnnotation = null;
        _linkClick.Cancel();
        HideLinkTip();
        if (_session is null)
        {
            return false;
        }

        CommitComment(); // a click beside the card closes it; one on a comment opens that one below

        // While a text box is edited, a press inside it moves the caret; outside it confirms the editing (in the text box
        // mode that is all the click does).
        if (_textBoxEdit is not null)
        {
            if (TextBoxEditPress(p, clickCount))
            {
                return true;
            }

            CommitTextBoxEdit();
            if (Tools.Mode == ToolMode.TextBox)
            {
                return true;
            }
        }

        switch (Tools.Mode)
        {
            case ToolMode.TextBox:
                return TextBoxToolPress(p, clickCount);
            case ToolMode.Pen:
                // A double click must not leave a second dot.
                if (clickCount < 2)
                {
                    BeginStroke(p);
                }

                return true;
            case ToolMode.Eraser:
                _erasing = true;
                EraseAt(p);
                return true;
            case ToolMode.Comment:
                BeginArea(p);
                return true;
            case ToolMode.Select:
                // Form fields first (decision 45), then text boxes, then highlights and strokes, then text.
                if (FormPress(p))
                {
                    SetSelectedAnnotation(null);
                    return true;
                }

                if (TextBoxSelectPress(p, clickCount))
                {
                    return true;
                }

                if (HitAnnotation(p) is { } hit)
                {
                    // On text a drag still selects text; the click (no selection) selects the annotation on release.
                    if (IsOnCommentSign(p) || !TryHitText(p, TextHoverTolerance, out _, out _, out _))
                    {
                        SelectAndShow(hit.DisplayPage, hit.Page, hit.Annotation);
                        return true;
                    }

                    _pressAnnotation = hit;
                }
                else
                {
                    SetSelectedAnnotation(null);

                    // Then links (J4.3): remembered only; a click follows the link on release, a drag selects text.
                    BeginLinkPress(p, clickCount);
                }

                return false;
            default:
                SetSelectedAnnotation(null);
                return false;
        }
    }

    /// <summary>Pointer moved; true if a tool consumed it.</summary>
    internal bool ToolMove(Point p)
    {
        if (TextBoxMove(p))
        {
            return true;
        }

        if (_stroke is not null)
        {
            AddStrokePoint(p);
            return true;
        }

        if (_erasing)
        {
            EraseAt(p);
            return true;
        }

        return MoveArea(p);
    }

    /// <summary>Left button released; true if a tool consumed it.</summary>
    internal bool ToolRelease(Point p)
    {
        if (TextBoxRelease(p))
        {
            return true;
        }

        if (_stroke is not null)
        {
            AddStrokePoint(p);
            FinishStroke();
            return true;
        }

        if (_erasing)
        {
            _erasing = false;
            return true;
        }

        if (FinishArea(p))
        {
            return true;
        }

        if (Tools.Mode == ToolMode.Highlighter && !Selection.IsEmpty)
        {
            HighlightSelectionAsync(HighlightColor).Forget("highlight selection");
        }
        else if (_pressAnnotation is { } pressed && Selection.IsEmpty)
        {
            SelectAndShow(pressed.DisplayPage, pressed.Page, pressed.Annotation);
        }
        else
        {
            EndLinkPress(p);
        }

        _pressAnnotation = null;
        return false;
    }

    private void EraseAt(Point p)
    {
        if (!AnnotationsLocked && _session is { } session && HitAnnotation(p, inkOnly: true) is { } hit)
        {
            session.Model.RemoveAnnotation(hit.Page, hit.Annotation.Id);
        }
    }

    private void BeginStroke(Point p)
    {
        var page = _layout.HitTestPage(ViewToLayout(p));
        if (page < 0)
        {
            return; // strokes start on a page and belong to it
        }

        var t = _layout.GetPageTransform(page);
        _strokePage = page;
        _stroke = new StrokeRecorder(t.PageBox, StrokeTolerance / _layout.Scale);
        AddStrokePoint(p);
    }

    private void AddStrokePoint(Point p)
    {
        if (_stroke is null || _strokePage < 0 || _strokePage >= PageCount)
        {
            return;
        }

        _stroke.Add(_layout.ToPagePoint(_strokePage, ViewToLayout(p)));
        RenderInkPreview();
    }

    private void FinishStroke()
    {
        var stroke = _stroke;
        var page = _strokePage;
        CancelStroke();
        if (stroke is null || AnnotationsLocked || _session is not { } session || page < 0 || page >= PageCount)
        {
            return;
        }

        var strokes = stroke.Finish();
        if (strokes.Count > 0)
        {
            var ink = new InkAnnotation(AnnotationIds.Next(), PenColor, AnnotationPalette.ClampPenWidth(PenWidth), strokes, AnnotationPalette.ClampOpacity(PenOpacity));
            session.Model.AddAnnotations(new[] { (session.PageAt(page), (Annotation)ink) });
        }
    }

    private void CancelStroke()
    {
        _stroke = null;
        _strokePage = -1;
        using var dc = _inkPreview.RenderOpen();
    }

    /// <summary>
    /// Live preview of the stroke being drawn: a separate visual (only it is redrawn per pointer move, not the tiles),
    /// recomputed from the page points through the current page transform, so scrolling while drawing keeps it in place.
    /// It is clipped at the page edge like the finished stroke.
    /// </summary>
    private void RenderInkPreview()
    {
        using var dc = _inkPreview.RenderOpen();
        if (_stroke is not { Points.Count: > 0 } stroke || _strokePage < 0 || _strokePage >= PageCount)
        {
            return;
        }

        var pageViewRect = PageViewRect(_strokePage);
        var m = PageTextTransform(_strokePage, pageViewRect).ToViewMatrix();
        var drawing = AnnotationVisuals.CreateInkDrawing(new[] { stroke.Points }, PenColor, AnnotationPalette.ClampPenWidth(PenWidth), PenOpacity);
        dc.PushClip(new RectangleGeometry(pageViewRect));
        dc.PushTransform(new MatrixTransform(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY));
        dc.DrawDrawing(drawing);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Cursor of the active tool, or null for the normal text cursor logic.</summary>
    private Cursor? ToolCursor(Point p) => Tools.Mode switch
    {
        ToolMode.Pen => Cursors.Pen,
        ToolMode.Eraser => AnnotationVisuals.EraserCursor,
        ToolMode.Comment => Cursors.Cross,
        ToolMode.Select when FormCursorAt(p) is { } formCursor => formCursor,
        ToolMode.Select or ToolMode.TextBox when TextBoxCursorAt(p) is { } boxCursor => boxCursor,
        ToolMode.Select when HitAnnotation(p) is not null && (IsOnCommentSign(p) || !TryHitText(p, TextHoverTolerance, out _, out _, out _)) => Cursors.Hand,
        _ => null,
    };

    // ---------------------------------------------------------------- keyboard

    /// <summary>Del removes the selected annotation, Esc leaves a tool mode or drops the annotation selection.</summary>
    internal bool HandleAnnotationKey(Key key)
    {
        switch (key)
        {
            case Key.Delete when SelectedAnnotation is not null:
                return DeleteSelectedAnnotation();
            case Key.Enter:
                return HandleTextBoxKey(Key.Enter) || OpenSelectedComment();
            case Key.Escape when _textBoxCreate is not null || _textBoxDrag is not null:
                CancelTextBoxGestures();
                InvalidateVisual();
                return true;
            case Key.Escape when _stroke is not null:
                CancelStroke();
                return true;
            case Key.Escape when _commentArea is not null:
                CancelArea();
                return true;
            case Key.Escape when Tools.Mode != ToolMode.Select:
                return Tools.Escape();
            case Key.Escape when OpenComment is not null:
                CancelComment();
                return true;
            case Key.Escape when SelectedAnnotation is not null:
                SetSelectedAnnotation(null);
                return true;
            default:
                return false;
        }
    }

    // ---------------------------------------------------------------- context menu

    /// <summary>
    /// Builds the context menu for the right-click position. A right click never changes the text selection:
    /// <list type="bullet">
    /// <item>On an existing text selection: color swatches (highlight immediately), comment, then copy.</item>
    /// <item>On an annotation (no selection): comment, remove, change color; a read-only one only shows its comment.</item>
    /// <item>On a link that may be opened (select mode, J4.3): open (with the confirmation), copy the checked address.</item>
    /// <item>Otherwise the normal menu (copy, select all, character table).</item>
    /// </list>
    /// </summary>
    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = ContextMenu;
        if (menu is null || _session is not { } session)
        {
            return;
        }

        CommitComment();
        var point = new Point(e.CursorLeft, e.CursorTop);
        menu.Items.Clear();
        if (!Selection.IsEmpty && !AnnotationsLocked)
        {
            menu.Items.Add(new MenuItem { Header = "Markieren mit …", IsEnabled = false });
            menu.Items.Add(ColorSwatches.Create(AnnotationPalette.Highlight, HighlightColor, color =>
            {
                menu.IsOpen = false;
                HighlightColor = color;
                HighlightColorChosen?.Invoke(this, color);
                HighlightSelectionAsync(color).Forget("highlight selection");
            }));
            menu.Items.Add(CommentItem("Kommentar hinzufügen …", () => CommentAsync().Forget("comment")));
            menu.Items.Add(new Separator());
            AddDefaultItems(menu);
            return;
        }

        if (BuildTextBoxContextMenu(menu, point))
        {
            return;
        }

        if (!AnnotationsLocked && HitAnnotation(point) is { } hit)
        {
            HideLinkTip();
            SetSelectedAnnotation((hit.Page, hit.Annotation.Id));
            var canComment = CommentPolicy.CanEdit(hit.Annotation);
            if (canComment || hit.Annotation.HasComment)
            {
                menu.Items.Add(CommentItem(!hit.Annotation.HasComment ? "Kommentar hinzufügen …" : canComment ? "Kommentar bearbeiten …" : "Kommentar anzeigen", () => OpenSelectedComment()));
            }

            if (hit.Annotation.IsReadOnly)
            {
                menu.Items.Add(new Separator());
                AddDefaultItems(menu);
                return;
            }

            var isHighlight = hit.Annotation is HighlightAnnotation;
            var remove = new MenuItem
            {
                Header = (isHighlight ? "Markierung" : "Strich") + (hit.Annotation.HasComment ? " und Kommentar entfernen" : " entfernen"),
                InputGestureText = "Entf",
            };
            remove.Click += (_, _) => session.Model.RemoveAnnotation(hit.Page, hit.Annotation.Id);
            menu.Items.Add(remove);
            menu.Items.Add(new MenuItem { Header = "Farbe ändern", IsEnabled = false });
            menu.Items.Add(ColorSwatches.Create(isHighlight ? AnnotationPalette.Highlight : AnnotationPalette.Pen, hit.Annotation.Color, color =>
            {
                menu.IsOpen = false;
                session.Model.SetAnnotationColor(hit.Page, hit.Annotation.Id, color);
            }));
            return;
        }

        if (BuildLinkContextMenu(menu, point))
        {
            return;
        }

        if (!AnnotationsLocked)
        {
            menu.Items.Add(CommentItem("Bereich kommentieren …", () => CommentAsync().Forget("comment")));
            menu.Items.Add(new Separator());
        }

        AddDefaultItems(menu);
    }

    private static MenuItem CommentItem(string header, Action click)
    {
        var item = new MenuItem { Header = header, InputGestureText = "Strg+M" };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Raised when a highlight color was picked in the context menu (the toolbar remembers it).</summary>
    public event EventHandler<AnnotationColor>? HighlightColorChosen;

    private void AddDefaultItems(ContextMenu menu)
    {
        menu.Items.Add(new MenuItem { Header = "Kopieren", Command = ApplicationCommands.Copy, CommandTarget = this, InputGestureText = "Strg+C" });
        menu.Items.Add(new MenuItem { Header = "Alles auswählen", Command = ApplicationCommands.SelectAll, CommandTarget = this, InputGestureText = "Strg+A" });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Drucken …", Command = ApplicationCommands.Print, InputGestureText = "Strg+P" });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Zeichentabelle als CSV exportieren …", Command = ExportCharTableCommand, InputGestureText = "Umschalt+F4" });
    }

    // ---------------------------------------------------------------- UI test access

    /// <summary>Scrolls so that a rectangle of a page (page coordinates) is centered (scripted UI test).</summary>
    internal void ScrollIntoViewForTest(int page, RectD pageRect)
    {
        var r = _layout.ToLayoutRect(page, pageRect);
        SetOffset(new Vector(r.Center.X + HorizontalShift - (_viewport.Width / 2), r.Center.Y - (_viewport.Height / 2)));
    }

    /// <summary>Draws a stroke through view points like a mouse drag (scripted UI test).</summary>
    internal void DrawStrokeForTest(IReadOnlyList<Point> points)
    {
        if (points.Count == 0 || !ToolPress(points[0], 1))
        {
            return;
        }

        foreach (var p in points.Skip(1))
        {
            ToolMove(p);
        }

        ToolRelease(points[^1]);
    }
}
