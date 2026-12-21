using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Settings;
using PdfViewer.App.Theme;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Decision 159: light and dark at runtime with two windows and two tabs. Every window follows at once, also one that opens
/// or takes over a tab afterwards; scroll position, zoom, selection, unsaved changes and undo stay; the page itself keeps
/// its pixels, only the background around it changes.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] ThemeTestPages = { 5 };

    private async Task ThemeScenarioAsync()
    {
        var problems = new List<string>();
        void Check(bool ok, string what)
        {
            if (!ok)
            {
                problems.Add(what);
            }
        }

        var folder = Path.GetDirectoryName(_firstPdf!)!;
        var toc = Path.Combine(folder, "toc.pdf");
        await _window.OpenFileForTestAsync(_firstPdf!);
        await _window.OpenFilesHereAsync([toc]);
        await WaitIdleAsync();
        _window.TabsManager.ActivateAt(0);
        await WaitIdleAsync();
        var second = _window.OpenNewWindow();
        MainWindow? third = null, torn = null;
        var before = SettingsService.Current.Appearance;
        var readSystem = ThemeService.ReadSystem;
        try
        {
            await second.OpenFilesHereAsync([Path.Combine(folder, "columns.pdf")]);

            // A state worth keeping: zoom, position, selection, an unsaved change with undo.
            Session.Model.Rotate(ThemeTestPages, 90); // first: a change of the page list drops the selection
            Canvas.SetZoom(1.25);
            Canvas.GoToPage(3);
            await WaitIdleAsync();
            var page = await Session.Text.GetAsync(3);
            await DragAsync(page, page.Lines[1], 0.0, page.Lines[3], 0.5);
            await WaitIdleAsync();
            var state = await StateAsync();
            var light = Pixels(Canvas);
            CaptureScaled(Root(_window), _outDir, "theme-1-light", 1.0);

            // Light → dark: time until every window has drawn its next frame.
            var sw = Stopwatch.StartNew();
            SetAppearance(AppearanceMode.Dark);
            await RenderFrameAsync();
            var toDark = sw.ElapsedMilliseconds;
            Check(toDark < 500, $"switching took {toDark} ms");
            foreach (var window in new[] { _window, second })
            {
                Check(BackgroundOf(window) == ThemePalette.Dark.ChromeBackground, "a window kept the light background");
                Check(TitleBar.IsDark(window) != false, "a title bar stayed light");
            }

            await WaitIdleAsync();
            Session.Perf.ResetMaxFrame();
            Canvas.InvalidateVisual();
            await RenderFrameAsync();
            var frame = Session.Perf.MaxFrameMilliseconds;
            Check(frame < 16, $"OnRender {frame:F1} ms in the dark theme");
            Check(state == await StateAsync(), $"state changed: {state} → {await StateAsync()}");
            var dark = Pixels(Canvas);
            ComparePages(light, dark, Check);
            CaptureScaled(Root(_window), _outDir, "theme-2-dark", 1.0);
            CaptureScaled(Root(second), _outDir, "theme-2-dark-second-window", 1.0);

            // The other tab, a new window and a tab moved into it.
            _window.TabsManager.ActivateAt(1);
            Canvas.SetZoom(0.5); // background beside the page
            await WaitIdleAsync();
            Check(CornerOf(Canvas) == ThemePalette.Dark.DocumentBackground, "the other tab has a light background");
            third = _window.OpenNewWindow();
            await RenderFrameAsync();
            Check(BackgroundOf(third) == ThemePalette.Dark.ChromeBackground, "a new window opens light");
            Check(TitleBar.IsDark(third) != false, "a new window has a light title bar");
            torn = await TearOffAsync(1);
            Check(BackgroundOf(torn) == ThemePalette.Dark.ChromeBackground && CornerOf(torn.Canvas) == ThemePalette.Dark.DocumentBackground, "a tab dragged out has a light window");
            Check(TitleBar.IsDark(torn) != false, "a tab dragged out has a light title bar");
            _window.TabsManager.ActivateAt(0);
            await WaitIdleAsync();
            Check(state == await StateAsync(), "state changed by the tab switch");

            // "Wie Windows": the mode of Windows changes while the app runs.
            var (windowsDark, contrast) = (true, false);
            ThemeService.ReadSystem = () => (windowsDark, contrast);
            SetAppearance(AppearanceMode.System);
            Check(ThemeService.Current == EffectiveTheme.Dark, "\"Wie Windows\" with dark apps is not dark");
            windowsDark = false;
            ThemeService.Refresh();
            await RenderFrameAsync();
            Check(BackgroundOf(second) == ThemePalette.Light.ChromeBackground, "Windows switched to light, the second window did not");
            contrast = true;
            ThemeService.Refresh();
            await WaitIdleAsync();
            Check(ThemeService.Current == EffectiveTheme.HighContrast && BackgroundOf(_window) == SystemColors.WindowColor, "high contrast has no priority");
            CaptureScaled(Root(_window), _outDir, "theme-3-contrast", 1.0);
            contrast = false;

            // Back to light: pixel for pixel as before.
            SetAppearance(AppearanceMode.Light);
            await WaitIdleAsync();
            Check(light.Data.AsSpan().SequenceEqual(Pixels(Canvas).Data), "light is not the same as before");
            Session.Model.Undo();
            Check(!Session.Model.IsDirty, "undo after the switches does not lead back to the unchanged document");
            Log(string.Create(CultureInfo.InvariantCulture, $"theme: to dark {toDark} ms with 2 windows, frame {frame:F2} ms, state {state}"));
        }
        finally
        {
            ThemeService.ReadSystem = readSystem;
            SetAppearance(before);
            foreach (var window in new[] { second, third, torn })
            {
                window?.DiscardAllTabsForTest();
                window?.Close();
            }
        }

        Log(problems.Count == 0 ? "theme checks: ok" : "theme checks: FAILED " + string.Join("; ", problems));
    }

    /// <summary>Drags a tab out of the bar and drops it outside: its new window.</summary>
    private async Task<MainWindow> TearOffAsync(int index)
    {
        var known = Application.Current.Windows.OfType<MainWindow>().ToHashSet();
        var bar = _window.TabBarForTest;
        var start = bar.SlotCenterForTest(index);
        var drag = bar.PressForTest(_window.TabsManager.Tabs[index]);
        drag.Move(new Core.PointD(start.X + 20, start.Y));
        drag.Move(new Core.PointD(start.X + 40, start.Y + 300));
        drag.Release();
        await WaitIdleAsync();
        return Application.Current.Windows.OfType<MainWindow>().First(w => !known.Contains(w));
    }

    private static void SetAppearance(AppearanceMode mode)
    {
        SettingsService.Current.Appearance = mode;
        SettingsService.NotifyChanged(); // like the settings window
    }

    private async Task<string> StateAsync()
    {
        var selected = await SelectedTextAsync();
        return string.Create(CultureInfo.InvariantCulture, $"zoom {Canvas.Zoom:F2}, offset {Canvas.VerticalOffset:F1}/{Canvas.HorizontalOffset:F1}, page {Canvas.CurrentPage}, selection {selected.Length} characters, dirty {Session.Model.IsDirty}, undo {Session.Model.CanUndo}");
    }

    private static Color BackgroundOf(Window window) => ((SolidColorBrush)window.Background).Color;

    /// <summary>The color left of the pages at the lower edge of the view.</summary>
    private static Color CornerOf(PdfCanvas canvas)
    {
        var p = Pixels(canvas);
        var i = (((p.Height - 3) * p.Width) + 2) * 4;
        return Color.FromRgb(p.Data[i + 2], p.Data[i + 1], p.Data[i]);
    }

    private static (byte[] Data, int Width, int Height) Pixels(PdfCanvas canvas)
    {
        var (w, h) = ((int)canvas.ActualWidth, (int)canvas.ActualHeight);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(canvas);
        var data = new byte[w * h * 4];
        bitmap.CopyPixels(data, w * 4, 0);
        return (data, w, h);
    }

    /// <summary>Every pixel is either the same as in the light theme (page) or was background or shadow.</summary>
    private void ComparePages((byte[] Data, int Width, int Height) light, (byte[] Data, int Width, int Height) dark, Action<bool, string> check)
    {
        int same = 0, inside = 0;
        for (var page = 0; page < Canvas.PageCount; page++)
        {
            var rect = Canvas.PageViewRectForTest(page);
            if (rect.Bottom < 0 || rect.Top > light.Height)
            {
                continue;
            }

            for (var y = Math.Max(0, (int)rect.Top + 2); y < Math.Min(light.Height, (int)rect.Bottom - 2); y++)
            {
                for (var x = Math.Max(0, (int)rect.Left + 2); x < Math.Min(light.Width, (int)rect.Right - 2); x++)
                {
                    inside++;
                    var i = ((y * light.Width) + x) * 4;
                    same += light.Data.AsSpan(i, 4).SequenceEqual(dark.Data.AsSpan(i, 4)) ? 1 : 0;
                }
            }
        }

        check(inside > 10000 && same == inside, $"{inside - same} of {inside} page pixels changed with the theme");
    }
}
