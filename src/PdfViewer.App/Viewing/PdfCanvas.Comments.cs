using System.Windows;
using System.Windows.Media;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Comments in the main view (decisions 181 to 184): marking a text selection or an area for a new comment, the sign at commented
/// places, opening a comment by click or key, and what closing it does. The card with the text belongs to the window
/// (MainWindow.Comments); it reports every change of the text to <see cref="OpenComment"/>, so whatever ends the editing (a click,
/// saving, another tab) can finish it here. The rules are in Core (<see cref="CommentPolicy"/>, <see cref="CommentGeometry"/>).
/// </summary>
public sealed partial class PdfCanvas
{
    private static readonly double[] AreaDashes = { 4.0, 3.0 }; // before the pen that uses it
    private static readonly Pen AreaPen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.EditChrome, 1.5, new DashStyle(AreaDashes, 0));

    private (int Page, PointD Start, PointD End)? _commentArea;
    private CancellationTokenSource? _commentSearch;

    /// <summary>A comment shown in the card.</summary>
    internal sealed class CommentEdit(int page, PageRef key, Annotation annotation, IReadOnlyList<(PageRef Page, Annotation Annotation)>? marks, bool canEdit, bool isEditing)
    {
        /// <summary>Page of the list the card stands at (a page can be there twice).</summary>
        public int Page { get; } = page;

        public PageRef Key { get; } = key;

        public Annotation Annotation { get; set; } = annotation;

        /// <summary>The marks of a new comment; nothing of them is in the document yet.</summary>
        public IReadOnlyList<(PageRef Page, Annotation Annotation)>? Marks { get; } = marks;

        public bool IsNew => Marks is not null;

        public bool CanEdit { get; } = canEdit;

        /// <summary>The text is being written; else the card only shows it (decision 185).</summary>
        public bool IsEditing { get; set; } = canEdit && isEditing;

        /// <summary>What the card holds.</summary>
        public CommentContent Content { get; set; } = annotation.CommentContent;

        public bool IsChanged => CommentPolicy.OnClose(IsNew, Annotation.CommentContent, Content) != CommentAction.None;
    }

    /// <summary>The comment in the card, or null.</summary>
    internal CommentEdit? OpenComment { get; private set; }

    /// <summary>A comment was opened, closed or changed from outside. The argument: the text gets the keyboard.</summary>
    internal event EventHandler<bool>? OpenCommentChanged;

    /// <summary>The view was drawn while a comment is open: the card follows its place.</summary>
    internal event EventHandler? OpenCommentMoved;

    /// <summary>The mark of the open comment and its sign (for a new one: where it will be) in view coordinates.</summary>
    internal (RectD Mark, RectD Sign)? OpenCommentPlace
    {
        get
        {
            if (OpenComment is not { } open || open.Page >= PageCount || _session is not { } session)
            {
                return null;
            }

            var toView = PageTextTransform(open.Page, PageViewRect(open.Page));
            var mark = CommentGeometry.Anchor(open.Annotation, toView);
            if (!CommentGeometry.HasSign(open.Annotation) && !open.IsNew && open.Annotation.HasComment)
            {
                return (mark, mark); // a sticky note: its own picture is the sign
            }

            var sign = CommentGeometry.Signs(session.Model.GetAnnotations(open.Key).Comments, toView, _viewport.Width).Where(s => s.Annotation.Id == open.Annotation.Id).Select(s => (RectD?)s.Sign).FirstOrDefault();
            return (mark, sign ?? CommentGeometry.SignPlace(open.Annotation, toView, _viewport.Width));
        }
    }

    // ---------------------------------------------------------------- new comments

    /// <summary>
    /// Ctrl+M: a comment on the selected text; without a selection the comment of the selected mark; else the mode for drawing an area.
    /// </summary>
    public async Task CommentAsync()
    {
        CommitComment();
        if (AnnotationsLocked || _session is null)
        {
            return;
        }

        if (!Selection.IsEmpty)
        {
            var marks = await MarksOfSelectionAsync(HighlightColor);
            if (marks.Count > 0 && !AnnotationsLocked)
            {
                Selection.Clear();
                BeginComment(marks);
            }
        }
        else if (!OpenSelectedComment())
        {
            Tools.Toggle(ToolMode.Comment);
            StatusMessage?.Invoke(this, Tools.Mode == ToolMode.Comment ? "Kommentar: Bereich aufziehen (Esc beendet)" : "Auswahl-Modus");
        }
    }

    /// <summary>Opens the card for marks that are not in the document yet.</summary>
    private void BeginComment(IReadOnlyList<(PageRef Page, Annotation Annotation)> marks)
    {
        SetSelectedAnnotation(null);
        var key = AnnotationStore.Key(marks[0].Page);
        Show(new CommentEdit(DisplayPageOf(key), key, marks[0].Annotation, marks, canEdit: true, isEditing: true), focus: true);
    }

    private void BeginArea(Point p)
    {
        var page = _layout.HitTestPage(ViewToLayout(p));
        if (page >= 0 && !AnnotationsLocked)
        {
            var start = _layout.ToPagePoint(page, ViewToLayout(p));
            _commentArea = (page, start, start);
        }
    }

    private bool MoveArea(Point p)
    {
        if (_commentArea is not { } area || area.Page >= PageCount)
        {
            return false;
        }

        _commentArea = area with { End = _layout.ToPagePoint(area.Page, ViewToLayout(p)) };
        InvalidateVisual();
        return true;
    }

    private bool FinishArea(Point p)
    {
        if (!MoveArea(p) || _commentArea is not { } area)
        {
            return false;
        }

        CancelArea();
        if (AnnotationsLocked || _session is not { } session)
        {
            return true;
        }

        if (CommentGeometry.AreaFromDrag(area.Start, area.End, _layout.GetPageTransform(area.Page).PageBox) is not { } rect)
        {
            StatusMessage?.Invoke(this, "Kommentar: Bereich mit gedrückter Maustaste aufziehen");
            return true;
        }

        Tools.Set(ToolMode.Select);
        var mark = new HighlightAnnotation(AnnotationIds.Next(), HighlightColor, new[] { Quad.FromRect(rect) });
        BeginComment(new[] { (session.PageAt(area.Page), (Annotation)mark) });
        return true;
    }

    private void CancelArea()
    {
        if (_commentArea is not null)
        {
            _commentArea = null;
            InvalidateVisual();
        }
    }

    // ---------------------------------------------------------------- open, change, delete

    /// <summary>Selects an annotation and shows its comment, if it has one.</summary>
    private void SelectAndShow(int page, PageRef key, Annotation annotation)
    {
        SetSelectedAnnotation((key, annotation.Id));
        if (annotation.HasComment)
        {
            Show(new CommentEdit(page, key, annotation, null, CommentPolicy.CanEdit(annotation) && !AnnotationsLocked, isEditing: false), focus: false);
        }
    }

    /// <summary>Enter, Ctrl+M and the context menu: the comment of the selected annotation, also a first one. False if it can have none.</summary>
    internal bool OpenSelectedComment()
    {
        if (SelectedAnnotation is not { } selected || _session?.Model.GetAnnotations(selected.Page).Find(selected.Id) is not { } annotation)
        {
            return false;
        }

        var canEdit = CommentPolicy.CanEdit(annotation) && !AnnotationsLocked;
        if (!canEdit && !annotation.HasComment)
        {
            return false;
        }

        CommitComment();
        Show(new CommentEdit(DisplayPageOf(selected.Page), selected.Page, annotation, null, canEdit, isEditing: true), focus: true);
        return true;
    }

    /// <summary>"Bearbeiten" in the card: from reading to writing.</summary>
    internal void EditOpenComment()
    {
        if (OpenComment is { CanEdit: true, IsEditing: false } edit && !AnnotationsLocked)
        {
            edit.IsEditing = true;
            OpenCommentChanged?.Invoke(this, true);
        }
    }

    private void Show(CommentEdit edit, bool focus)
    {
        OpenComment = edit;
        InvalidateVisual();
        OpenCommentChanged?.Invoke(this, focus);
    }

    /// <summary>Closes the card and keeps what was typed: one undo step, or none if nothing changed or a new comment is empty.</summary>
    internal void CommitComment() => CloseComment(commit: true);

    /// <summary>Closes the card without a change; a new comment leaves nothing behind.</summary>
    internal void CancelComment() => CloseComment(commit: false);

    private void CloseComment(bool commit)
    {
        if (OpenComment is not { } edit)
        {
            return;
        }

        OpenComment = null; // first: the change below raises AnnotationsChanged
        OpenCommentChanged?.Invoke(this, false);
        InvalidateVisual();
        if (!commit || !edit.CanEdit || AnnotationsLocked || _session is not { } session)
        {
            return;
        }

        var author = Settings.SettingsService.Current.CommentAuthor;
        switch (CommentPolicy.OnClose(edit.IsNew, edit.Annotation.CommentContent, edit.Content))
        {
            case CommentAction.Add:
                session.Model.AddAnnotations(CommentPolicy.Attach(edit.Marks!, edit.Content, author, DateTimeOffset.UtcNow), "Kommentar hinzugefügt");
                break;
            case CommentAction.Change:
                Replace(session, edit, a => CommentPolicy.Write(a, edit.Content, author, DateTimeOffset.UtcNow), "Kommentar geändert");
                break;
            case CommentAction.ClearText:
                Replace(session, edit, a => CommentPolicy.Clear(a, DateTimeOffset.UtcNow), "Kommentar entfernt");
                break;
        }
    }

    /// <summary>"Löschen" in the card: the comment with its mark; a drawing stays (<see cref="CommentPolicy.DeletesMark"/>).</summary>
    internal void DeleteComment()
    {
        if (OpenComment is not { IsNew: false, CanEdit: true } edit || AnnotationsLocked || _session is not { } session)
        {
            return;
        }

        CancelComment();
        if (CommentPolicy.DeletesMark(edit.Annotation))
        {
            session.Model.RemoveAnnotations(new[] { (edit.Key, edit.Annotation.Id) }, "Kommentar gelöscht");
        }
        else
        {
            Replace(session, edit, a => CommentPolicy.Clear(a, DateTimeOffset.UtcNow), "Kommentar gelöscht");
        }
    }

    /// <summary>The annotation as it is now (its color may have changed) with another comment.</summary>
    private static void Replace(DocumentSession session, CommentEdit edit, Func<Annotation, Annotation> change, string description)
    {
        if (session.Model.GetAnnotations(edit.Key).Find(edit.Annotation.Id) is { } current)
        {
            session.Model.ReplaceAnnotation(edit.Key, change(current), description);
        }
    }

    /// <summary>Undo, redo or another change: the card shows the new state, or closes if its annotation is gone.</summary>
    private void RefreshOpenComment(DocumentSession session)
    {
        if (OpenComment is not { IsNew: false } edit)
        {
            return;
        }

        var current = session.Model.GetAnnotations(edit.Key).Find(edit.Annotation.Id);
        if (current is null || (!current.HasComment && !edit.IsChanged && edit.Annotation.HasComment))
        {
            CancelComment();
            return;
        }

        var changed = edit.IsChanged;
        var other = !current.CommentContent.Equals(edit.Annotation.CommentContent);
        edit.Annotation = current;
        if (other && !changed)
        {
            edit.Content = current.CommentContent;
            OpenCommentChanged?.Invoke(this, false);
        }
    }

    // ---------------------------------------------------------------- keyboard: next comment

    /// <summary>
    /// Ctrl+Shift+M: the next comment of the document from the selected one or the current page on, starting over at the end. Pages
    /// that were never shown are read in the background. False if there is none.
    /// </summary>
    public async Task<bool> GoToNextCommentAsync()
    {
        CommitComment();
        _commentSearch?.Cancel();
        if (_session is not { } session || PageCount == 0)
        {
            return false;
        }

        using var search = new CancellationTokenSource();
        _commentSearch = search;
        try
        {
            var pages = session.Model.Pages;
            var selected = SelectedAnnotation;
            var start = selected is { } s ? DisplayPageOf(s.Page) : Math.Max(0, CurrentPage);
            for (var i = 0; i <= pages.Count; i++)
            {
                var page = (start + i) % pages.Count;
                var key = AnnotationStore.Key(pages[page]);
                var annotations = session.Model.GetManagedAnnotations(session.Model.Annotations, key) ?? await Task.Run(() => ReadAnnotations(session, key), search.Token);
                if (search.IsCancellationRequested || _session != session || !ReferenceEquals(session.Model.Pages, pages))
                {
                    return false;
                }

                if (annotations is not null && CommentNavigation.Next(annotations.Comments, i == 0 ? selected?.Id : null) is { } next)
                {
                    EnsureVisible(page, next.Bounds);
                    SetSelectedAnnotation((key, next.Id));
                    Show(new CommentEdit(page, key, next, null, CommentPolicy.CanEdit(next) && !AnnotationsLocked, isEditing: false), focus: true);
                    return true;
                }
            }

            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            if (ReferenceEquals(_commentSearch, search))
            {
                _commentSearch = null;
            }
        }
    }

    /// <summary>Background thread. Null if the page cannot be read now: it is skipped.</summary>
    private static PageAnnotations? ReadAnnotations(DocumentSession session, PageRef key)
    {
        try
        {
            return session.Model.AnnotationSource?.GetImported(key);
        }
        catch (Exception ex) when (ex is DocumentUnavailableException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>The page of the list that shows this source page, the one nearest to the current page.</summary>
    private int DisplayPageOf(PageRef key)
    {
        var pages = _session?.Model.Pages ?? Array.Empty<PageRef>();
        var current = CurrentPage;
        var best = -1;
        for (var i = 0; i < pages.Count; i++)
        {
            if (AnnotationStore.Key(pages[i]) == key && (best < 0 || Math.Abs(i - current) < Math.Abs(best - current)))
            {
                best = i;
            }
        }

        return Math.Max(0, best);
    }

    // ---------------------------------------------------------------- drawing, hit testing

    /// <summary>The comment whose sign is under the pointer.</summary>
    private Annotation? HitCommentSign(DocumentSession session, int page, Point viewPoint)
    {
        var comments = session.Model.GetAnnotations(session.PageAt(page)).Comments;
        if (comments.Count == 0)
        {
            return null;
        }

        var transform = PageTextTransform(page, PageViewRect(page));
        return CommentGeometry.Signs(comments, transform, _viewport.Width).LastOrDefault(s => s.Sign.Contains(new PointD(viewPoint.X, viewPoint.Y))).Annotation;
    }

    /// <summary>
    /// The signs of a page (smooth layer, always the same size), the marks of a comment being written and the area being drawn. None of
    /// it is part of the page: it is neither printed nor saved.
    /// </summary>
    private void DrawPageComments(DrawingContext signs, DrawingContext overlays, DocumentSession session, int page, Rect pageViewRect)
    {
        var pageRef = session.PageAt(page);
        var comments = session.Model.GetAnnotations(pageRef).Comments;
        var marks = OpenComment?.Marks;
        if (comments.Count == 0 && marks is null && _commentArea?.Page != page)
        {
            return;
        }

        var transform = PageTextTransform(page, pageViewRect);
        foreach (var (_, sign) in CommentGeometry.Signs(comments, transform, _viewport.Width))
        {
            if (sign.Bottom > 0 && sign.Top < _viewport.Height)
            {
                signs.PushTransform(new TranslateTransform(sign.X, sign.Y));
                signs.DrawDrawing(AnnotationVisuals.CommentSign);
                signs.Pop();
            }
        }

        if (marks is not null)
        {
            foreach (var (markPage, mark) in marks)
            {
                if (AnnotationStore.Key(markPage) == AnnotationStore.Key(pageRef) && mark is HighlightAnnotation highlight)
                {
                    var brush = AnnotationVisuals.PreviewBrush(highlight.Color);
                    foreach (var quad in highlight.Quads)
                    {
                        overlays.DrawRectangle(brush, null, PageTextToView(page, pageViewRect, quad.Bounds));
                    }
                }
            }
        }

        if (_commentArea is { } area && area.Page == page && CommentGeometry.AreaFromDrag(area.Start, area.End, transform.PageBox) is { } rect)
        {
            overlays.DrawRectangle(AnnotationVisuals.PreviewBrush(HighlightColor), AreaPen, PageTextToView(page, pageViewRect, rect));
        }
    }
}
