using System.Diagnostics;
using System.Windows;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Text box scenarios (G4) on the first document: draw a box, type (umlauts, an unsupported character), confirm, select,
/// move, resize, change format, undo/redo, rotated page; screenshots of editing and of the result.
/// </summary>
internal sealed partial class UiTest
{
    private TextBoxAnnotation? BoxOn(int page) =>
        Session.Model.GetAnnotations(Session.Model[page]).Items.OfType<TextBoxAnnotation>().LastOrDefault();

    /// <summary>
    /// Keys and passage formats inside a box: Space from the editor must not page down the view; bold/italic/color apply
    /// to the selected passage only; a format without selection applies to what is typed next.
    /// </summary>
    private async Task PassageFormatScenarioAsync()
    {
        // The text box mode drops the box selection, so these are only the defaults for the new box.
        Canvas.Tools.Set(ToolMode.TextBox);
        Canvas.ApplyTextBoxFormat(fontSize: 14, color: new AnnotationColor(0, 0, 0), bold: false, italic: false, alignment: TextBoxAlignment.Left);
        var start = Canvas.PageToViewPoint(0, new PointD(330, 420));
        var input = Canvas.CreateTextBoxForTest(start, new Point(start.X + 300, start.Y + 90));
        if (input is null)
        {
            return;
        }

        input.Text = "Normal fett und kursiv";
        await RenderFrameAsync();

        // A real key event from the editor: the view must leave Space to the text box (no page down).
        var offset = Canvas.VerticalOffset;
        var source = PresentationSource.FromVisual(input);
        var space = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source!, 0, System.Windows.Input.Key.Space)
        {
            RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
        };
        input.RaiseEvent(space);
        Log($"textbox: Space in the editor handled by the view {space.Handled}, offset changed {Math.Abs(Canvas.VerticalOffset - offset) > 0.1}");

        // "fett" bold and red, "kursiv" italic: only these passages.
        input.Select(7, 4);
        Canvas.ApplyTextBoxFormat(bold: true, color: new AnnotationColor(0xE5, 0x39, 0x35));
        input.Select(16, 6);
        Canvas.ApplyTextBoxFormat(italic: true);

        // Without a selection a format applies to what is typed next.
        input.Select(input.Text.Length, 0);
        Canvas.ApplyTextBoxFormat(fontSize: 20);
        input.Text += " groß";
        await RenderFrameAsync();
        Capture("98-textbox-passages-editing");

        Canvas.CommitTextBoxEdit();
        await WaitIdleAsync();
        var box = BoxOn(0)!;
        var runs = string.Join(" | ", box.Content.Runs.Select(r => $"{box.Text.Substring(box.Content.Runs.TakeWhile(x => x != r).Sum(x => x.Length), r.Length)}:{r.Style.FontSize:0}pt{(r.Style.IsBold ? " fett" : string.Empty)}{(r.Style.IsItalic ? " kursiv" : string.Empty)} {r.Style.Color}"));
        Log($"textbox: passages {box.Content.Runs.Count}: {runs}");
        Capture("99-textbox-passages");
    }

    private async Task TextBoxScenarioAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(0);
        await WaitIdleAsync();

        // Draw a box in text box mode; the editor opens at once.
        Canvas.Tools.Set(ToolMode.TextBox);
        _window.SetTextBoxDefaultsForTest(18, new AnnotationColor(0xE5, 0x39, 0x35));
        var from = Canvas.PageToViewPoint(0, new PointD(320, 160));
        var to = Canvas.PageToViewPoint(0, new PointD(120, 60)); // drawn up and to the left: normalized
        var input = Canvas.CreateTextBoxForTest(from, to);
        Log($"textbox: editor after drag {(input is null ? "none" : "open")}, format area visible {_window.TextBoxFormatVisibleForTest}");
        if (input is null)
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        input.Text = "Grüße aus Köln – 5 € für Maß und Straße. Ein längerer Satz, der in der Box umbricht.";
        await RenderFrameAsync();
        Log($"textbox: typing and layout {sw.Elapsed.TotalMilliseconds:F1} ms, model boxes {Session.Model.GetAnnotations(Session.Model[0]).Items.OfType<TextBoxAnnotation>().Count()} (not stored while editing)");
        // Steady state: one character per keystroke, each one re-laid out and redrawn (overlay only, no tile).
        var max = 0.0;
        var total = 0.0;
        for (var i = 0; i < 20; i++)
        {
            sw.Restart();
            input.Text += i % 5 == 4 ? " " : "x";
            max = Math.Max(max, sw.Elapsed.TotalMilliseconds);
            total += sw.Elapsed.TotalMilliseconds;
            await RenderFrameAsync();
        }

        input.Text = input.Text[..^20];
        Log($"textbox: per keystroke avg {total / 20:F2} ms, max {max:F2} ms (layout, paths, overlay)");
        input.Text += " ő";
        Log($"textbox: unsupported character -> text ends with '{input.Text[^3..]}', status \"{_window.StatusForTest}\"");
        await RenderFrameAsync();
        Capture("90-textbox-editing");

        Canvas.CommitTextBoxEdit();
        await WaitIdleAsync();
        var box = BoxOn(0);
        Log($"textbox: committed \"{box?.Text[..20]}…\", rect {box?.Rect}, size {box?.FontSize}, color {box?.Color}, lines {box?.Layout.Lines.Count}, undo \"{Session.Model.UndoDescription}\"");
        Capture("91-textbox-committed");
        if (box is null)
        {
            return;
        }

        // An empty new box is dropped without an undo step.
        var undoBefore = Session.Model.UndoDescription;
        Canvas.CreateTextBoxForTest(Canvas.PageToViewPoint(0, new PointD(100, 500)), Canvas.PageToViewPoint(0, new PointD(100, 500)));
        Canvas.CommitTextBoxEdit();
        Log($"textbox: empty box dropped: boxes {Session.Model.GetAnnotations(Session.Model[0]).Items.OfType<TextBoxAnnotation>().Count()}, undo unchanged {undoBefore == Session.Model.UndoDescription}");

        // Select mode: select, move, resize with the bottom-right grip.
        Canvas.Tools.Set(ToolMode.Select);
        await RenderFrameAsync();
        var center = Canvas.PageToViewPoint(0, box.Rect.Center);
        ClickForTest(center);
        Log($"textbox: selected {Canvas.SelectedAnnotation?.Id == box.Id}, format area visible {_window.TextBoxFormatVisibleForTest}");
        Capture("92-textbox-selected");
        Canvas.DragTextBoxForTest(center, new Point(center.X + 60, center.Y + 120));
        var moved = BoxOn(0)!;
        Log($"textbox: moved {box.Rect} -> {moved.Rect}, undo \"{Session.Model.UndoDescription}\"");
        var grip = Canvas.PageToViewPoint(0, new PointD(moved.Rect.Right, moved.Rect.Bottom));
        Canvas.DragTextBoxForTest(grip, new Point(grip.X - 80, grip.Y - 30));
        var resized = BoxOn(0)!;
        Log($"textbox: resized -> {resized.Rect}, lines {resized.Layout.Lines.Count}, text kept {resized.Text == moved.Text}");

        // Format of the selected box: bigger, blue, bold, centered (each one undo step).
        Canvas.ApplyTextBoxFormat(fontSize: 24);
        Canvas.ApplyTextBoxFormat(color: new AnnotationColor(0x1E, 0x88, 0xE5));
        Canvas.ApplyTextBoxFormat(bold: true, alignment: TextBoxAlignment.Center);
        await WaitIdleAsync();
        var formatted = BoxOn(0)!;
        Log($"textbox: format size {formatted.FontSize}, color {formatted.Color}, font {formatted.Font}, alignment {formatted.Alignment}");
        Capture("93-textbox-formatted");
        await PassageFormatScenarioAsync();

        // Undo all text box steps, then redo them.
        var steps = 0;
        while (Session.Model.CanUndo && BoxOn(0) is not null && steps < 20)
        {
            Session.Model.Undo();
            steps++;
        }

        Log($"textbox: undo {steps} steps -> boxes {Session.Model.GetAnnotations(Session.Model[0]).Items.OfType<TextBoxAnnotation>().Count()}, dirty {Session.Model.IsDirty}");
        while (Session.Model.CanRedo)
        {
            Session.Model.Redo();
        }

        Log($"textbox: redo -> {BoxOn(0)?.FontSize} pt, {BoxOn(0)?.Rect}");

        // A box on a page the user rotated: upright on screen while drawing and afterwards.
        Thumbnails.Selection.Set(Canvas.PageCount, FormSecondPage, 1);
        MainWindow.RotateRightCommand.Execute(null, Canvas);
        Canvas.GoToPage(1);
        await WaitIdleAsync();
        Canvas.Tools.Set(ToolMode.TextBox);
        var start = Canvas.PageToViewPoint(1, new PointD(100, 300));
        var rotatedInput = Canvas.CreateTextBoxForTest(start, new Point(start.X + 250, start.Y + 80));
        if (rotatedInput is not null)
        {
            rotatedInput.Text = "Auf der gedrehten Seite aufrecht";
            await RenderFrameAsync();
            Capture("94-textbox-rotated-editing");
            Canvas.CommitTextBoxEdit();
        }

        Canvas.Tools.Set(ToolMode.Select);
        await WaitIdleAsync();
        Log($"textbox: rotated page box rotation {BoxOn(1)?.Rotation} (page rotation {Session.Model[1].Rotation})");
        Capture("95-textbox-rotated");
    }
}
