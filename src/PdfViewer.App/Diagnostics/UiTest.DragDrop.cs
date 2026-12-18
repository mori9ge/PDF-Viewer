using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Viewing;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Drag and drop in the sidebar through the drop-target logic with real data objects (the OLE mouse loop itself
/// cannot be scripted): internal move with marker, no-op on the own position, no export file for internal drags,
/// drag preview window.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] SinglePage = { 0 };
    private static readonly int[] ThreePages = { 0, 1, 2 };

    private async Task DragDropScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(0.5);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        var model = Session.Model;
        Thumbnails.SetVerticalOffset(0);
        Thumbnails.Selection.Click(0);
        Thumbnails.Selection.ToggleClick(2);
        var fileCreations = 0;
        var data = new PageDragData(Session.Token, Thumbnails.Selection.SelectedPages.ToList(), () =>
        {
            fileCreations++;
            return null;
        });

        // Own position (between page 1 and 2 = slot 1, inside the selection's span) is not a no-op for 1 and 3,
        // but slot 0 with pages {0} only would be: check both.
        var single = new PageDragData(Session.Token, SinglePage, null);
        var noOp = Thumbnails.EvaluateDrop(single, Thumbnails.InsertionViewY(0) + 2);
        Thumbnails.EvaluateDrop(data, Thumbnails.InsertionViewY(2) + 4); // visible marker between page 2 and 3
        await RenderFrameAsync();
        CaptureWindow("60-drop-marker");
        var y = Thumbnails.InsertionViewY(5) - 4; // just above the boundary to slot 5: lower half of page 5
        var effect = Thumbnails.EvaluateDrop(data, y);
        var result = Thumbnails.CompleteDrop(data);
        await RenderFrameAsync();
        Log($"internal drop: no-op effect {noOp}, over slot 5 effect {effect}, drop {result}, order {string.Join(",", model.Pages.Take(6).Select(p => p.SourcePageIndex + 1))}, selected {string.Join(",", Thumbnails.Selection.SelectedPages.Select(p => p + 1))}, export files created {fileCreations} (requests {data.FileRequests})");

        // Drag preview with three stacked thumbnails and a count.
        var preview = new DragPreviewWindow(ThreePages.Select(p => ThumbnailFor(p)).ToList(), 7);
        preview.Show();
        await RenderFrameAsync();
        CaptureElement(preview.Content as FrameworkElement, "61-drag-preview");
        preview.Close();
        model.Undo();
        await WaitIdleAsync();
        await ExternalDropScenarioAsync();
    }

    /// <summary>Files from Explorer onto the sidebar: PDF and image inserted at the marker, unsupported ignored.</summary>
    private async Task ExternalDropScenarioAsync()
    {
        var model = Session.Model;
        var dir = Path.Combine(_outDir, "drop");
        Directory.CreateDirectory(dir);
        var png = Path.Combine(dir, "foto.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(300, 200, 96, 96, PixelFormats.Bgr32, null, Enumerable.Repeat((byte)90, 300 * 200 * 4).ToArray(), 300 * 4)));
        using (var s = File.Create(png))
        {
            encoder.Save(s);
        }

        var txt = Path.Combine(dir, "notiz.txt");
        File.WriteAllText(txt, "kein PDF");
        var pdf = Path.Combine(dir, "anhang.pdf");
        File.Copy(_secondPdfForDrop ?? _firstPdf!, pdf, overwrite: true);
        var countBefore = model.Count;
        var data = new DataObject(DataFormats.FileDrop, new[] { txt, png, pdf });

        var effect = Thumbnails.EvaluateDrop(data, Thumbnails.InsertionViewY(1) + 3);
        var result = Thumbnails.CompleteDrop(data);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (model.Count == countBefore && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        CaptureWindow("62-external-drop");
        Log($"external drop: effect {effect}, drop {result}, pages {countBefore} -> {model.Count}, page 2 source {Session.Sources.Get(model[1].SourceId).DisplayName}, status \"{_window.StatusForTest}\"");
        model.Undo();
        await ContextMenuScenarioAsync(dir);
    }

    /// <summary>Context menu of the sidebar (screenshot) and "extract pages" into a new file.</summary>
    private async Task ContextMenuScenarioAsync(string dir)
    {
        Thumbnails.Selection.Click(1);
        Thumbnails.Selection.ToggleClick(3);
        var menu = Thumbnails.ContextMenu!;
        menu.PlacementTarget = Thumbnails;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
        menu.HorizontalOffset = 40;
        menu.VerticalOffset = 120;
        menu.IsOpen = true;
        await RenderFrameAsync();
        await Task.Delay(200);
        CaptureElement(menu, "63-context-menu");
        var enabled = menu.Items.OfType<System.Windows.Controls.MenuItem>().Select(i => $"{i.Header}={(i.IsEnabled ? "an" : "aus")}");
        Log($"context menu: {string.Join(", ", enabled)}");
        menu.IsOpen = false;

        var target = Path.Combine(dir, "auszug.pdf");
        var pages = Thumbnails.Selection.SelectedPages.Select(i => Session.Model.Pages[i]).ToList();
        await _window.ExtractToAsync(Session, pages, target);
        using var check = Pdfium.PdfiumDocument.Open(target);
        Log($"extract pages 2,4: file has {check.PageCount} pages, first line \"{check.GetPageText(0, CancellationToken.None).Text.Split('\r')[0]}\", document still {Session.Model.Count} pages");
    }

    private BitmapSource? ThumbnailFor(int page)
    {
        foreach (var key in Session.ThumbnailCache.GetKeysByRecency())
        {
            if (key.Page == Session.PageAt(page) && Session.ThumbnailCache.TryPeek(key, out var bmp))
            {
                return bmp;
            }
        }

        return null;
    }

    private void CaptureElement(FrameworkElement? element, string name)
    {
        if (element is null || element.ActualWidth <= 0)
        {
            return;
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight) + 12, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(_outDir, name + ".png"));
        encoder.Save(stream);
        Log($"captured {name}");
    }
}
