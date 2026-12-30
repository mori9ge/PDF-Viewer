using System.Globalization;
using System.IO;
using System.Windows;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Highlighter scenarios (E4): marking a selection (command and highlighter mode), the multiply look on screen, selecting
/// and deleting a highlight by click, undo/redo, the color drop-down. Pen, eraser and saving follow in further partials.
/// </summary>
internal sealed partial class UiTest
{
    private async Task HighlighterScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.25);
        Canvas.GoToPage(2);
        await WaitIdleAsync();
        var page = Canvas.CurrentPage;
        var text = await Session.Text.GetAsync(page);
        var model = Session.Model;

        // 1. Select two lines, Ctrl+H (command): one annotation, one quad per line, selection cleared, tiles re-rendered.
        await DragAsync(text, text.Lines[3], 0.0, text.Lines[4], 1.0);
        var selected = await SelectedTextAsync();
        var tilesBefore = Session.Perf.TilesRendered;
        MainWindow.HighlightSelectionCommand.Execute(null, Canvas);
        await WaitAnnotationsAsync(page, 1);
        await RenderFrameAsync();
        CaptureWindow("90-highlight-immediate");
        await WaitIdleAsync();
        var highlight = model.GetAnnotations(model[page]).Highlights.Single();
        Log(string.Create(CultureInfo.InvariantCulture,
            $"highlight: selection \"{Shorten(selected)}\" -> {highlight.Quads.Count} quad(s), color {highlight.Color}, selection empty {Canvas.Selection.IsEmpty}, dirty {model.IsDirty}, tiles rendered {Session.Perf.TilesRendered - tilesBefore}, undo \"{model.UndoDescription}\""));
        Capture("91-highlight-settled");

        // 2. Quads lie exactly on the selected lines (page coordinates, same as the text).
        var deviation = highlight.Quads.Zip(new[] { text.Lines[3], text.Lines[4] }, (q, l) => Math.Abs(q.Bounds.Top - l.Bounds.Top) + Math.Abs(q.Bounds.Bottom - l.Bounds.Bottom)).Max();
        Log(string.Create(CultureInfo.InvariantCulture, $"highlight: max deviation of quad edges from the line bands {deviation:F2} pt"));

        // 3. Click on the highlight (no drag) selects it; Del removes the whole annotation; undo brings it back.
        var center = Canvas.PageToViewPoint(page, highlight.Quads[0].Bounds.Center);
        ClickForTest(center);
        Log($"click on highlight: selected {Canvas.SelectedAnnotation?.Id == highlight.Id}");
        Canvas.DeleteSelectedAnnotation();
        var afterDelete = model.GetAnnotations(model[page]).Count;
        model.Undo();
        Log($"delete selected highlight: annotations {afterDelete}, after undo {model.GetAnnotations(model[page]).Count}, redo available {model.CanRedo}");

        // 4. Highlighter mode: releasing a text drag marks immediately in the active color.
        _window.SetHighlightColorForTest(AnnotationPalette.Highlight[1].Color);
        Canvas.Tools.Set(ToolMode.Highlighter);
        await DragWithToolsAsync(text, text.Lines[7], 0.2, text.Lines[7], 0.8);
        await WaitAnnotationsAsync(page, 2);
        var green = model.GetAnnotations(model[page]).Highlights.LastOrDefault();
        Log($"highlighter mode: annotations {model.GetAnnotations(model[page]).Count}, last color {green?.Color}, mode {Canvas.Tools.Mode}");
        Canvas.Tools.Escape();

        // 5. Change color via the model (as the context menu does), undo it.
        if (green is not null)
        {
            model.SetAnnotationColor(model[page], green.Id, AnnotationPalette.Highlight[3].Color);
            Log($"recolor: {model.GetAnnotations(model[page]).Find(green.Id)?.Color}, undo \"{model.UndoDescription}\"");
        }

        await WaitIdleAsync();
        Capture("92-highlights-two-colors");
        Canvas.SetZoom(4.0);
        Canvas.ScrollIntoViewForTest(page, highlight.Quads[0].Bounds);
        await WaitIdleAsync();
        Capture("93-highlight-400-percent");

        var menu = _window.OpenHighlighterMenuForTest();
        await RenderFrameAsync();
        CaptureElement(menu, "94-highlighter-menu");
        menu.IsOpen = false;

        while (model.CanUndo)
        {
            model.Undo();
        }

        Log($"undo all: annotations {model.GetAnnotations(model[page]).Count}, dirty {model.IsDirty}");
    }

    /// <summary>Runs only the named scenarios (PDFVIEWER_UITEST_ONLY), for quick runs during development.</summary>
    private async Task RunOnlyAsync(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            Log($"--- only: {name}");
            await (name switch
            {
                "scroll" => ScrollSpeedScenarioAsync(),
                "hscroll" => HorizontalScrollScenarioAsync(),
                "search" => SearchPopupScenarioAsync(),
                "searchindex" => SearchIndexScenarioAsync(),
                "rotation" => RotationScenariosAsync(),
                "highlighter" => HighlighterScenariosAsync(),
                "pen" => PenScenariosAsync(),
                "annotations" => AnnotationSaveScenariosAsync(),
                "rotatedink" => RotatedInkScenarioAsync(),
                "forms" => FormDisplayScenarioAsync(),
                "formfill" => FormFillScenarioAsync(),
                "textbox" => TextBoxScenarioAsync(),
                "formsave" => FormSaveScenarioAsync(),
                "print" => PrintDialogScenarioAsync(),
                "tabs" => TabsScenarioAsync(),
                "windows" => WindowsScenarioAsync(),
                "tabdrag" => TabDragScenarioAsync(),
                "windock" => WindowDockScenarioAsync(),
                "links" => LinksScenarioAsync(),
                "searchmark" => SearchMarkScenarioAsync(),
                "inputselect" => InputSelectScenarioAsync(),
                "password" => PasswordScenarioAsync(),
                "privacy" => PrivacyScenarioAsync(),
                "toc" => TocScenarioAsync(),
                "columns" => ColumnsScenarioAsync(),
                "design" => DesignScenarioAsync(),
                "designdark" => DesignScenarioAsync(Path.Combine("design", "dark"), PdfViewer.Core.Theming.AppearanceMode.Dark),
                "theme" => ThemeScenarioAsync(),
                "sidebardrop" => SidebarDropScenarioAsync(),
                "limits" => LimitsScenarioAsync(),
                "worker" => WorkerScenarioAsync(),
                "toolbar" => ToolbarScenarioAsync(),
                "display" => DisplayScenarioAsync(),
                "comments" => CommentScenarioAsync(),
                "archive" => ArchiveScenarioAsync(),
                _ => Task.CompletedTask,
            });
        }
    }

    /// <summary>A click (press + release without movement) through the same path as the mouse handlers.</summary>
    private void ClickForTest(Point p)
    {
        if (!Canvas.ToolPress(p, 1))
        {
            Canvas.HandlePress(p, 1, shift: false);
            Canvas.HandleRelease();
        }

        Canvas.ToolRelease(p);
    }

    /// <summary>A text drag that also runs the tool hooks (highlighter mode acts on release).</summary>
    private async Task DragWithToolsAsync(PageText text, TextLine from, double fromFraction, TextLine to, double toFraction)
    {
        await DragAsync(text, from, fromFraction, to, toFraction);
        Canvas.ToolRelease(PointOn(text, to, toFraction));
    }

    private async Task WaitAnnotationsAsync(int page, int count)
    {
        for (var i = 0; i < 100 && Session.Model.GetAnnotations(Session.Model[page]).Count < count; i++)
        {
            await Task.Delay(20);
        }
    }
}
