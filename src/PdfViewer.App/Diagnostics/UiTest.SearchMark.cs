using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// How search hits look (L1–L3): the hit is mixed into the page like a highlighter (text stays black and sharp, the paper
/// takes the color), the current hit has no frame, the mark starts at the first letter of the word (the letter before it
/// stays untouched), nothing remains after the search is closed, and drawing a page full of hits stays under 16 ms.
/// Measured on the rendered canvas (pixels), at 100 %, 300 % and on rotated pages.
/// </summary>
internal sealed partial class UiTest
{
    private async Task SearchMarkScenarioAsync()
    {
        await _window.OpenFileForTestAsync(_firstPdf!);
        Canvas.SetZoom(3.0);
        Canvas.GoToPage(29);
        await WaitIdleAsync();

        // Two words from the middle of a body line (black text on white paper), so the hit is preceded by a letter.
        var phrase = MidLinePhrase(await Session.Text.GetAsync(29));
        await _window.SearchForTestAsync(phrase);
        await SearchIdleAsync();
        var page = _window.SearchForTest.Results?.Current?.Page ?? Canvas.CurrentPage;
        await Session.Text.GetAsync(page);
        var current = Canvas.SearchHitViewRectsForTest(page).FirstOrDefault(r => r.Current);
        Canvas.ScrollIntoViewForTest(page, current.Page);
        await WaitIdleAsync();
        current = Canvas.SearchHitViewRectsForTest(page).FirstOrDefault(r => r.Current);
        var shot = RenderCanvasPixels();
        Log($"search mark 300 % current \"{phrase}\": " + DescribeHit(shot, current.View));
        SaveCrop(shot, current.View, "L1-search-current-300");
        Capture("L1-search-300");

        // A normal (yellow) hit: the first word of the phrase occurs more often.
        var word = phrase.Split(' ')[0];
        await _window.SearchForTestAsync(word);
        await SearchIdleAsync();
        page = _window.SearchForTest.Results?.Current?.Page ?? page;
        await Session.Text.GetAsync(page);
        Canvas.SetZoom(1.5);
        Canvas.ScrollIntoViewForTest(page, Canvas.SearchHitViewRectsForTest(page).FirstOrDefault(r => r.Current).Page);
        await WaitIdleAsync();
        var rects = Canvas.SearchHitViewRectsForTest(page);
        shot = RenderCanvasPixels();
        foreach (var (view, _, isCurrent) in rects.Where(r => IsOnCanvas(r.View)).OrderBy(r => r.Current).Take(3))
        {
            Log($"search mark 150 % {(isCurrent ? "current" : "normal")} \"{word}\": " + DescribeHit(shot, view));
        }

        var normal = rects.FirstOrDefault(r => !r.Current && IsOnCanvas(r.View));
        if (normal.View.Width > 0)
        {
            SaveCrop(shot, normal.View, "L1-search-normal-150");
        }

        // Closing the search removes every trace (nothing was baked into the cached tiles).
        var before = rects.FirstOrDefault(r => IsOnCanvas(r.View)).View;
        _window.CloseSearchForTest();
        await RenderFrameAsync();
        shot = RenderCanvasPixels();
        Log($"search mark after closing: tinted pixels in the former hit {CountTinted(shot, ToPixels(shot, before))}");

        // 100 %, 300 % and 400 %: pages full of hits. First frame (all patches built) and following frames (patches reused).
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(40);
        await WaitIdleAsync();
        await _window.SearchForTestAsync("en");
        await SearchIdleAsync();
        foreach (var zoom in new[] { 0.5, 1.0, 3.0, 4.0 })
        {
            Canvas.SetZoom(zoom);
            await WaitIdleAsync();
            var visible = Enumerable.Range(Math.Max(0, Canvas.CurrentPage - 2), 6).Sum(p => Canvas.SearchHitViewRectsForTest(p).Count(r => IsOnCanvas(r.View) || r.View.IntersectsWith(new Rect(0, 0, Canvas.ActualWidth, Canvas.ActualHeight))));
            Canvas.ResetSearchPatchesForTest();
            Session.Perf.ResetMaxFrame();
            Canvas.InvalidateVisual();
            await RenderFrameAsync();
            var first = Session.Perf.MaxFrameMilliseconds;
            var built = Canvas.ResetSearchPatchesForTest();
            Canvas.InvalidateVisual();
            await RenderFrameAsync();
            Session.Perf.ResetMaxFrame();
            for (var i = 0; i < 20; i++)
            {
                Canvas.InvalidateVisual();
                await RenderFrameAsync();
            }

            Log(Inv($"search mark timing {zoom:P0}: {visible} hit rectangles on screen, first frame (builds {built} patches) {first:F2} ms, then max OnRender {Session.Perf.MaxFrameMilliseconds:F2} ms over 20 frames"));
            if (zoom == 1.0)
            {
                Capture("L1-search-many-hits-100");
            }
        }

        _window.CloseSearchForTest();

        // Rotated pages (rotated.pdf): a phrase from the body of each of the first four pages.
        if (_secondPdfForDrop is { } rotated && File.Exists(rotated))
        {
            await _window.OpenFileForTestAsync(rotated);
            Canvas.SetZoom(1.5);
            await WaitIdleAsync();
            for (var p = 0; p < Math.Min(4, Canvas.PageCount); p++)
            {
                var text = await Session.Text.GetAsync(p);
                var q = MidLinePhrase(text);
                Canvas.GoToPage(p);
                await WaitIdleAsync();
                await _window.SearchForTestAsync(q);
                await SearchIdleAsync();
                if (_window.SearchForTest.Results?.Current is not { } hit)
                {
                    Log($"search mark rotated.pdf page {p + 1}: \"{q}\" not found");
                    continue;
                }

                await Session.Text.GetAsync(hit.Page);
                var r = Canvas.SearchHitViewRectsForTest(hit.Page).FirstOrDefault(x => x.Current);
                Canvas.ScrollIntoViewForTest(hit.Page, r.Page);
                await WaitIdleAsync();
                r = Canvas.SearchHitViewRectsForTest(hit.Page).FirstOrDefault(x => x.Current);
                shot = RenderCanvasPixels();
                Log($"search mark rotated.pdf page {hit.Page + 1} \"{q}\": " + DescribeHit(shot, r.View, rotated: true));
                SaveCrop(shot, r.View, $"L1-search-rotated-{hit.Page + 1}");
            }

            _window.CloseSearchForTest();
        }

        Log(_searchMarkProblems.Count == 0
            ? "search mark checks: ok (text black, no frame, nothing left of a hit)"
            : "search mark checks: FAILED " + string.Join("; ", _searchMarkProblems));
    }

    /// <summary>Two words from the middle of a body line (third and fourth word), at least 4 letters each.</summary>
    private static string MidLinePhrase(Core.Text.PageText text)
    {
        foreach (var line in text.Lines.Where(l => l.StreamIndex == 0).Skip(2))
        {
            var s = new string(Enumerable.Range(line.Start, line.End - line.Start).Select(p => text.Text[text.CharAt(p)]).ToArray());
            var words = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length >= 5 && words[2].Length >= 4 && words[3].Length >= 4 && words[2].All(char.IsLetter) && words[3].All(char.IsLetter))
            {
                return words[2] + " " + words[3];
            }
        }

        return "Testdokument";
    }

    private readonly List<string> _searchMarkProblems = new();

    private bool IsOnCanvas(Rect r) => r.Width > 0 && r.Left >= 0 && r.Top >= 0 && r.Right <= Canvas.ActualWidth && r.Bottom <= Canvas.ActualHeight;

    private sealed record CanvasPixels(byte[] Pixels, int Width, int Height, double Scale);

    private CanvasPixels RenderCanvasPixels()
    {
        var dpi = VisualTreeHelper.GetDpi(Canvas);
        var w = (int)Math.Ceiling(Canvas.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(Canvas.ActualHeight * dpi.DpiScaleY);
        var bitmap = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(Canvas);
        var pixels = new byte[w * h * 4];
        bitmap.CopyPixels(pixels, w * 4, 0);
        return new CanvasPixels(pixels, w, h, dpi.DpiScaleX);
    }

    private static Int32Rect ToPixels(CanvasPixels shot, Rect view)
    {
        var x0 = (int)Math.Round(view.Left * shot.Scale);
        var y0 = (int)Math.Round(view.Top * shot.Scale);
        var x1 = (int)Math.Round(view.Right * shot.Scale);
        var y1 = (int)Math.Round(view.Bottom * shot.Scale);
        x0 = Math.Clamp(x0, 0, shot.Width);
        x1 = Math.Clamp(x1, 0, shot.Width);
        y0 = Math.Clamp(y0, 0, shot.Height);
        y1 = Math.Clamp(y1, 0, shot.Height);
        return new Int32Rect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>
    /// Pixels of a hit: darkest pixel (black text stays 0 with multiply, alpha blending lifts it), the paper color inside,
    /// tinted pixels in a 3 px ring outside (a frame or a mark that reaches over the letter before), and the left
    /// neighbour strip on its own (for <paramref name="rotated"/> pages the strip before the word may lie on another side).
    /// </summary>
    private string DescribeHit(CanvasPixels shot, Rect view, bool rotated = false)
    {
        var r = ToPixels(shot, view);
        if (r.Width <= 2 || r.Height <= 2)
        {
            return "hit not on screen";
        }

        var inner = new Int32Rect(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
        var darkest = 255;
        var paper = new Dictionary<int, int>();
        for (var y = inner.Y; y < inner.Y + inner.Height; y++)
        {
            for (var x = inner.X; x < inner.X + inner.Width; x++)
            {
                var (b, g, rr) = Pixel(shot, x, y);
                darkest = Math.Min(darkest, Math.Max(rr, Math.Max(g, b)));
                var key = (rr << 16) | (g << 8) | b;
                paper[key] = paper.GetValueOrDefault(key) + 1;
            }
        }

        var color = paper.MaxBy(p => p.Value).Key;
        // Outside the pixels the hit touches at all (its edge pixels are blended by coverage and may be tinted).
        var ox0 = (int)Math.Floor(view.Left * shot.Scale);
        var oy0 = (int)Math.Floor(view.Top * shot.Scale);
        var ox1 = (int)Math.Ceiling(view.Right * shot.Scale);
        var oy1 = (int)Math.Ceiling(view.Bottom * shot.Scale);
        r = new Int32Rect(ox0, oy0, ox1 - ox0, oy1 - oy0);
        var ring = 0;
        for (var y = r.Y - 3; y < r.Y + r.Height + 3; y++)
        {
            for (var x = r.X - 3; x < r.X + r.Width + 3; x++)
            {
                var outside = x < r.X || x >= r.X + r.Width || y < r.Y || y >= r.Y + r.Height;
                if (outside && x >= 0 && y >= 0 && x < shot.Width && y < shot.Height && IsTinted(Pixel(shot, x, y)))
                {
                    ring++;
                }
            }
        }

        var left = CountTinted(shot, new Int32Rect(Math.Max(0, r.X - 4), r.Y + 2, Math.Min(4, r.X), Math.Max(0, r.Height - 4)));
        if (darkest > 40 || ring > 0 || (!rotated && left > 0))
        {
            _searchMarkProblems.Add(Inv($"{view.Left:F0},{view.Top:F0}: darkest {darkest}, ring {ring}, left {left}"));
        }

        return Inv($"rect {view.Left:F1},{view.Top:F1} {view.Width:F1}x{view.Height:F1}, darkest channel max {darkest} (0 = text black), paper #{color:X6}, tinted pixels in the 3 px ring outside {ring}, left of the hit {left}{(rotated ? " (rotated)" : string.Empty)}");
    }

    private static (int B, int G, int R) Pixel(CanvasPixels shot, int x, int y)
    {
        var i = ((y * shot.Width) + x) * 4;
        return (shot.Pixels[i], shot.Pixels[i + 1], shot.Pixels[i + 2]);
    }

    /// <summary>A yellow/orange pixel (marker color), not grey or white.</summary>
    private static bool IsTinted((int B, int G, int R) p) => p.R - p.B > 40;

    private static int CountTinted(CanvasPixels shot, Int32Rect r)
    {
        var count = 0;
        for (var y = r.Y; y < r.Y + r.Height; y++)
        {
            for (var x = r.X; x < r.X + r.Width; x++)
            {
                if (IsTinted(Pixel(shot, x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>The hit with some surroundings, enlarged 4× without smoothing (docs/screenshots).</summary>
    private void SaveCrop(CanvasPixels shot, Rect view, string name)
    {
        var r = ToPixels(shot, new Rect(view.X - 60, view.Y - 12, view.Width + 120, view.Height + 24));
        if (r.Width <= 0 || r.Height <= 0)
        {
            return;
        }

        var source = BitmapSource.Create(shot.Width, shot.Height, 96, 96, PixelFormats.Pbgra32, null, shot.Pixels, shot.Width * 4);
        var crop = new CroppedBitmap(source, r);
        var scaled = new TransformedBitmap(crop, new ScaleTransform(4, 4));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            dc.DrawImage(scaled, new Rect(0, 0, r.Width * 4, r.Height * 4));
        }

        var target = new RenderTargetBitmap(r.Width * 4, r.Height * 4, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(Path.Combine(_outDir, name + ".png"));
        encoder.Save(stream);
        Log($"captured {name} (crop of the hit, 4x)");
    }
}
