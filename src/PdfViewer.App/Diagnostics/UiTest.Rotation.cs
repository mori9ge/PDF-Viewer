using System.Globalization;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Rotating pages (E2): the current page stays anchored, the first frame shows the old tiles rotated (no placeholder),
/// texts are not loaded again, a selection is cleared, and selecting on the rotated page works.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] FirstAndThirdPage = { 0, 2 };

    private async Task RotationScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(4);
        Canvas.SetVerticalOffset(Canvas.VerticalOffset + 150);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();

        var page = Canvas.CurrentPage;
        var text = await Session.Text.GetAsync(page);
        await DragAsync(text, text.Lines[2], 0.0, text.Lines[4], 0.5);
        var uprightSelection = await SelectedTextAsync();
        var hadSelection = !Canvas.Selection.IsEmpty;
        var anchorBefore = AnchorRatio(page);
        var textLoads = Session.TextCache.LoadCount;
        var tilesBefore = Session.Perf.TilesRendered;

        // No sidebar selection: the command rotates the page shown in the main view.
        Thumbnails.Selection.Reset(Canvas.PageCount);
        MainWindow.RotateRightCommand.Execute(null, Canvas);
        await RenderFrameAsync();
        CaptureWindow("80-rotated-immediate");
        Log(string.Create(CultureInfo.InvariantCulture,
            $"rotate current page: page {page + 1} -> current {Canvas.CurrentPage + 1}, rotation {Session.Model[page].Rotation}, anchor in page {anchorBefore:P1} -> {AnchorRatio(page):P1}, selection before {hadSelection} after {!Canvas.Selection.IsEmpty}, tiles rendered before first frame {Session.Perf.TilesRendered - tilesBefore}"));
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        CaptureWindow("81-rotated-settled");
        Log($"rotate current page: text loads {Session.TextCache.LoadCount - textLoads} (text cache stays valid), tiles rendered {Session.Perf.TilesRendered - tilesBefore}");

        // Selecting on the rotated page: page coordinates go through the central transform.
        var rotated = await Session.Text.GetAsync(page);

        // Bring both drag points into view first: a point outside the canvas starts the autoscroll, and the result would
        // depend on its timing (on the landscape page the lines lie at the top right).
        var from = PointOn(rotated, rotated.Lines[2], 0.0);
        var to = PointOn(rotated, rotated.Lines[4], 0.5);
        Canvas.SetHorizontalOffset(Canvas.HorizontalOffset + Math.Max(from.X, to.X) - (Canvas.ActualWidth / 2));
        Canvas.SetVerticalOffset(Canvas.VerticalOffset + Math.Min(from.Y, to.Y) - (Canvas.ActualHeight / 3));
        await WaitIdleAsync();
        await DragAsync(rotated, rotated.Lines[2], 0.0, rotated.Lines[4], 0.5);
        var rotatedSelection = await SelectedTextAsync();
        Log($"rotated page selection: \"{Shorten(rotatedSelection)}\", same as the same drag before rotating: {rotatedSelection == uprightSelection} (before: \"{Shorten(uprightSelection)}\")");
        Capture("82-rotated-page-selection");

        // Toolbar drop-down and the other rotations through the commands.
        var menu = _window.OpenRotateMenuForTest();
        await RenderFrameAsync();
        CaptureElement(menu, "83-rotate-menu");
        Log($"rotate menu: {string.Join(" | ", menu.Items.OfType<System.Windows.Controls.MenuItem>().Select(i => $"{i.Header} ({i.InputGestureText}, enabled {i.IsEnabled})"))}");
        menu.IsOpen = false;

        Thumbnails.Selection.Set(Canvas.PageCount, FirstAndThirdPage, 2);
        MainWindow.Rotate180Command.Execute(null, Canvas);
        MainWindow.RotateAllLeftCommand.Execute(null, Canvas);
        var model = Session.Model;
        Log($"rotate 180 (pages 1, 3) + all left: rotations {string.Join(",", model.Pages.Take(6).Select(p => p.Rotation))}, selected {string.Join(",", Thumbnails.Selection.SelectedPages.Select(p => p + 1))}, undo \"{model.UndoDescription}\"");
        await WaitIdleAsync();
        CaptureWindow("84-rotated-mixed");
        while (model.CanUndo)
        {
            model.Undo();
        }

        Log($"undo all rotations: dirty {model.IsDirty}, rotations {string.Join(",", model.Pages.Take(6).Select(p => p.Rotation))}");
    }

    /// <summary>Where the point at one third of the viewport lies within <paramref name="page"/> (0 = top, 1 = bottom).</summary>
    private double AnchorRatio(int page)
    {
        var rect = Canvas.Layout.GetPageRect(page);
        return (Canvas.VerticalOffset + (Canvas.ViewportHeight / 3) - rect.Top) / rect.Height;
    }
}
