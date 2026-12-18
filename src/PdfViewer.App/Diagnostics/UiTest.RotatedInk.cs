using System.Diagnostics;
using System.Globalization;
using System.IO;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Regression scenario for a reported hang: rotate a page, draw on it, save; then open the saved file again and show that
/// page through the sidebar. Logs memory and scheduler activity once per second; every step must settle.
/// </summary>
internal sealed partial class UiTest
{
    private async Task RotatedInkScenarioAsync()
    {
        var files = new[] { _firstPdf!, Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "watermark-scan.pdf") };
        foreach (var file in files.Where(File.Exists))
        {
            var copy = Path.Combine(_outDir, "rotated-ink-" + Path.GetFileName(file));
            File.Copy(file, copy, overwrite: true);
            await _window.OpenFileForTestAsync(copy);
            Canvas.SetZoom(1.0);
            await WaitIdleAsync();
            var page = 0;

            // Rotate first, then draw and highlight on the rotated page.
            Thumbnails.Selection.Set(Canvas.PageCount, new[] { page }, page);
            MainWindow.RotateRightCommand.Execute(null, Canvas);
            Canvas.GoToPage(page);
            await WaitIdleAsync();
            Canvas.Tools.Set(ToolMode.Pen);
            Canvas.DrawStrokeForTest(Enumerable.Range(0, 80).Select(i => Canvas.PageToViewPoint(page, new PointD(100 + (i * 4), 200 + (30 * Math.Sin(i / 8.0))))).ToList());
            Canvas.Tools.Escape();
            var text = await Session.Text.GetAsync(page);
            if (text.Lines.Count > 3)
            {
                await DragAsync(text, text.Lines[2], 0, text.Lines[3], 1);
                await Canvas.HighlightSelectionAsync(AnnotationPalette.DefaultHighlight);
            }

            // A page with ink only (no highlight): all its tiles are carried over when saving.
            var inkOnly = Math.Min(1, Canvas.PageCount - 1);
            if (inkOnly != page)
            {
                Canvas.GoToPage(inkOnly);
                await WaitIdleAsync();
                Canvas.Tools.Set(ToolMode.Pen);
                Canvas.DrawStrokeForTest(Enumerable.Range(0, 80).Select(i => Canvas.PageToViewPoint(inkOnly, new PointD(100 + (i * 4), 300 + (30 * Math.Sin(i / 8.0))))).ToList());
                Canvas.Tools.Escape();
                await WaitIdleAsync();
            }

            var before = Session.Model.GetAnnotations(Session.Model[page]);
            var tilesBefore = Session.Perf.TilesRendered;
            var save = _window.SaveAsync(saveAs: false);
            var saved = await WatchAsync($"save {Path.GetFileName(file)}", save, 30);

            // Right after saving (before anything is rendered again) the annotations must still be shown.
            var shownRightAfter = Session.Model.GetAnnotations(Session.Model[page]).Count;
            var inkOnlyRightAfter = Session.Model.GetAnnotations(Session.Model[inkOnly]).Count;
            var tilesAfterSave = Session.Perf.TilesRendered;
            await WatchAsync($"after save {Path.GetFileName(file)}", WaitIdleAsync(), 30);
            var after = Session.Model.GetAnnotations(Session.Model[page]);
            Log($"rotated ink {Path.GetFileName(file)}: saved {saved}, annotations before {before.Count} ({before.Highlights.Count()} highlight), shown right after save {shownRightAfter}, ink-only page right after save {inkOnlyRightAfter}, after idle {after.Count}, tiles rendered after save {Session.Perf.TilesRendered - tilesAfterSave} (session counter restarted: {tilesAfterSave < tilesBefore})");
            CaptureWindow("9b-after-save-" + Path.GetFileNameWithoutExtension(file));

            // Saving the unchanged file three more times: stroke sizes must not grow.
            var points = new List<int>();
            for (var i = 0; i < 3; i++)
            {
                await _window.SaveAsync(saveAs: false);
                points.Add(Session.Model.GetAnnotations(Session.Model[page]).Inks.Sum(k => k.Strokes.Sum(s => s.Count)));
            }

            Log($"rotated ink {Path.GetFileName(file)}: ink points after 3 more saves {string.Join(" -> ", points)}, file {new FileInfo(copy).Length / 1024} KB");

            // Open the saved file again and show the page through the sidebar.
            await _window.OpenFileForTestAsync(copy);
            Canvas.GoToPage(Math.Min(3, Canvas.PageCount - 1));
            await WaitIdleAsync();
            Thumbnails.ActivatePage(page);
            await WatchAsync($"reopen {Path.GetFileName(file)}", WaitIdleAsync(), 30);
            var reopened = Session.Model.GetAnnotations(Session.Model[page]);
            Log($"reopened {Path.GetFileName(file)}: rotation in file {Session.Model[page].Rotation}, annotations {reopened.Count}");
            CaptureWindow("9c-reopened-" + Path.GetFileNameWithoutExtension(file));
        }
    }

    /// <summary>Awaits <paramref name="task"/> while logging memory and render activity every second (at most <paramref name="seconds"/>).</summary>
    private async Task<T> WatchAsync<T>(string name, Task<T> task, int seconds)
    {
        await WatchAsync(name, (Task)task, seconds);
        return task.IsCompleted ? await task : default!;
    }

    private async Task WatchAsync(string name, Task task, int seconds)
    {
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < seconds && !task.IsCompleted; i++)
        {
            await task.WaitAsync(TimeSpan.FromSeconds(1))
                .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            using var p = Process.GetCurrentProcess();
            var s = Canvas.Session;
            Log(string.Create(CultureInfo.InvariantCulture,
                $"  {name} t={sw.Elapsed.TotalSeconds:F0}s private {p.PrivateMemorySize64 / 1048576.0:F0} MB, managed {GC.GetTotalMemory(false) / 1048576.0:F0} MB, tiles pending {s?.Scheduler.PendingCount} running {s?.Scheduler.RunningCount} rendered {s?.Perf.TilesRendered} failed {s?.FailedTileCount}, thumbs {s?.ThumbnailScheduler.CompletedCount}, texts {s?.TextCache.LoadCount}"));
        }

        Log($"  {name}: {(task.IsCompleted ? "done" : "NOT DONE")} after {sw.Elapsed.TotalSeconds:F1} s");
    }
}
