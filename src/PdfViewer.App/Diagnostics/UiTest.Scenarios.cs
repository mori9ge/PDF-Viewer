using System.Diagnostics;
using System.Windows;
using PdfViewer.Core;
using PdfViewer.Core.Selection;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Diagnostics;

internal sealed partial class UiTest
{
    /// <summary>Selection scenarios on the main document, then rotated/cropped pages of a second one.</summary>
    private partial async Task RunExtraScenariosAsync(string? secondPdf)
    {
        await ScrollSpeedScenarioAsync();
        await HorizontalScrollScenarioAsync();
        await SelectionScenariosAsync();
        await ZoomKeyboardDpiScenariosAsync();
        await SearchScenarioAsync();
        await SearchPopupScenarioAsync();
        await SearchIndexScenarioAsync();
        await SearchMarkScenarioAsync();
        await InputSelectScenarioAsync();
        await SidebarScenariosAsync();
        await EditingScenariosAsync();
        await RotationScenariosAsync();
        await HighlighterScenariosAsync();
        await PenScenariosAsync();
        await AnnotationSaveScenariosAsync();
        await RotatedInkScenarioAsync();
        await FormDisplayScenarioAsync();
        await FormFillScenarioAsync();
        await TextBoxScenarioAsync();
        await DisplayScenarioAsync();
        await CommentScenarioAsync();
        await ArchiveScenarioAsync();
        await FormSaveScenarioAsync();
        await PrintDialogScenarioAsync();
        await LinksScenarioAsync();
        await PasswordScenarioAsync();
        await PrivacyScenarioAsync();
        await TocScenarioAsync();
        await ColumnsScenarioAsync();
        await DesignScenarioAsync();
        await DesignScenarioAsync(System.IO.Path.Combine("design", "dark"), PdfViewer.Core.Theming.AppearanceMode.Dark);
        await ThemeScenarioAsync();
        await SavingScenariosAsync(secondPdf);
        await DragDropScenariosAsync();
        await SidebarDropScenarioAsync();
        await LimitsScenarioAsync();
        await WorkerScenarioAsync();
        await ToolbarScenarioAsync();
        await LifecycleScenarioAsync(secondPdf);
        await TabsScenarioAsync();
        await TabDragScenarioAsync();
        await WindowDockScenarioAsync();
        await WindowsScenarioAsync();

        if (secondPdf is null)
        {
            return;
        }

        await _window.OpenFileForTestAsync(secondPdf);
        Canvas.SetZoom(0.5);
        await WaitIdleAsync();
        Capture("10-second-document");

        // Rotated page (90°): drag over three lines; the highlight must lie exactly on the vertical text.
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(1);
        await WaitIdleAsync();
        var rotated = await Session.Text.GetAsync(1);
        await DragAsync(rotated, rotated.Lines[2], 0.0, rotated.Lines[4], 0.5);
        Log($"rotated page selection: \"{Shorten(await SelectedTextAsync())}\"");
        Capture("20-rotated-selection");

        // Rotated and cropped page (index 5).
        Canvas.GoToPage(5);
        await WaitIdleAsync();
        var cropped = await Session.Text.GetAsync(5);
        await DragAsync(cropped, cropped.Lines[3], 0.1, cropped.Lines[5], 0.9);
        Log($"cropped+rotated selection: \"{Shorten(await SelectedTextAsync())}\"");
        Capture("21-cropped-rotated-selection");
    }

    private async Task SelectionScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        var page0 = await Session.Text.GetAsync(0);
        await RenderFrameAsync();

        // Drag from line 3 (start) to the middle of line 6.
        Session.Perf.Restart();
        await DragAsync(page0, page0.Lines[2], 0.0, page0.Lines[5], 0.5);
        Log($"drag selection: {Session.Perf.HitTests} hit tests, avg {Session.Perf.AverageHitTestMicroseconds:F2} µs, last {Session.Perf.LastHitTestMicroseconds:F2} µs");
        Log($"drag text: \"{Shorten(await SelectedTextAsync())}\"");
        Capture("11-selection-drag");

        // Zoom with an active selection: the overlay scales without recomputing text geometry.
        Canvas.SetZoom(1.75);
        await WaitIdleAsync();
        Capture("12-selection-zoom175");
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(0);
        await WaitIdleAsync();

        // Double click (word) and triple click (line).
        var wordPoint = PointOn(page0, page0.Lines[7], 0.3);
        Canvas.HandlePress(wordPoint, 2, shift: false);
        Canvas.HandleRelease();
        Log($"double click word: \"{await SelectedTextAsync()}\"");
        Canvas.HandlePress(wordPoint, 3, shift: false);
        Canvas.HandleRelease();
        Log($"triple click line: \"{await SelectedTextAsync()}\"");
        await RenderFrameAsync();
        Capture("13-triple-click");

        // Click into empty space clears the selection.
        Canvas.HandlePress(new Point(5, 5), 1, shift: false);
        Canvas.HandleRelease();
        Log($"click into empty space clears: {Canvas.Selection.IsEmpty}");

        // Cross-page drag with autoscroll: press on page 1, hold the pointer below the window.
        var start = PointOn(page0, page0.Lines[^3], 0.2);
        Canvas.HandlePress(start, 1, shift: false);
        var offsetBefore = Canvas.VerticalOffset;
        for (var i = 0; i < 90; i++)
        {
            Canvas.HandleMove(new Point(start.X, Canvas.ActualHeight + 40));
            await Task.Delay(16);
        }

        Canvas.HandleRelease();
        await WaitIdleAsync();
        var range = Canvas.Selection.Range;
        Log($"autoscroll: offset {offsetBefore:F0} -> {Canvas.VerticalOffset:F0}, selection pages {range?.Start.Page + 1}..{range?.End.Page + 1}");
        var crossText = await SelectedTextAsync();
        Log($"cross-page text: {crossText.Length} chars, contains page 2 header: {crossText.Contains("Seite 2 - Testdokument", StringComparison.Ordinal)}");
        Capture("14-autoscroll-cross-page");

        // Shift+click extends the existing selection backwards to page 1.
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        Canvas.HandlePress(PointOn(page0, page0.Lines[1], 0.0), 1, shift: true);
        Canvas.HandleRelease();
        Log($"shift+click: selection now starts on page {Canvas.Selection.Range?.Start.Page + 1}");

        // Ctrl+A on the whole document: text is built in the background.
        Canvas.SelectAll();
        var sw = Stopwatch.StartNew();
        var all = await SelectionText.BuildAsync(Canvas.Selection, Session.Text.GetAsync);
        Log($"select all: {all.Length:N0} chars in {sw.ElapsedMilliseconds} ms, avg text load {Session.Text.AverageLoadMilliseconds:F1} ms/page");
        await RenderFrameAsync();
        Capture("15-select-all");
        Canvas.Selection.Clear();
    }

    private async Task ZoomKeyboardDpiScenariosAsync()
    {
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        var page0 = await Session.Text.GetAsync(0);
        await DragAsync(page0, page0.Lines[4], 0.2, page0.Lines[6], 0.6);

        // Ctrl+wheel (three notches) around a point inside the selection: that point stays put, the first
        // frame shows scaled tiles with the selection already at the new zoom, then sharp tiles follow.
        var anchor = PointOn(page0, page0.Lines[5], 0.5);
        var pageBefore = Canvas.Layout.ToPagePoint(0, new PointD(anchor.X + Canvas.HorizontalOffset - Math.Max(0, (Canvas.ViewportWidth - Canvas.Layout.TotalWidth) / 2), anchor.Y + Canvas.VerticalOffset));
        Canvas.ZoomAt(Math.Pow(1.1, 3), anchor);
        await RenderFrameAsync();
        var anchorAfter = Canvas.PageToViewPoint(0, pageBefore);
        Log($"wheel zoom to {Canvas.Zoom:P0}: anchor moved by ({anchorAfter.X - anchor.X:F2}, {anchorAfter.Y - anchor.Y:F2}) DIP");
        Capture("16-wheelzoom-immediate");
        await WaitIdleAsync();
        Capture("17-wheelzoom-settled");

        // Monitor change to 150 % DPI: tiles are re-rendered for the new DPI, selection stays aligned.
        var realDpi = Canvas.DpiScale;
        Canvas.ApplyDpi(1.5);
        await WaitIdleAsync();
        Log($"dpi 1.5: tile size {new PdfViewer.Core.Layout.TileGrid(150, 1.5).TilePixelSize} px, cache {Session.Tiles.Count} tiles");
        Capture("18-dpi150-selection");
        Canvas.ApplyDpi(realDpi);
        await WaitIdleAsync();

        // Keyboard paths (what the ScrollViewer calls for PgDn/End/Home).
        Canvas.SetZoom(1.0);
        Canvas.PageDown();
        var afterPageDown = Canvas.VerticalOffset;
        Canvas.SetVerticalOffset(double.PositiveInfinity); // End
        var lastPage = Canvas.CurrentPage + 1;
        Canvas.SetVerticalOffset(double.NegativeInfinity); // Home
        Log($"keyboard: PgDn -> offset {afterPageDown:F0}, End -> page {lastPage}, Home -> page {Canvas.CurrentPage + 1}");
        Canvas.Selection.Clear();
    }

    private async Task SearchScenarioAsync()
    {
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(10);
        await WaitIdleAsync();
        var sw = Stopwatch.StartNew();
        await _window.SearchForTestAsync("Seite 42 - Testdokument");
        Log($"search phrase: {Canvas.SearchHitCount} hit(s) in {sw.ElapsedMilliseconds} ms, current page {Canvas.CurrentPage + 1}, counter \"{_window.SearchCounterForTest}\"");
        await WaitIdleAsync();
        Capture("19-search-phrase");

        sw.Restart();
        await _window.SearchForTestAsync("silben");
        Log($"search 'silben': {Canvas.SearchHitCount} hits in {sw.ElapsedMilliseconds} ms, current hit {Canvas.CurrentSearchHit + 1} on page {Canvas.CurrentPage + 1}");
        _window.SearchForTest.Next();
        _window.SearchForTest.Next();
        _window.SearchForTest.Previous();
        Log($"after F3, F3, Shift+F3: current hit {Canvas.CurrentSearchHit + 1}, counter \"{_window.SearchCounterForTest}\"");
        await WaitIdleAsync();
        Capture("19b-search-word");
        _window.CloseSearchForTest();
    }

    private Point PointOn(PageText text, TextLine line, double fraction)
    {
        var b = line.Bounds;
        var pagePoint = new PointD(b.Left + (b.Width * fraction) + 0.5, b.Top + (b.Height / 2));
        if (text.Orientation is TextOrientation.Rotated90 or TextOrientation.Rotated270)
        {
            // Vertical text: the reading direction runs along Y.
            var t = text.Orientation == TextOrientation.Rotated90 ? fraction : 1 - fraction;
            pagePoint = new PointD(b.Left + (b.Width / 2), b.Top + (b.Height * t) + 0.5);
        }

        return Canvas.PageToViewPoint(text.PageIndex, pagePoint);
    }

    private async Task DragAsync(PageText text, TextLine from, double fromFraction, TextLine to, double toFraction)
    {
        var a = PointOn(text, from, fromFraction);
        var b = PointOn(text, to, toFraction);
        Canvas.HandlePress(a, 1, shift: false);
        for (var i = 1; i <= 20; i++)
        {
            Canvas.HandleMove(new Point(a.X + ((b.X - a.X) * i / 20), a.Y + ((b.Y - a.Y) * i / 20)));
            await Task.Delay(5);
        }

        Canvas.HandleRelease();
        await RenderFrameAsync();
    }

    private Task<string> SelectedTextAsync() => SelectionText.BuildAsync(Canvas.Selection, Session.Text.GetAsync);

    private static string Shorten(string s)
    {
        s = s.Replace("\r\n", " ⏎ ", StringComparison.Ordinal);
        return s.Length <= 160 ? s : s[..160] + " …";
    }
}
