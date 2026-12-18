using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using PdfViewer.Core.Settings;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// L5: the table of contents in the sidebar (needs <c>samples/toc.pdf</c>): switching in Menü → „Anzeige“, clicking
/// entries (page, position, GoTo action), an entry without valid target, Enter on a selected entry, back with Alt+←,
/// thumbnails not rendered meanwhile, fallback to thumbnails for a document without outline while the choice is kept.
/// </summary>
internal sealed partial class UiTest
{
    private async Task TocScenarioAsync()
    {
        var toc = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "toc.pdf");
        if (!File.Exists(toc))
        {
            Log("toc: samples/toc.pdf missing (run New-SamplePdfs.ps1)");
            return;
        }

        var settings = Settings.SettingsService.Current;
        var before = settings.SidebarView;
        settings.SidebarView = SidebarView.Thumbnails;
        try
        {
            await _window.OpenFileForTestAsync(toc);
            await Session.GetOutlineAsync();
            await WaitIdleAsync();
            var canShow = MainWindow.ShowOutlineCommand.CanExecute(null, _window);
            MainWindow.ShowOutlineCommand.Execute(null, _window);
            await RenderFrameAsync();
            var items = _window.OutlineItemsForTest;
            Log($"toc: menu entry enabled {canShow}, outline shown {_window.OutlineShownForTest}, thumbnails hidden {_window.ThumbnailsHiddenForTest}, setting {settings.SidebarView}, top-level entries {items.Count}: {string.Join(" | ", items.Select(i => i.Title))}");
            Log($"toc: levels {string.Join(", ", items.Select(i => $"{i.Title} ({i.Children.Count} below)"))}, deepest \"{items[0].Children[0].Children[0].Title}\", UTF-16 title \"{items[0].Children[1].Title}\"");
            CaptureWindow("L5-toc");

            // Click entries: page and position, GoTo action, invalid target.
            var details = items[0].Children[0].Children[0];
            var jumped = await _window.ActivateOutlineItemAsync(details);
            await WaitIdleAsync();
            Log($"toc click \"{details.Title}\": jumped {jumped}, page {Canvas.CurrentPage + 1} (expected 2), target near the top {Canvas.VerticalOffset > Canvas.Layout.GetPageRect(1).Top + 100}");
            var goTo = items[1];
            jumped = await _window.ActivateOutlineItemAsync(goTo);
            await WaitIdleAsync();
            Log($"toc click \"{goTo.Title}\" (GoTo action): jumped {jumped}, page {Canvas.CurrentPage + 1} (expected 4)");
            var invalid = items[1].Children[0];
            var pageBefore = Canvas.CurrentPage;
            jumped = await _window.ActivateOutlineItemAsync(invalid);
            Log($"toc click \"{invalid.Title}\": clickable {invalid.HasTarget}, jumped {jumped}, page unchanged {Canvas.CurrentPage == pageBefore}, status \"{_window.StatusForTest}\"");
            Canvas.NavigateBack();
            await WaitIdleAsync();
            Log($"toc Alt+Left: page {Canvas.CurrentPage + 1} (expected 2)");

            // Keyboard: Enter on the selected entry.
            if (_window.SelectOutlineItemForTest(2) is { } selected)
            {
                RaiseKeyOn(selected, Key.Enter);
                await WaitIdleAsync();
                Log($"toc Enter on \"{items[2].Title}\": page {Canvas.CurrentPage + 1} (expected 6)");
            }

            // Thumbnails are not rendered while the outline is shown.
            var thumbnails = Session.ThumbnailCache.Count;
            for (var p = 0; p < Canvas.PageCount; p++)
            {
                Canvas.GoToPage(p);
                await RenderFrameAsync();
            }

            await WaitIdleAsync();
            Log($"toc: thumbnails rendered while the outline is shown {Session.ThumbnailCache.Count - thumbnails}");

            // A document without outline: thumbnails, entry disabled, the choice stays; back to toc.pdf: outline again.
            await _window.OpenFileForTestAsync(_firstPdf!);
            await Session.GetOutlineAsync();
            await WaitIdleAsync();
            Log($"toc other document: outline shown {_window.OutlineShownForTest}, thumbnails hidden {_window.ThumbnailsHiddenForTest}, menu entry enabled {MainWindow.ShowOutlineCommand.CanExecute(null, _window)}, setting {settings.SidebarView}");
            await _window.OpenFileForTestAsync(toc);
            await Session.GetOutlineAsync();
            await WaitIdleAsync();
            Log($"toc reopened: outline shown {_window.OutlineShownForTest}");

            MainWindow.ShowThumbnailsCommand.Execute(null, _window);
            await RenderFrameAsync();
            Log($"toc back to thumbnails: outline shown {_window.OutlineShownForTest}, thumbnails hidden {_window.ThumbnailsHiddenForTest}, setting {settings.SidebarView}");
        }
        finally
        {
            settings.SidebarView = before;
        }
    }
}
