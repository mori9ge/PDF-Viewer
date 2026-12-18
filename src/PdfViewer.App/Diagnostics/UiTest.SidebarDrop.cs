using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core.Settings;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// O1: files from Explorer onto the window through WPF's real OLE drop target (<see cref="OleDropSimulator"/>): hit
/// test, AllowDrop, routing and the effect reported to Explorer are those of a real drag. Images and PDFs onto the
/// thumbnails, the sidebar header and the table of contents (switch after 400 ms), mixed lists, no document, the
/// main view; the drop log (<see cref="DropDiagnostics"/>) goes into the report.
/// </summary>
internal sealed partial class UiTest
{
    private async Task SidebarDropScenarioAsync()
    {
        var dir = Path.Combine(_outDir, "sidebardrop");
        Directory.CreateDirectory(dir);
        var png = WriteTestImage(Path.Combine(dir, "Bild1.PNG"), new PngBitmapEncoder());
        var jpg = WriteTestImage(Path.Combine(dir, "Bild2.jpg"), new JpegBitmapEncoder());
        var txt = Path.Combine(dir, "notiz.txt");
        File.WriteAllText(txt, "kein PDF");
        var settings = Settings.SettingsService.Current;
        var viewBefore = settings.SidebarView;
        var images = new[] { png, jpg };
        DropDiagnostics.Enabled = true;
        DropDiagnostics.Sink = line => Log("  drop log: " + line);
        try
        {
            // No document: the sidebar refuses, the main view opens the images as a new document.
            _window.DiscardAllTabsForTest();
            await RenderFrameAsync();
            var empty = await SimulateDropAsync("sidebar without document", Thumbnails, images, waitForChange: false);
            DropDiagnostics.Enabled = false;
            await SimulateDropAsync("main view without document", _window.Canvas, images);
            DropDiagnostics.Enabled = true;
            Log($"O1 no document: sidebar effect {empty.Drop} (expected None), images opened as {_window.TabCountForTest} tab(s) with {Session.Model.Count} pages");

            settings.SidebarView = SidebarView.Thumbnails;
            await _window.OpenFileForTestAsync(_firstPdf!);
            await WaitIdleAsync();
            await SimulateDropAsync("thumbnails", Thumbnails, images, undo: true);
            await SimulateDropAsync("sidebar header", _window.SidebarHeaderForTest, images, undo: true);
            DropDiagnostics.Enabled = false;
            await SimulateDropAsync("thumbnails, mixed with a text file", Thumbnails, new[] { txt, jpg, png }, undo: true);
            await SimulateDropAsync("main view, images", _window.Canvas, images);
            _window.DiscardAllTabsForTest();
            DropDiagnostics.Enabled = true;

            var toc = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "toc.pdf");
            if (File.Exists(toc))
            {
                // Table of contents: drop at once (before the switch) and hover first (switch after 400 ms).
                await ShowTocAsync(toc);
                await SimulateDropAsync("table of contents, dropped at once", _window.OutlineTreeForTest, images, undo: true);
                Log($"O1 toc drop at once: thumbnails shown afterwards {!_window.ThumbnailsHiddenForTest}, setting {settings.SidebarView}");

                await ShowTocAsync(toc);
                var tree = _window.OutlineTreeForTest;
                var sim = new OleDropSimulator(_window);
                var point = tree.PointToScreen(new Point(tree.ActualWidth / 2, 60));
                var data = new DataObject(DataFormats.FileDrop, images);
                var hover = sim.Enter(data, point);
                var pending = _window.OutlineSwitchPendingForTest;
                await Task.Delay(MainWindow.OutlineSwitchDelay + TimeSpan.FromMilliseconds(150));
                sim.Over(point);
                await RenderFrameAsync();
                var switched = !_window.ThumbnailsHiddenForTest;
                var over = sim.Over(point);
                var before = Session.Model.Count;
                var drop = sim.Drop(data, point);
                await WaitForPagesAsync(before);
                Log($"O1 toc hover: effect {hover}, switch pending {pending}, switched after 400 ms {switched}, then over {over}, drop {drop}, pages {before} -> {Session.Model.Count}, setting {settings.SidebarView}");
                CaptureWindow("O1-toc-hover-switched");
                Session.Model.Undo();
            }
        }
        finally
        {
            DropDiagnostics.Sink = null;
            DropDiagnostics.Enabled = false;
            settings.SidebarView = viewBefore;
            Settings.SettingsService.NotifyChanged();
        }
    }

    private async Task ShowTocAsync(string toc)
    {
        await _window.OpenFileForTestAsync(toc);
        await Session.GetOutlineAsync();
        await WaitIdleAsync();
        _window.SetSidebarView(SidebarView.Outline);
        await RenderFrameAsync();
    }

    /// <summary>A short real drag (enter, over, drop) onto the middle of <paramref name="element"/>, then waits for the result.</summary>
    private async Task<(DragDropEffects Over, DragDropEffects Drop)> SimulateDropAsync(string area, FrameworkElement element, string[] files, bool undo = false, bool waitForChange = true)
    {
        var before = _window.HasSessionForTest ? Session.Model.Count : 0;
        var tabsBefore = _window.TabCountForTest;
        var screen = element.PointToScreen(new Point(element.ActualWidth / 2, Math.Min(40, element.ActualHeight / 2)));
        var hit = _window.InputHitTest(_window.PointFromScreen(screen)) as DependencyObject;
        var data = new DataObject(DataFormats.FileDrop, files);
        var result = new OleDropSimulator(_window).DragAndDrop(data, screen);
        if (waitForChange)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while ((_window.HasSessionForTest ? Session.Model.Count : 0) == before && _window.TabCountForTest == tabsBefore && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }

            await WaitIdleAsync();
        }

        var after = _window.HasSessionForTest ? Session.Model.Count : 0;
        Log($"sidebar drop onto {area}: hit {hit?.GetType().Name}, over {result.Over}, drop {result.Drop}, pages {before} -> {after}, tabs {tabsBefore} -> {_window.TabCountForTest}, status \"{_window.StatusForTest}\"");
        if (undo && _window.HasSessionForTest && after > before && _window.TabCountForTest == tabsBefore)
        {
            Session.Model.Undo();
        }

        return result;
    }

    private async Task WaitForPagesAsync(int before)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (Session.Model.Count == before && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        await WaitIdleAsync();
    }

    private static string WriteTestImage(string path, BitmapEncoder encoder)
    {
        var pixels = Enumerable.Repeat((byte)140, 320 * 240 * 4).ToArray();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(320, 240, 96, 96, PixelFormats.Bgr32, null, pixels, 320 * 4)));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
