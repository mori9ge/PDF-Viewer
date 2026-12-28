using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using PdfViewer.App.Theme;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Comments (decisions 181 to 184) with the real window: make, drop, read, change, delete, undo, save and open again; an area on a page
/// without text; comments of another program; the card in the view at every zoom and rotation, in every theme.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] CommentCardPage = { 1 };
    private static readonly string[] SavedAnswers = { "Geänderte Antwort", "Zweite Antwort\nmit Zeile" };
    private const string CommentSample = "Prüfen: § 5 Absatz 2\nZweite Zeile mit ÄÖÜ und ß";

    private async Task CommentScenarioAsync()
    {
        var problems = new List<string>();
        void Check(bool ok, string what)
        {
            if (!ok)
            {
                problems.Add(what);
            }
        }

        var folder = Path.GetDirectoryName(_firstPdf!)!;
        var dir = Path.Combine(_outDir, "comments");
        Directory.CreateDirectory(dir);
        var copy = Path.Combine(dir, "kommentar.pdf");
        File.Copy(Path.Combine(folder, "toc.pdf"), copy, overwrite: true);
        var readSystem = ThemeService.ReadSystem;
        var author = Settings.SettingsService.Current.CommentAuthor;
        Settings.SettingsService.Current.CommentAuthor = "Max Beispiel"; // in memory only
        _window.CloseSearchForTest();
        try
        {
            await _window.OpenFileForTestAsync(copy);
            Canvas.SetZoom(1.0);
            await WaitIdleAsync();
            await MakeAndChangeCommentsAsync(Check);
            await AnswerCommentsAsync(Check);
            await ListCommentsAsync(Check);
            await CommentCardPlacesAsync(Check);
            await SaveCommentsAsync(copy, Check);
            await CommentAreaAsync(Path.Combine(folder, "notext.pdf"), Check);
            await ForeignCommentsAsync(Path.Combine(folder, "comments.pdf"), Check);
        }
        finally
        {
            Settings.SettingsService.Current.CommentAuthor = author;
            ThemeService.ReadSystem = readSystem;
            SetAppearance(AppearanceMode.Light);
        }

        ReportReadable("comments");
        Log(problems.Count == 0 ? "comments checks: ok" : "comments checks: FAILED " + string.Join("; ", problems));
    }

    private IReadOnlyList<Annotation> CommentsOn(int page) => Session.Model.GetAnnotations(Session.Model[page]).Comments;

    private static void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>A key as the card gets it.</summary>
    private void CardKey(Key key) => _window.CommentInputForTest.RaiseEvent(
        new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(_window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    /// <summary>"…" of the card: 0 edit, 1 delete.</summary>
    private void PickFromCommentMenu(int index)
    {
        PickFrom(_window.OpenCommentMenuForTest()!, index);
    }

    private static void PickFrom(ContextMenu menu, int index)
    {
        ((MenuItem)menu.Items[index]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.IsOpen = false;
    }

    /// <summary>Completely in the pane at the right, nothing of it over the page (decision 188).</summary>
    private bool CardIsBesideThePages()
    {
        var pane = new Rect(_window.CommentPaneForTest.TranslatePoint(default, Canvas), _window.CommentPaneForTest.RenderSize);
        return pane.Left >= Canvas.ActualWidth && _window.CommentCardForTest is { Height: > 100 } card && pane.Contains(card);
    }

    private async Task CommentSelectionForTestAsync(int page, int line)
    {
        var text = await Session.Text.GetAsync(page);
        await DragAsync(text, text.Lines[line], 0.0, text.Lines[line], 1.0);
        await Canvas.CommentAsync();
        await RenderFrameAsync();
    }

    /// <summary>Where the user would click to read a comment: its sign.</summary>
    private Point SignOf(int page, Annotation comment)
    {
        var view = Canvas.PageViewRectForTest(page);
        var sign = CommentGeometry.Signs(CommentsOn(page), Canvas.Layout.GetPageTransform(page) with { Origin = new PointD(view.X, view.Y) }, Canvas.ActualWidth).Single(s => s.Annotation.Id == comment.Id).Sign;
        return new Point(sign.Center.X, sign.Center.Y);
    }

    private async Task MakeAndChangeCommentsAsync(Action<bool, string> check)
    {
        var model = Session.Model;

        // The pane opens with the first comment; the page stays completely visible beside it.
        var before = Canvas.Zoom;
        // Nothing written, or canceled: nothing in the document.
        await CommentSelectionForTestAsync(0, 1);
        var pageBeside = Canvas.PageViewRectForTest(0);
        check(_window.CommentPaneOpenForTest && CardIsBesideThePages(), $"the card is not beside the page: {_window.CommentCardForTest}");
        check(pageBeside.Left >= 0 && pageBeside.Right <= Canvas.ActualWidth && Canvas.Zoom < before, $"the page does not fit beside the pane: {pageBeside}, zoom {Canvas.Zoom}");
        check(((ScrollViewer)Canvas.ScrollOwner!).ComputedHorizontalScrollBarVisibility != Visibility.Visible, "the page can still be scrolled sideways");
        check(Canvas.OpenComment is { IsNew: true } && _window.CommentCardForTest is not null, "no card for a new comment");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "1-neu", 1.0);
        Press(_window.CommentDoneButtonForTest);
        await CommentSelectionForTestAsync(0, 1);
        _window.CommentInputForTest.Text = "verworfen";
        CardKey(Key.Escape);
        await CommentSelectionForTestAsync(0, 1);
        _window.CommentInputForTest.Text = "verworfen";
        Press(_window.CommentCancelButtonForTest);
        await RenderFrameAsync();
        check(model.GetAnnotations(model[0]).Count == 0 && !model.IsDirty && !model.CanUndo && _window.CommentCardForTest is null, "a canceled or empty comment left something");

        // With text: one step. The first word in bold, italic and underlined, by the buttons.
        await CommentSelectionForTestAsync(0, 1);
        check(_window.CommentBylineForTest == ("Kommentar hinzufügen", "Max Beispiel", "Entwurf", "MB"), $"the draft says {_window.CommentBylineForTest}");
        var input = _window.CommentInputForTest;
        input.Text = CommentSample.Replace("\n", "\r\n", StringComparison.Ordinal);
        var start = input.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward)!;
        input.Selection.Select(start, start.GetPositionAtOffset(7)!);
        var (bold, italic, underline) = _window.CommentFormatButtonsForTest;
        Press(bold);
        Press(italic);
        Press(underline);
        Press(italic);
        check((bold.IsChecked, italic.IsChecked, underline.IsChecked) == (true, false, true), "the format buttons do not show the format");
        await RenderFrameAsync();
        check(_window.CommentLineForTest is not null, "no line from the mark to the card");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "1-schreiben", 1.0, 1.5);
        Press(_window.CommentDoneButtonForTest);
        await WaitIdleAsync();
        check(CommentsOn(0).Count == 1 && CommentsOn(0)[0].Comment == CommentSample && model.UndoDescription == "Kommentar hinzugefügt", "the comment was not added");

        var formatted = CommentContent.Create(CommentSample, new[] { new CommentRun(7, CommentStyle.Bold | CommentStyle.Underline) });
        check(CommentsOn(0)[0].CommentContent.Equals(formatted), "the formats were not kept: " + string.Join(",", CommentsOn(0)[0].CommentContent.Runs));

        // Read by click, changed, kept by a click beside it.
        ClickForTest(SignOf(0, CommentsOn(0)[0]));
        await RenderFrameAsync();
        check(Canvas.OpenComment is { IsNew: false, CanEdit: true, IsEditing: false } && _window.CommentInputForTest.IsReadOnly && _window.CommentInputForTest.Comment.Equals(formatted) && _window.CommentInputForTest.Text.ReplaceLineEndings("\n") == CommentSample, "a click on the sign does not show the comment");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "2-lesen", 1.0, 1.5);
        check(_window.CommentBylineForTest == ("Kommentar", "Max Beispiel", "Gerade eben", "MB"), $"the comment says {_window.CommentBylineForTest}");
        var signAt = SignOf(0, CommentsOn(0)[0]);
        var pageAt = Canvas.PageViewRectForTest(0);
        check(signAt.X > Math.Min(pageAt.Right, Canvas.ActualWidth) - 20 && signAt.X < pageAt.Right, $"the sign is not at the right edge: {signAt} {pageAt}");
        PickFromCommentMenu(0);
        await RenderFrameAsync();
        check(Canvas.OpenComment is { IsEditing: true } && !_window.CommentInputForTest.IsReadOnly && _window.CommentDoneButtonForTest.IsVisible, "\"Bearbeiten\" does not open the text");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "2-bearbeiten", 1.0);
        _window.CommentInputForTest.Text = "Geändert";
        ClickForTest(new Point(5, 5));
        await RenderFrameAsync();
        check(CommentsOn(0)[0].Comment == "Geändert" && _window.CommentCardForTest is null, "a click beside the card does not keep the change");
        model.Undo();
        check(CommentsOn(0)[0].Comment == CommentSample, "undo does not bring back the old text");

        // Undo while the card is open: it follows.
        ClickForTest(SignOf(0, CommentsOn(0)[0]));
        model.Redo();
        await RenderFrameAsync();
        check(_window.CommentInputForTest.Text == "Geändert", "the card does not follow redo");
        model.Undo();
        model.Undo();
        await RenderFrameAsync();
        check(_window.CommentCardForTest is null && CommentsOn(0).Count == 0 && !model.IsDirty, "the card of an undone comment stays");
        model.Redo();

        // Deleted with its mark, and back.
        ClickForTest(SignOf(0, CommentsOn(0)[0]));
        PickFromCommentMenu(1);
        check(model.GetAnnotations(model[0]).Count == 0 && model.UndoDescription == "Kommentar gelöscht", "delete leaves something");
        model.Undo();
        check(CommentsOn(0).Count == 1, "undo does not bring back a deleted comment");
    }

    /// <summary>Answers and status (decision 187): send, change, delete, settle, open again, undo; a draft is not lost and Esc drops it.</summary>
    private async Task AnswerCommentsAsync(Action<bool, string> check)
    {
        var model = Session.Model;
        var reply = _window.CommentReplyInputForTest;
        async Task OpenAsync()
        {
            ClickForTest(SignOf(0, CommentsOn(0)[0]));
            await RenderFrameAsync();
        }

        await OpenAsync();
        check(_window.CommentThreadForTest == ("Offen", "Als gelöst markieren", 0) && !_window.CommentSendButtonForTest.IsEnabled, "a comment without answers");
        reply.Text = "Gute Idee! Ich habe die Studie ergänzt.";
        check(_window.CommentSendButtonForTest.IsEnabled, "an answer cannot be sent");
        Press(_window.CommentSendButtonForTest);
        await RenderFrameAsync();
        var thread = CommentsOn(0)[0].Thread;
        check(thread.Replies.Length == 1 && thread.Replies[0].Author == "Max Beispiel" && reply.Text.Length == 0 && _window.CommentThreadForTest.Replies == 1 && _window.CommentCardForTest is not null, "the answer was not added");

        // A draft survives an undo and a click beside the card, not Esc.
        reply.Text = "Zweite Antwort\nmit Zeile";
        model.Undo();
        await RenderFrameAsync();
        check(_window.CommentThreadForTest.Replies == 0 && reply.Text == "Zweite Antwort\nmit Zeile", "undo drops the draft or keeps the answer");
        model.Redo();
        ClickForTest(new Point(5, 5));
        await RenderFrameAsync();
        check(CommentsOn(0)[0].Thread.Replies.Length == 2 && _window.CommentCardForTest is null, "a draft was lost");
        await OpenAsync();
        reply.Text = "verworfen";
        CardKey(Key.Escape);
        await OpenAsync();
        check(CommentsOn(0)[0].Thread.Replies.Length == 2 && reply.Text.Length == 0, "Esc keeps the draft");

        // Settled: shown in the card and by the sign.
        Press(_window.CommentResolveButtonForTest);
        await RenderFrameAsync();
        check(CommentsOn(0)[0].Thread.Status.IsResolved && _window.CommentThreadForTest == ("Gelöst", "Wieder öffnen", 2), $"not settled: {_window.CommentThreadForTest}");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "6-antworten", 1.0, 1.5);

        // An answer is changed in the same editor; the card comes back to reading.
        var first = CommentsOn(0)[0].Thread.Replies[0].Id;
        PickFrom(_window.OpenReplyMenuForTest(first)!, 0);
        await RenderFrameAsync();
        check(_window.CommentBylineForTest.Title == "Antwort bearbeiten" && _window.CommentInputForTest.Text.StartsWith("Gute Idee", StringComparison.Ordinal), "the answer is not in the editor");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "6-antwort-bearbeiten", 1.0);
        _window.CommentInputForTest.Text = "Geänderte Antwort";
        Press(_window.CommentDoneButtonForTest);
        await RenderFrameAsync();
        check(CommentsOn(0)[0].Thread.Replies[0].Content.Text == "Geänderte Antwort" && Canvas.OpenComment is { IsEditing: false } && _window.CommentInputForTest.Comment.Equals(CommentsOn(0)[0].CommentContent), "the answer was not changed");
        PickFrom(_window.OpenReplyMenuForTest(first)!, 1);
        await RenderFrameAsync();
        check(CommentsOn(0)[0].Thread.Replies.Length == 1, "the answer was not deleted");
        model.Undo();
        await RenderFrameAsync();
        check(_window.CommentThreadForTest.Replies == 2, "the card does not follow undo");

        // Many answers: the card scrolls, the field stays in view.
        var steps = 0;
        for (; steps < 12; steps++)
        {
            reply.Text = $"Antwort {steps} mit etwas mehr Text, damit sie über zwei Zeilen geht";
            Press(_window.CommentSendButtonForTest);
        }

        await RenderFrameAsync();
        check(CardIsBesideThePages() && _window.CommentCardForTest is { } card && _window.CommentSendButtonForTest.TranslatePoint(default, Canvas).Y < card.Bottom, "the field for answers is out of view");
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "6-viele-antworten", 1.0);
        for (; steps > 0; steps--)
        {
            model.Undo();
        }

        Canvas.CancelComment();
        await RenderFrameAsync();
    }

    /// <summary>All comments of the document (decision 188): also of pages never shown, by click and back, following every change; the zoom comes back.</summary>
    private async Task ListCommentsAsync(Action<bool, string> check)
    {
        var model = Session.Model;
        async Task ListedAsync()
        {
            for (var i = 0; i < 200 && _window.ReadingCommentsForTest; i++)
            {
                await Task.Delay(25);
            }

            await RenderFrameAsync();
        }

        check(_window.CommentListVisibleForTest, "the list is not shown without an open comment");
        var added = new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(new RectD(72, 700, 100, 14)) }) { Comment = "Auf der letzten Seite", Author = "Erika Beispiel" };
        model.AddAnnotations(new[] { (model[5], (Annotation)added) });
        await ListedAsync();
        var list = _window.CommentListForTest;
        check(list.Count == 2 && list[0].Place == "Seite 1" && list[0].Info.StartsWith("Gelöst · ", StringComparison.Ordinal) && list[0].Info.EndsWith("2 Antworten", StringComparison.Ordinal) && list[1].AccessibleName.StartsWith("Seite 6, Erika Beispiel: Auf der letzten Seite. Offen", StringComparison.Ordinal),
            "the list says " + string.Join(" / ", list.Select(i => i.AccessibleName)));
        check(_window.CommentListInfoForTest.Length == 0, "still reading: " + _window.CommentListInfoForTest);
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "7-liste", 1.0, 1.5);

        _window.OpenListedCommentForTest(1);
        await RenderFrameAsync();
        check(Canvas.CurrentPage == 5 && Canvas.OpenComment is { IsEditing: false } && Canvas.OpenComment.Annotation.Id == added.Id && CardIsBesideThePages() && !_window.CommentListVisibleForTest,
            $"a click in the list does not open the comment: page {Canvas.CurrentPage}, card {_window.CommentCardForTest}, view {Canvas.ActualHeight}, list {_window.CommentListVisibleForTest}");
        Press(_window.CommentPaneBackForTest);
        await RenderFrameAsync();
        check(Canvas.OpenComment is null && _window.CommentListVisibleForTest, "no way back to the list");
        model.Undo();
        await ListedAsync();
        check(_window.CommentListForTest.Count == 1, "the list does not follow undo");

        // Closed: the pages get their width and zoom back; F8 opens it again.
        var (zoom, width) = (Canvas.Zoom, Canvas.ActualWidth);
        _window.SetCommentPane(false);
        await RenderFrameAsync();
        check(Canvas.Zoom == 1.0 && zoom < 1.0 && Canvas.ActualWidth > width + 200, $"closing the pane: zoom {zoom} -> {Canvas.Zoom}, width {width} -> {Canvas.ActualWidth}");
        MainWindow.CommentPaneCommand.Execute(null, _window);
        await ListedAsync();
        check(_window.CommentPaneOpenForTest && Canvas.Zoom == zoom && _window.CommentListForTest.Count == 1, "the pane does not open again");
        Canvas.GoToPage(0);
        await WaitIdleAsync();
    }

    /// <summary>The card is completely in the view beside its mark at every zoom and rotation, also at the edges of the page.</summary>
    private async Task CommentCardPlacesAsync(Action<bool, string> check)
    {
        var model = Session.Model;
        var marks = new[] { new RectD(2, 2, 60, 12), new RectD(530, 4, 60, 12), new RectD(4, 826, 60, 12), new RectD(530, 826, 60, 12), new RectD(20, 400, 550, 40) }
            .Select((r, i) => (Annotation)new HighlightAnnotation(AnnotationIds.Next(), AnnotationPalette.DefaultHighlight, new[] { Quad.FromRect(r) }) { Comment = $"Stelle {i}" }).ToArray();
        model.AddAnnotations(marks.Select(m => (model[1], m)).ToList());
        var steps = 1;
        var slowest = 0.0;
        for (var turn = 0; turn < 4; turn++)
        {
            foreach (var zoom in new[] { 0.25, 1.0, 6.0 })
            {
                Canvas.SetZoom(zoom);
                foreach (var mark in marks)
                {
                    Canvas.ScrollIntoViewForTest(1, mark.Bounds);
                    await RenderFrameAsync();
                    Session.Perf.ResetMaxFrame();
                    ClickForTest(SignOf(1, mark));
                    await RenderFrameAsync();
                    slowest = Math.Max(slowest, Session.Perf.MaxFrameMilliseconds);
                    var where = string.Create(CultureInfo.InvariantCulture, $"{turn * 90}°, {zoom:P0}, {mark.Comment}");
                    check(Canvas.OpenComment?.Annotation.Id == mark.Id, $"not opened: {where}");
                    check(CardIsBesideThePages(), $"card outside: {where} {_window.CommentCardForTest}");
                }

                if (zoom >= 1)
                {
                    CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), string.Create(CultureInfo.InvariantCulture, $"3-karte-{turn * 90}-{zoom * 100:0}"), 1.0);
                }
            }

            Canvas.CommitComment();
            model.Rotate(CommentCardPage, 90);
            steps++;
            await RenderFrameAsync();
        }

        check(slowest < 16, string.Create(CultureInfo.InvariantCulture, $"slowest frame {slowest:F1} ms"));
        Log(string.Create(CultureInfo.InvariantCulture, $"comments: slowest frame with a card {slowest:F2} ms"));

        // Scrolled away: a card that is only read closes, one being written stays in the view.
        Canvas.SetZoom(1.0);
        Canvas.ScrollIntoViewForTest(1, marks[0].Bounds);
        await RenderFrameAsync();
        ClickForTest(SignOf(1, marks[0]));
        Canvas.GoToPage(4);
        await RenderFrameAsync();
        check(_window.CommentCardForTest is null, "the card stays after its place was scrolled away");
        Canvas.ScrollIntoViewForTest(1, marks[0].Bounds);
        await RenderFrameAsync();
        ClickForTest(SignOf(1, marks[0]));
        Canvas.EditOpenComment();
        _window.CommentInputForTest.Text = "unfertig";
        Canvas.GoToPage(4);
        await RenderFrameAsync();
        check(CardIsBesideThePages(), "an unfinished comment is out of view");
        Canvas.CancelComment();
        for (var i = 0; i < steps; i++)
        {
            model.Undo();
        }

        Canvas.GoToPage(0);
        await WaitIdleAsync();
    }

    private async Task SaveCommentsAsync(string path, Action<bool, string> check)
    {
        // Saving finishes a comment that is still being written.
        await CommentSelectionForTestAsync(0, 0);
        _window.CommentInputForTest.Text = "noch offen §";
        check(await _window.SaveAsync(saveAs: false), "not saved");
        check(!Session.Model.IsDirty && _window.CommentCardForTest is null, "dirty after saving");
        await _window.OpenFileForTestAsync(path);
        await WaitIdleAsync();
        check(CommentsOn(0).Select(c => c.Comment).Order(StringComparer.Ordinal).SequenceEqual(new[] { CommentSample, "noch offen §" }.Order(StringComparer.Ordinal)), "the comments did not come back from the file");
        check(CommentsOn(0).Any(c => c.CommentContent.IsFormatted && c.CommentContent.Runs[0] == new CommentRun(7, CommentStyle.Bold | CommentStyle.Underline) && c.Author == "Max Beispiel"), "formats or name did not come back from the file");
        var saved = CommentsOn(0).Single(c => c.Comment == CommentSample).Thread;
        check(saved.Status is { IsResolved: true, Author: "Max Beispiel" } && saved.Replies.Select(r => r.Content.Text).SequenceEqual(SavedAnswers), "answers or status did not come back from the file");
        check(CommentsOn(1).Count == 0, "undone comments were saved");

        // Closing the tab counts a comment still being written as a change.
        await CommentSelectionForTestAsync(2, 0);
        _window.CommentInputForTest.Text = "nicht verlieren";
        var asked = new List<string>();
        _window.AskUnsaved = name =>
        {
            asked.Add(name);
            return UnsavedChangesChoice.Cancel;
        };
        MainWindow.CloseTabCommand.Execute(null, _window);
        await RenderFrameAsync();
        _window.AskUnsaved = null;
        check(asked.Count == 1 && CommentsOn(2).Count == 1, "closing the tab drops an unfinished comment without a question");
        Session.Model.Undo();
    }

    private async Task CommentAreaAsync(string path, Action<bool, string> check)
    {
        await _window.OpenFileForTestAsync(path);
        Canvas.SetZoom(1.0);
        await WaitIdleAsync();
        var (from, to) = (Canvas.PageToViewPoint(0, new PointD(100, 120)), Canvas.PageToViewPoint(0, new PointD(300, 220)));

        // Too small, then Esc in the middle, then a real one.
        MainWindow.CommentCommand.Execute(null, _window);
        check(Canvas.Tools.Mode == ToolMode.Comment, "no area mode without a selection");
        Canvas.DrawStrokeForTest(new[] { from, new Point(from.X + 1, from.Y + 1) });
        check(Canvas.OpenComment is null && Canvas.Tools.Mode == ToolMode.Comment, "a click makes a comment");
        Canvas.DrawStrokeForTest(new[] { from, new Point(from.X + 60, from.Y + 30), to });
        await RenderFrameAsync();
        check(Canvas.OpenComment is { IsNew: true } && Canvas.Tools.Mode == ToolMode.Select, "no card for the area");
        _window.CommentInputForTest.Text = "Abbildung prüfen";
        CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), "4-bereich", 1.0);
        Canvas.CommitComment();
        await WaitIdleAsync();
        var area = CommentsOn(0).SingleOrDefault();
        check(area is HighlightAnnotation && Math.Abs(area.Bounds.Left - 100) < 1 && Math.Abs(area.Bounds.Bottom - 220) < 1, $"area at {area?.Bounds}");
        Session.Model.Undo();
        check(!Session.Model.IsDirty, "the area is more than one step");
    }

    private async Task ForeignCommentsAsync(string path, Action<bool, string> check)
    {
        await _window.OpenFileForTestAsync(path);
        await WaitIdleAsync();

        // Opened beside the pane: this document fits as well.
        var fitting = Canvas.PageViewRectForTest(0);
        check(_window.CommentPaneOpenForTest && fitting.Left >= 0 && fitting.Right <= Canvas.ActualWidth, $"a document opened beside the pane does not fit: {fitting} of {Canvas.ActualWidth}");

        // The list has the comments of both pages without having shown the second one.
        for (var i = 0; i < 200 && (_window.ReadingCommentsForTest || _window.CommentListForTest.Count < 7); i++)
        {
            await Task.Delay(25);
        }

        check(string.Join(",", _window.CommentListForTest.Select(c => c.Text.Split(' ', '\n')[0])) == "Notiz,Prüfen:,Unterstrichen:,Rechteck,Zeichnung,Gesperrter,Kommentar", "list: " + string.Join(",", _window.CommentListForTest.Select(c => c.Text.Split(' ', '\n')[0])));

        // By keyboard through the whole document and back to the first one.
        var seen = new List<string>();
        for (var i = 0; i < 8; i++)
        {
            check(await Canvas.GoToNextCommentAsync(), "no next comment");
            await RenderFrameAsync();
            seen.Add(Canvas.OpenComment?.Annotation.Comment.Split(' ', '\n')[0] ?? "-");
        }

        check(string.Join(",", seen) == "Notiz,Prüfen:,Unterstrichen:,Rechteck,Zeichnung,Gesperrter,Kommentar,Notiz", "order: " + string.Join(",", seen));
        check(_window.CommentInputForTest.IsReadOnly && _window.OpenCommentMenuForTest() is null && !_window.CommentDoneButtonForTest.IsVisible && !Canvas.OpenComment!.CanEdit, "a sticky note of another program can be changed");
        _window.CommentReplyInputForTest.Text = "Antwort auf die Notiz";
        Press(_window.CommentSendButtonForTest);
        await RenderFrameAsync();
        check(Session.Model.UndoDescription == "Antwort hinzugefügt" && _window.CommentThreadForTest == ("Offen", "Als gelöst markieren", 1), $"a sticky note of another program cannot be answered: {_window.CommentThreadForTest}");
        Session.Model.Undo();
        await RenderFrameAsync();
        check(_window.CommentThreadForTest.Replies == 0 && !Session.Model.IsDirty, "undo does not take back an answer");
        Canvas.CommitComment();
        check(!Canvas.DeleteSelectedAnnotation() || Session.Model.IsDirty == false, "a sticky note of another program was deleted");

        // A link inside a commented rectangle still works; beside it a click opens the comment.
        await Session.Links.GetAsync(Session.Model[0]);
        check(Canvas.LinkAtForTest(Canvas.PageToViewPoint(0, new PointD(212, 317)))?.Target == "https://example.com/im-rechteck", "the rectangle covers its link");
        ClickForTest(Canvas.PageToViewPoint(0, new PointD(160, 260)));
        check(Canvas.OpenComment?.Annotation.Comment.StartsWith("Rechteck", StringComparison.Ordinal) == true, "a click into the rectangle does not open its comment");
        Canvas.CommitComment();

        foreach (var (name, prepare) in new (string, Action)[]
                 {
                     ("hell", () => SetAppearance(AppearanceMode.Light)),
                     ("dunkel", () => SetAppearance(AppearanceMode.Dark)),
                     ("kontrast", () =>
                     {
                         ThemeService.ReadSystem = () => (false, true);
                         SetAppearance(AppearanceMode.System);
                         ThemeService.Refresh();
                     }),
                 })
        {
            prepare();
            foreach (var comment in new[] { "Prüfen:", "Unterstrichen:" })
            {
                ClickForTest(SignOf(0, CommentsOn(0).Single(c => c.Comment.StartsWith(comment, StringComparison.Ordinal))));
                await WaitIdleAsync();
                var file = $"5-{name}-{(comment[0] == 'P' ? "bearbeitbar" : "fremd")}";
                if (name == "kontrast")
                {
                    CaptureWindow(Path.Combine("comments", file)); // the colors of this Windows without its contrast theme: nothing to measure
                }
                else
                {
                    CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), file, 1.0);
                }
            }

            Canvas.CommitComment();
            await RenderFrameAsync();
            if (name != "kontrast")
            {
                CaptureScaled(Root(_window), Path.Combine(_outDir, "comments"), $"7-liste-{name}", 1.0);
            }
        }

        _window.SetCommentPane(false);
        check(!Session.Model.IsDirty, "reading changed the document");
    }
}
