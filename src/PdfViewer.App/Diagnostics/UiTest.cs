using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Scripted UI run: <c>PdfViewer.exe --uitest file.pdf outDir</c>. Opens the main window off-screen,
/// drives the canvas like a user would (jump, zoom, fast scrolling, selection), captures screenshots of
/// the canvas and writes timings to uitest.txt. Used to verify rendering, fallback and overlays.
/// </summary>
internal sealed partial class UiTest
{
    private readonly MainWindow _window;
    private readonly string _outDir;
    private readonly StringBuilder _report = new();
    private string? _firstPdf;
    private string? _secondPdfForDrop;

    private UiTest(MainWindow window, string outDir)
    {
        _window = window;
        _outDir = outDir;
    }

    private PdfCanvas Canvas => _window.Canvas;

    /// <summary>Documents open in the process: in PDF workers and, for pages made from images, here.</summary>
    private static int OpenDocuments => Pdfium.PdfiumDocument.LiveCount + Pdfium.Sandbox.SandboxedDocument.LiveCount;

    private DocumentSession Session => Canvas.Session ?? throw new InvalidOperationException("no document");

    public static async Task<int> RunAsync(string pdfPath, string outDir, string? secondPdf)
    {
        Directory.CreateDirectory(outDir);

        // Always the same look, whatever mode Windows is in (in memory only, never written).
        Settings.SettingsService.Current.Appearance = PdfViewer.Core.Theming.AppearanceMode.Light;
        Theme.ThemeService.Refresh();
        var window = new MainWindow
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = 0,
            Width = 1000,
            Height = 900,
            ShowActivated = false,
        };
        window.PersistSettings = false;
        Tabs.TabDragOperation.KeepWindowsOnScreen = false; // windows carrying a dragged tab stay off-screen like the test window
        window.Show();
        window.ShowSidebar(true);
        var test = new UiTest(window, outDir);
        try
        {
            await test.RunScenariosAsync(pdfPath, secondPdf);
            return 0;
        }
#pragma warning disable CA1031 // Headless test: every failure goes into the report.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            test.Log("FAILED: " + ex);
            return 1;
        }
        finally
        {
            File.WriteAllText(Path.Combine(outDir, "uitest.txt"), test._report.ToString());
            window.Close();
        }
    }

    private async Task RunScenariosAsync(string pdfPath, string? secondPdf)
    {
        _firstPdf = pdfPath;
        _secondPdfForDrop = secondPdf;

        // Optional filter for quick runs while developing: PDFVIEWER_UITEST_ONLY=scroll,rotation,highlighter,pen,annotations,rotatedink
        if (Environment.GetEnvironmentVariable("PDFVIEWER_UITEST_ONLY") is { Length: > 0 } only)
        {
            await RunOnlyAsync(only.Split(',', StringSplitOptions.TrimEntries));
            return;
        }

        var sw = Stopwatch.StartNew();
        await _window.OpenFileForTestAsync(pdfPath);
        await WaitIdleAsync();
        Log($"open+settle: {sw.ElapsedMilliseconds} ms, pages {Canvas.PageCount}, first tile after {Session.Perf.TimeToFirstTile?.TotalMilliseconds:F0} ms");
        Capture("01-open");

        // Jump far: the first frame must show placeholders/previews, never stale or white pages.
        Canvas.GoToPage(Canvas.PageCount / 2);
        await RenderFrameAsync();
        Capture("02-jump-immediate");
        await WaitIdleAsync();
        Capture("03-jump-settled");

        // Zoom between render levels (130 % uses 150 % tiles): immediate frame is scaled, then sharp.
        Canvas.SetZoom(1.3);
        await RenderFrameAsync();
        Capture("04-zoom130-immediate");
        await WaitIdleAsync();
        Capture("05-zoom130-settled");

        // Fast scrolling like a spinning wheel: one step per 16 ms; measure UI time per frame.
        Session.Perf.ResetMaxFrame();
        var gen2Before = GC.CollectionCount(2);
        var canceledBefore = Session.Scheduler.CanceledCount;
        sw.Restart();
        for (var i = 0; i < 300; i++)
        {
            Canvas.SetVerticalOffset(Canvas.VerticalOffset + 400);
            await Task.Delay(16);
        }

        var scrollMs = sw.ElapsedMilliseconds;
        await WaitIdleAsync();
        Log($"fast scroll: 300 frames in {scrollMs} ms, max OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms, canceled jobs {Session.Scheduler.CanceledCount - canceledBefore}, gen2 GCs {GC.CollectionCount(2) - gen2Before}, GC mode {System.Runtime.GCSettings.LatencyMode}");
        Log($"cache: {Session.Tiles.Count} tiles, {Session.Tiles.CurrentBytes / 1048576.0:F1} MB of {Session.Tiles.MaxBytes / 1048576.0:F0} MB, hit rate {Session.Tiles.HitRate:P1}, avg tile {Session.Perf.AverageTileRenderMilliseconds:F1} ms, rendered {Session.Perf.TilesRendered}");
        Capture("06-after-fast-scroll");

        Canvas.ShowDebugOverlay = true;
        await RenderFrameAsync();
        Capture("07-debug-overlay");
        Canvas.ShowDebugOverlay = false;

        // 400 %: many large tiles per screen, so fast scrolling outruns rendering and must cancel.
        Canvas.SetZoom(4.0);
        await WaitIdleAsync();
        Session.Perf.ResetMaxFrame();
        canceledBefore = Session.Scheduler.CanceledCount;
        var renderedBefore = Session.Perf.TilesRendered;
        for (var i = 0; i < 150; i++)
        {
            Canvas.SetVerticalOffset(Canvas.VerticalOffset + 600);
            await Task.Delay(16);
        }

        await WaitIdleAsync();
        Log($"fast scroll at 400 %: max OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms, rendered {Session.Perf.TilesRendered - renderedBefore}, canceled {Session.Scheduler.CanceledCount - canceledBefore}, cache {Session.Tiles.CurrentBytes / 1048576.0:F0} MB");
        Capture("08-zoom400-after-scroll");
        Canvas.SetZoom(1.0);

        await RunExtraScenariosAsync(secondPdf);

        // Open/close repeatedly: memory must not grow (all sessions and native handles released).
        var before = MeasureMemory();
        for (var i = 0; i < 10; i++)
        {
            await _window.OpenFileForTestAsync(pdfPath);
            await WaitIdleAsync();
        }

        var after = MeasureMemory();
        Log($"memory after 10x open: managed {before.Managed:F1} -> {after.Managed:F1} MB, private {before.Private:F1} -> {after.Private:F1} MB");
    }

    private partial Task RunExtraScenariosAsync(string? secondPdf);

    private static (double Managed, double Private) MeasureMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var p = Process.GetCurrentProcess();
        return (GC.GetTotalMemory(true) / 1048576.0, p.PrivateMemorySize64 / 1048576.0);
    }

    private void Log(string line)
    {
        _report.AppendLine(line);
        AppLog.Info(LogCategory.General, "uitest: " + line);
    }

    private async Task WaitIdleAsync()
    {
        await Task.Delay(80);
        var idleRounds = 0;
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (idleRounds < 3 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(30);
            var s = Canvas.Session;
            idleRounds = s is null || (s.Scheduler.PendingCount == 0 && s.Scheduler.RunningCount == 0) ? idleRounds + 1 : 0;
        }

        await RenderFrameAsync();
    }

    private static async Task RenderFrameAsync() =>
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);

    private void Capture(string name)
    {
        var dpi = VisualTreeHelper.GetDpi(Canvas);
        var w = (int)Math.Ceiling(Canvas.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(Canvas.ActualHeight * dpi.DpiScaleY);
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var bitmap = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(Canvas);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(_outDir, name + ".png"));
        encoder.Save(stream);
        Log(string.Create(CultureInfo.InvariantCulture, $"captured {name} (zoom {Canvas.Zoom:P0}, page {Canvas.CurrentPage + 1}, dpi {dpi.DpiScaleX}, actual {Canvas.ActualWidth:F0}x{Canvas.ActualHeight:F0}, viewport {Canvas.ViewportWidth:F0}x{Canvas.ViewportHeight:F0}, extent {Canvas.ExtentWidth:F0}, hOffset {Canvas.HorizontalOffset:F0}, layout width {Canvas.Layout.TotalWidth:F0})"));
    }
}
