using System.Windows.Input;
using PdfViewer.Core.Documents;

namespace PdfViewer.App.Diagnostics;

/// <summary>Editing scenarios: move, delete, rotate, undo/redo; cached pages must not be rendered again.</summary>
internal sealed partial class UiTest
{
    private static readonly int[] MovedPages = { 0, 2 };
    private static readonly int[] SwappedPage = { 0 };

    private async Task EditingScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(0.5);
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        var model = Session.Model;
        var firstRefs = model.Pages.Take(6).ToArray();

        // Swap two visible (cached) pages: the next frame shows them at their new place, nothing is rendered again.
        var swapTilesBefore = Session.Perf.TilesRendered;
        var swapThumbsBefore = Session.ThumbnailScheduler.CompletedCount;
        var cachedBefore = Session.Tiles.GetKeysByRecency().ToHashSet();
        var renderedAfter = new System.Collections.Concurrent.ConcurrentBag<Core.Rendering.TileKey>();
        void OnTile(Core.Rendering.TileKey key) => renderedAfter.Add(key);
        Session.TileReady += OnTile;
        model.Move(SwappedPage, 2);
        await RenderFrameAsync();
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        Session.TileReady -= OnTile;
        Log($"swap visible pages 1 and 2: tiles rendered {Session.Perf.TilesRendered - swapTilesBefore} (newly needed regions), of them already cached before: {renderedAfter.Count(cachedBefore.Contains)}, thumbnails rendered {Session.ThumbnailScheduler.CompletedCount - swapThumbsBefore}");
        model.Undo();
        await WaitIdleAsync();

        // Move pages 1 and 3 behind page 5: only pages that become visible for the first time are rendered.
        var tilesBefore = Session.Perf.TilesRendered;
        var thumbsBefore = Session.ThumbnailScheduler.CompletedCount;
        model.Move(MovedPages, 5);
        await RenderFrameAsync();
        CaptureWindow("40-moved-immediate");
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        Log($"move pages 1,3 behind 5: order {string.Join(",", model.Pages.Take(6).Select(p => p.SourcePageIndex + 1))}, tiles rendered after move {Session.Perf.TilesRendered - tilesBefore}, thumbnails rendered {Session.ThumbnailScheduler.CompletedCount - thumbsBefore}, title \"{_window.Title}\", selected {string.Join(",", Thumbnails.Selection.SelectedPages.Select(p => p + 1))}");

        // Delete, rotate, undo, redo through the window commands (as the keyboard would).
        Thumbnails.Selection.Click(1);
        Thumbnails.Focus();
        MainWindow.DeletePagesCommand.Execute(null, Thumbnails);
        var afterDelete = model.Count;
        MainWindow.RotateRightCommand.Execute(null, Thumbnails);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        CaptureWindow("41-deleted-rotated");
        Log($"delete + rotate: pages {afterDelete}, rotation of page 2 {model[1].Rotation}, undo \"{model.UndoDescription}\"");

        ApplicationCommands.Undo.Execute(null, Thumbnails);
        ApplicationCommands.Undo.Execute(null, Thumbnails);
        ApplicationCommands.Undo.Execute(null, Thumbnails);
        Log($"3x undo: first pages restored {model.Pages.Take(6).SequenceEqual(firstRefs)}, dirty {model.IsDirty}, title \"{_window.Title}\"");
        ApplicationCommands.Redo.Execute(null, Thumbnails);
        Log($"redo: dirty {model.IsDirty}, title \"{_window.Title}\"");
        model.Undo();
        await WaitIdleAsync();
    }
}
