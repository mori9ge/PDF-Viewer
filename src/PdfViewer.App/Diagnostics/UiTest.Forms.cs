using System.IO;
using PdfViewer.Core.Forms;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Form scenarios on <c>samples/form.pdf</c> (New-SamplePdfs.ps1): fields drawn in the tiles, hint bar, field
/// highlight on and off (only the tiles of form pages are requested again).
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] FormSecondPage = { 1 };

    private string? FormSample(string name)
    {
        var path = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, name);
        if (!File.Exists(path))
        {
            Log($"forms: {name} missing (run samples/New-SamplePdfs.ps1), scenario skipped");
            return null;
        }

        return path;
    }

    private async Task<FormModel?> OpenFormAsync(string name)
    {
        if (FormSample(name) is not { } path)
        {
            return null;
        }

        await _window.OpenFileForTestAsync(path);
        Canvas.SetZoom(1.0);
        for (var i = 0; i < 200 && Session.FormOf(Session.Model[0].SourceId) is null; i++)
        {
            await Task.Delay(20);
        }

        await WaitIdleAsync();
        return Session.FormOf(Session.Model[0].SourceId);
    }

    private async Task FormDisplayScenarioAsync()
    {
        if (await OpenFormAsync("form.pdf") is not { } model)
        {
            return;
        }

        var banner = _window.FormBannerForTest;
        Log($"forms: {model.Fields.Count} fields, kind {model.Kind}, banner visible {banner.Visible} \"{banner.Text}\"");
        Capture("80-form-open");

        var rendered = Session.Perf.TilesRendered;
        Session.HighlightFormFields = false;
        await WaitIdleAsync();
        Log($"forms: highlight off re-rendered {Session.Perf.TilesRendered - rendered} tiles");
        Capture("81-form-no-highlight");
        Session.HighlightFormFields = true;
        await WaitIdleAsync();

        Canvas.GoToPage(1);
        await WaitIdleAsync();
        Capture("82-form-rotated-page");
    }

    private static FormWidget WidgetOf(FormModel model, string name, int control = 0) =>
        model.Find(name)!.Widgets.First(w => w.ControlIndex == control);

    private string ValueOf(FormModel model, string name) =>
        Session.Model.FormValues.ValueOf(model.SourceId, model.Find(name)!) is { } v ? (v.Selected.Count > 0 ? $"[{string.Join(",", v.Selected)}]" : $"'{v.Text}'") : "?";

    private async Task FormFillScenarioAsync()
    {
        if (await OpenFormAsync("form.pdf") is not { } model)
        {
            return;
        }

        Canvas.GoToPage(0);
        await WaitIdleAsync();

        // Click into the text field: an editor opens on the field, typing does not commit yet.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(0, WidgetOf(model, "name")));
        await RenderFrameAsync();
        var editor = Canvas.FormEditorForTest as System.Windows.Controls.TextBox;
        Log($"forms: click on 'name' -> editor {editor?.GetType().Name ?? "none"} in {sw.ElapsedMilliseconds} ms, size {editor?.Width:F0}x{editor?.Height:F0}, font {editor?.FontSize:F1}");
        if (editor is not null)
        {
            editor.Text = "Grüße ß € Müller";
            await RenderFrameAsync();
            Capture("83-form-editing");
            Log($"forms: while typing value {ValueOf(model, "name")}, dirty {Session.Model.IsDirty}");
        }

        // Tab commits and moves on (multi-line field next).
        Canvas.MoveFormFocus(forward: true);
        await WaitIdleAsync();
        Log($"forms: after Tab value {ValueOf(model, "name")}, focus {Canvas.FormFocus.Target?.Field.Name}, undo \"{Session.Model.UndoDescription}\", dirty {Session.Model.IsDirty}");
        if (Canvas.FormEditorForTest is System.Windows.Controls.TextBox notes)
        {
            notes.Text = "Erste Zeile\r\nZweite Zeile mit äöü";
        }

        // Esc drops pending input.
        Canvas.MoveFormFocus(forward: true); // commits notes, focus to zip
        if (Canvas.FormEditorForTest is System.Windows.Controls.TextBox zip)
        {
            zip.Text = "1234567";
            Log($"forms: comb field takes {zip.Text.Length} characters ('{zip.Text}')");
            Canvas.EndFormFocus(commit: false);
        }

        Log($"forms: Esc in zip -> value {ValueOf(model, "zip")}, notes {ValueOf(model, "notes").Replace("\n", "\\n", StringComparison.Ordinal)}");

        // Checkbox and radio buttons: click toggles, radios are exclusive, NoToggleToOff keeps "color" on.
        ClickWidget(model, "agree");
        ClickWidget(model, "color", 1);
        ClickWidget(model, "color", 2);
        ClickWidget(model, "color", 2);
        ClickWidget(model, "size", 0);
        ClickWidget(model, "size", 0);
        await WaitIdleAsync();
        Log($"forms: agree {ValueOf(model, "agree")}, color {ValueOf(model, "color")} (NoToggleToOff), size {ValueOf(model, "size")} (toggled off again)");

        // Read-only field: no focus, no editor.
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(0, WidgetOf(model, "fixed")));
        Log($"forms: click on read-only field -> focus {Canvas.FormFocus.Target?.Field.Name ?? "none"}, editor {Canvas.FormEditorForTest?.GetType().Name ?? "none"}");

        // Combo box: choosing an option is a confirmed value.
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(0, WidgetOf(model, "country")));
        await RenderFrameAsync();
        if (Canvas.FormEditorForTest is System.Windows.Controls.ComboBox combo)
        {
            combo.IsDropDownOpen = true;
            await RenderFrameAsync();
            Capture("84-form-combo-open");
            combo.SelectedIndex = 1;
            combo.IsDropDownOpen = false;
        }

        Log($"forms: country {ValueOf(model, "country")}");

        // List box with two selected options, committed when leaving.
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(0, WidgetOf(model, "langs")));
        await RenderFrameAsync();
        if (Canvas.FormEditorForTest is System.Windows.Controls.ListBox list)
        {
            list.SelectedItems.Add(list.Items[0]);
            list.SelectedItems.Add(list.Items[2]);
        }

        Canvas.EndFormFocus(commit: true);
        await WaitIdleAsync();
        Log($"forms: langs {ValueOf(model, "langs")}");
        Capture("85-form-filled");

        // Undo/redo through the central stack.
        var steps = 0;
        while (Session.Model.CanUndo && steps < 20)
        {
            Session.Model.Undo();
            steps++;
        }

        await WaitIdleAsync();
        Log($"forms: undo {steps} steps -> name {ValueOf(model, "name")}, agree {ValueOf(model, "agree")}, dirty {Session.Model.IsDirty}");
        Capture("86-form-undone");
        while (Session.Model.CanRedo)
        {
            Session.Model.Redo();
        }

        await WaitIdleAsync();
        Log($"forms: redo -> name {ValueOf(model, "name")}, color {ValueOf(model, "color")}");

        // Editor on the rotated page, and with an additional user rotation.
        Canvas.GoToPage(1);
        await WaitIdleAsync();
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(1, WidgetOf(model, "rotated")));
        if (Canvas.FormEditorForTest is System.Windows.Controls.TextBox rotatedEditor)
        {
            rotatedEditor.Text = "Gedreht äöü";
        }

        await RenderFrameAsync();
        Capture("87-form-rotated-editing");
        Canvas.EndFormFocus(commit: true);
        Thumbnails.Selection.Set(Canvas.PageCount, FormSecondPage, 1);
        MainWindow.RotateRightCommand.Execute(null, Canvas);
        await WaitIdleAsync();
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(1, WidgetOf(model, "rotated")));
        await RenderFrameAsync();
        Capture("88-form-user-rotated-editing");
        Canvas.EndFormFocus(commit: false);
        Log($"forms: rotated {ValueOf(model, "rotated")}");

        // Reset form: one undo step back to the defaults.
        Canvas.ResetForms();
        await WaitIdleAsync();
        Log($"forms: reset -> name {ValueOf(model, "name")}, country {ValueOf(model, "country")}, fixed {ValueOf(model, "fixed")}, undo \"{Session.Model.UndoDescription}\"");

        // Tab over the page break in the two-page form.
        if (await OpenFormAsync("form-two-pages.pdf") is { } two)
        {
            Canvas.GoToPage(0);
            await WaitIdleAsync();
            var visited = new List<string>();
            for (var i = 0; i < 5; i++)
            {
                Canvas.MoveFormFocus(forward: true);
                visited.Add($"{Canvas.FormFocus.Target?.Field.Name}@{Canvas.FormFocus.Target?.DisplayPage + 1}");
            }

            await WaitIdleAsync();
            Log($"forms: Tab order {string.Join(" > ", visited)}, current page {Canvas.CurrentPage + 1}");
            Capture("89-form-tab-page2");
            Canvas.EndFormFocus(commit: false);
            _ = two;
        }
    }

    /// <summary>G5: fill and save (the form stays fillable), reopen, delete a page with fields and save (flattened).</summary>
    private async Task FormSaveScenarioAsync()
    {
        if (FormSample("form.pdf") is not { } sample)
        {
            return;
        }

        var copy = System.IO.Path.Combine(_outDir, "form-saved.pdf");
        System.IO.File.Copy(sample, copy, overwrite: true);
        await _window.OpenFileForTestAsync(copy);
        await Session.WhenFormModelsLoadedAsync();
        await WaitIdleAsync();
        var model = Session.FormOf(Session.Model[0].SourceId)!;
        ClickWidget(model, "agree");
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(0, WidgetOf(model, "name")));
        await RenderFrameAsync();
        if (Canvas.FormEditorForTest is System.Windows.Controls.TextBox name)
        {
            name.Text = "Gespeichert ß €";
        }

        Canvas.EndFormFocus(commit: true);
        var saved = await _window.SaveAsync(saveAs: false);
        await WaitIdleAsync();
        Log($"formsave: saved {saved}, status \"{_window.StatusForTest}\", dirty {Session.Model.IsDirty}");
        await Session.WhenFormModelsLoadedAsync();
        var reread = Session.FormOf(Session.Model[0].SourceId);
        Log($"formsave: after save kind {reread?.Kind}, name '{reread?.Find("name")?.FileValue.Text}', agree {reread?.Find("agree")?.FileValue.CheckedControl}");
        Capture("96-form-saved");

        // Deleting the second page (it has a field) cannot keep the form: it is flattened.
        Session.Model.Delete(FormSecondPage);
        saved = await _window.SaveAsync(saveAs: false);
        await WaitIdleAsync();
        Log($"formsave: after deleting a form page saved {saved}, status \"{_window.StatusForTest}\", kind now {Session.Sources.Get(Session.Model[0].SourceId).Document.FormKind}");
        Capture("97-form-flattened");
    }

    private void ClickWidget(FormModel model, string name, int control = 0)
    {
        Canvas.FormPressForTest(Canvas.WidgetCenterForTest(0, WidgetOf(model, name, control)));
    }
}
