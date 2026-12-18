using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Pen and eraser (E5) and saving annotations (E6): strokes clipped at the page edge, a double click leaves one dot,
/// UI time per pointer move, sharp strokes at 300 % and on a rotated page, erasing, selecting and deleting ink, saving
/// and reloading without duplicates, and scrolling through pages with many annotations.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] SecondPage = { 1 };

    private async Task PenScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(3);
        await WaitIdleAsync();
        var model = Session.Model;
        var page = Canvas.CurrentPage;
        var pageRef = model[page];
        var rect = Canvas.Layout.GetPageRect(page);
        Point View(double x, double y) => Canvas.PageToViewPoint(page, new PointD(x, y));

        // 1. A wavy stroke that runs over the bottom edge into the next page: it stays on its page, clipped.
        _window.SetPenForTest(AnnotationPalette.Pen[6].Color, 3, 1);
        Canvas.Tools.Set(ToolMode.Pen);
        var size = Session.Sources.GetPageSize(pageRef);
        var points = Enumerable.Range(0, 120).Select(i => View(80 + (i * 3.5), size.Height - 120 + (i * 1.6) + (12 * Math.Sin(i / 6.0)))).ToList();
        var sw = Stopwatch.StartNew();
        Canvas.DrawStrokeForTest(points);
        var drawMs = sw.Elapsed.TotalMilliseconds;
        var ink = model.GetAnnotations(pageRef).Inks.LastOrDefault();
        var inside = ink?.Strokes.SelectMany(s => s).All(p => p.X >= 0 && p.Y >= 0 && p.X <= size.Width && p.Y <= size.Height) ?? false;
        Log(string.Create(CultureInfo.InvariantCulture,
            $"pen stroke over the page edge: annotations on page {model.GetAnnotations(pageRef).Count}, next page {model.GetAnnotations(model[page + 1]).Count}, strokes {ink?.Strokes.Count}, points {points.Count} -> {ink?.Strokes.Sum(s => s.Count)} after reduction, all inside the page {inside}, max y {ink?.Strokes.SelectMany(s => s).Max(p => p.Y):F1} of {size.Height:F1}, {drawMs / points.Count:F3} ms per pointer move"));

        // 2. Double click without movement: exactly one dot.
        var before = model.GetAnnotations(pageRef).Count;
        var dot = View(300, 200);
        Canvas.ToolPress(dot, 1);
        Canvas.ToolRelease(dot);
        Canvas.ToolPress(dot, 2);
        Canvas.ToolRelease(dot);
        Log($"double click with the pen: {model.GetAnnotations(pageRef).Count - before} annotation(s) added");

        // 3. A long stroke: UI time per pointer move with the live preview (must stay far below 16 ms).
        Session.Perf.ResetMaxFrame();
        var longStroke = Enumerable.Range(0, 600).Select(i => View(60 + (i * 0.75), 300 + (80 * Math.Sin(i / 25.0)))).ToList();
        var maxMove = 0.0;
        Canvas.ToolPress(longStroke[0], 1);
        foreach (var p in longStroke.Skip(1))
        {
            var t = Stopwatch.GetTimestamp();
            Canvas.ToolMove(p);
            maxMove = Math.Max(maxMove, Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }

        await RenderFrameAsync();
        CaptureWindow("95-pen-live-preview");
        Canvas.ToolRelease(longStroke[^1]);
        await RenderFrameAsync();
        Log(string.Create(CultureInfo.InvariantCulture, $"long stroke: 600 moves, max {maxMove:F2} ms per move, max OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms, points kept {model.GetAnnotations(pageRef).Inks.Last().Strokes[0].Count}"));
        Canvas.Tools.Escape();
        await WaitIdleAsync();
        CaptureWindow("96-pen-strokes");

        // 4. Sharp at 300 % and on the rotated page (vector through the page transform).
        Canvas.SetZoom(3.0);
        Canvas.ScrollIntoViewForTest(page, new RectD(60, 220, 300, 160));
        await WaitIdleAsync();
        Capture("97-pen-300-percent");
        Canvas.SetZoom(0.75);
        Thumbnails.Selection.Set(Canvas.PageCount, new[] { page }, page);
        MainWindow.RotateRightCommand.Execute(null, Canvas);
        Canvas.GoToPage(page);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        CaptureWindow("98-pen-rotated-page");
        model.Undo();

        // 5. Select mode: a click on a stroke on blank paper selects it, Del removes it, undo restores.
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(page);
        await WaitIdleAsync();
        var target = model.GetAnnotations(pageRef).Inks.Last();
        var onStroke = Canvas.PageToViewPoint(page, target.Strokes[0][target.Strokes[0].Count / 2]);
        ClickForTest(onStroke);
        var wasSelected = Canvas.SelectedAnnotation?.Id == target.Id;
        Canvas.DeleteSelectedAnnotation();
        var gone = model.GetAnnotations(pageRef).Find(target.Id) is null;
        model.Undo();
        Log($"select stroke by click: {wasSelected}, Del removed it: {gone}, undo restored: {model.GetAnnotations(pageRef).Find(target.Id) is not null}");

        // 6. Eraser: a drag over two strokes removes both (whole annotations), undo brings them back one by one.
        Canvas.Tools.Set(ToolMode.Eraser);
        var countBefore = model.GetAnnotations(pageRef).Inks.Count();
        var sweep = Enumerable.Range(0, 60).Select(i => View(120 + (i * 4), 100 + (i * 6))).ToList();
        Canvas.ToolPress(sweep[0], 1);
        foreach (var p in sweep.Skip(1))
        {
            Canvas.ToolMove(p);
        }

        Canvas.ToolRelease(sweep[^1]);
        var afterErase = model.GetAnnotations(pageRef).Inks.Count();
        var firstStroke = Canvas.PageToViewPoint(page, ink!.Strokes[0][ink.Strokes[0].Count / 2]);
        Canvas.ToolPress(firstStroke, 1);
        Canvas.ToolRelease(firstStroke);
        var afterClick = model.GetAnnotations(pageRef).Inks.Count();
        Log($"eraser: inks {countBefore} -> {afterErase} after a sweep -> {afterClick} after a click, undo \"{model.UndoDescription}\"");
        Canvas.Tools.Escape();
        while (model.CanUndo && model.GetAnnotations(pageRef).Inks.Count() < countBefore)
        {
            model.Undo();
        }

        Log($"after undo: inks {model.GetAnnotations(pageRef).Inks.Count()}, mode {Canvas.Tools.Mode}, cursor manipulation enabled {Canvas.IsManipulationEnabled}");

        var popup = _window.OpenPenPopupForTest();
        await RenderFrameAsync();
        CaptureElement(popup, "99-pen-popup");
        _window.ClosePenPopupForTest();
        while (model.CanUndo)
        {
            model.Undo();
        }
    }

    private async Task AnnotationSaveScenariosAsync()
    {
        // A copy of the document with highlight, ink and a rotated page: save, reopen, compare.
        var copy = Path.Combine(_outDir, "annotations.pdf");
        File.Copy(_firstPdf!, copy, overwrite: true);
        await _window.OpenFileForTestAsync(copy);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(1);
        await WaitIdleAsync();
        var model = Session.Model;
        var text = await Session.Text.GetAsync(1);
        await DragAsync(text, text.Lines[2], 0, text.Lines[3], 1);
        await Canvas.HighlightSelectionAsync(AnnotationPalette.Highlight[2].Color);
        Canvas.Tools.Set(ToolMode.Pen);
        Canvas.DrawStrokeForTest(Enumerable.Range(0, 40).Select(i => Canvas.PageToViewPoint(1, new PointD(100 + (i * 5), 500 + (i * 2)))).ToList());
        Canvas.Tools.Escape();
        model.Rotate(SecondPage, 90);
        var expected = model.GetAnnotations(model[1]);
        var highlightLine = text.GetText(text.Lines[2].Start, text.Lines[2].End);

        var saved = await _window.SaveAsync(saveAs: false);
        await WaitIdleAsync();
        var afterSave = Session.Model.GetAnnotations(Session.Model[1]);
        Log($"save with annotations: {saved}, dirty {Session.Model.IsDirty}, annotations on the page after reload {afterSave.Highlights.Count()} highlight(s) + {afterSave.Inks.Count()} ink, colors {string.Join(",", afterSave.Items.Select(a => a.Color))}");

        // Reopen from disk, save again unchanged, check the file for duplicates.
        await _window.OpenFileForTestAsync(copy);
        await WaitIdleAsync();
        await _window.SaveAsync(saveAs: false);
        using (var doc = PdfiumDocument.Open(copy))
        {
            var raw = doc.InspectFileAnnotations(1);
            var savedText = doc.GetPageText(1, CancellationToken.None);
            var quad = doc.GetImportedAnnotations(1).Highlights.FirstOrDefault()?.Quads[0].Bounds;
            var line = quad is { } q ? savedText.Lines.FirstOrDefault(l => l.Bounds.Inflate(1, 1).Contains(q.Center)) : null;
            Log($"saved twice: rotation {doc.GetPageRotation(1)}, highlight annotations {raw.Count(a => a.Subtype == 9)}, ink annotations {raw.Count(a => a.Subtype == 15)}, highlight still on \"{(line is null ? "?" : Shorten(savedText.GetText(line.Start, line.End)))}\" (expected \"{Shorten(highlightLine)}\"), expected {expected.Count} annotation(s)");
        }

        // Many annotations: 40 strokes on each of 30 pages, then fast scrolling (UI time per frame).
        var items = new List<(Core.Documents.PageRef, Annotation)>();
        for (var p = 0; p < 30; p++)
        {
            for (var s = 0; s < 40; s++)
            {
                var pts = Enumerable.Range(0, 30).Select(i => new PointD(40 + (i * 15), 60 + (s * 18) + (6 * Math.Sin(i / 3.0)))).ToArray();
                items.Add((Session.Model[p], new InkAnnotation(AnnotationIds.Next(), AnnotationPalette.Pen[s % 9].Color, 1.5, new[] { (IReadOnlyList<PointD>)pts })));
            }
        }

        Session.Model.AddAnnotations(items);
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        Session.Perf.ResetMaxFrame();
        for (var i = 0; i < 120; i++)
        {
            Canvas.SetVerticalOffset(Canvas.VerticalOffset + 250);
            await Task.Delay(16);
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"fast scroll over 30 pages with 40 strokes each: max OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms"));
        CaptureWindow("9a-many-strokes");
        Session.Model.Undo();
    }
}
