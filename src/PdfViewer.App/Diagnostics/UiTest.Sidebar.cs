using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Viewing;

namespace PdfViewer.App.Diagnostics;

/// <summary>Sidebar scenarios: thumbnails, fast scrolling, navigation, sync with the main view, selection.</summary>
internal sealed partial class UiTest
{
    private ThumbnailPanel Thumbnails => _window.Thumbnails;

    private async Task SidebarScenariosAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(1.0);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();
        CaptureWindow("30-sidebar-open");

        // Click on a thumbnail far down: the main view shows that page with its top edge at the viewport top.
        Thumbnails.ScrollIntoView(120);
        await RenderFrameAsync();
        Thumbnails.ActivatePage(120);
        await WaitIdleAsync();
        var pageTop = Canvas.Layout.GetPageRect(120).Top;
        Log($"sidebar click page 121: main current page {Canvas.CurrentPage + 1}, offset {Canvas.VerticalOffset:F0} = page top {pageTop:F0}");

        // Main view scrolls: the sidebar follows (highlight + scroll), the main view is not moved back.
        Canvas.GoToPage(300);
        await RenderFrameAsync();
        var mainOffset = Canvas.VerticalOffset;
        await WaitThumbnailsIdleAsync();
        Log($"main view to page 301: sidebar current {Thumbnails.CurrentPage + 1}, visible {IsCellVisible(300)}, main offset unchanged {Math.Abs(Canvas.VerticalOffset - mainOffset) < 0.5}");
        CaptureWindow("31-sidebar-follows");

        // Fast scrolling through the sidebar: placeholders first, no blocking, cache within its budget.
        Thumbnails.ResetMaxFrame();
        Session.Perf.ResetMaxFrame();
        var canceledBefore = Session.ThumbnailScheduler.CanceledCount;
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 300; i++)
        {
            Thumbnails.SetVerticalOffset(i * 250);
            await Task.Delay(16);
        }

        var scrollMs = sw.ElapsedMilliseconds;
        CaptureWindow("32-sidebar-fast-scroll-immediate");
        await WaitThumbnailsIdleAsync();
        CaptureWindow("33-sidebar-fast-scroll-settled");
        Log($"sidebar fast scroll: 300 frames in {scrollMs} ms, max sidebar OnRender {Thumbnails.MaxFrameMilliseconds:F2} ms, max main OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms, canceled thumbnail jobs {Session.ThumbnailScheduler.CanceledCount - canceledBefore}");
        Log($"thumbnail cache: {Session.ThumbnailCache.Count} thumbnails, {Session.ThumbnailCache.CurrentBytes / 1048576.0:F1} of {Session.ThumbnailCache.MaxBytes / 1048576.0:F0} MB");

        // Main view tiles have priority: scroll the main view while thumbnails are wanted.
        Thumbnails.SetVerticalOffset(0);
        Canvas.GoToPage(50);
        await WaitIdleAsync();
        await WaitThumbnailsIdleAsync();

        // Selection: click, Ctrl+click, Shift+click, select all.
        Thumbnails.Selection.Click(1);
        Thumbnails.Selection.ToggleClick(3);
        Thumbnails.Selection.RangeClick(5, add: true);
        await RenderFrameAsync();
        Log($"sidebar selection: {string.Join(",", Thumbnails.Selection.SelectedPages.Select(p => p + 1))}");
        CaptureWindow("34-sidebar-selection");

        // Size steps: small and large.
        Thumbnails.SizeStep = 0;
        await WaitThumbnailsIdleAsync();
        CaptureWindow("35-sidebar-small");
        Thumbnails.SizeStep = 2;
        await WaitThumbnailsIdleAsync();
        CaptureWindow("36-sidebar-large");
        Thumbnails.SizeStep = 1;
        Thumbnails.Selection.Reset(Thumbnails.PageCount);
    }

    private bool IsCellVisible(int page)
    {
        var cell = Thumbnails.Layout.GetCellRect(page);
        return cell.Top >= Thumbnails.VerticalOffset - 0.5 && cell.Bottom <= Thumbnails.VerticalOffset + Thumbnails.ViewportHeight + 0.5;
    }

    private async Task WaitThumbnailsIdleAsync()
    {
        await Task.Delay(120);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        var idleRounds = 0;
        while (idleRounds < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(30);
            var s = Canvas.Session;
            idleRounds = s is null || (s.ThumbnailScheduler.PendingCount == 0 && s.Scheduler.PendingCount == 0) ? idleRounds + 1 : 0;
        }

        await RenderFrameAsync();
    }

    private void CaptureWindow(string name)
    {
        if (_window.Content is not FrameworkElement root)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(root);
        var w = (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY);
        var bitmap = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(_outDir, name + ".png"));
        encoder.Save(stream);
        Log($"captured {name} (window)");
    }
}
