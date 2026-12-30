using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Theme;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Text;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Phase Z: text boxes at every zoom (while typing and afterwards), thumbnails in a narrow sidebar, the button of the start view. The text is red, so
/// its pixels are told apart from the page: smooth edges have shades between red and paper, jagged ones have none.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly double[] TextBoxZooms = { 0.25, 0.5, 1.0, 2.0 };
    private static readonly double[] DisplayScales = { 1.0, 1.5 };
    private static readonly double[] SidebarWidths = { 80, 81, 95, 110, 130, 160, 190, 240, 320, 520, 80, 240 };
    private static readonly int[] LandscapePages = { 1, 3 };
    private static readonly double[] FewSidebarWidths = { 80, 130, 240 };

    private async Task DisplayScenarioAsync()
    {
        var dir = Path.Combine(_outDir, "display");
        Directory.CreateDirectory(dir);
        await _window.OpenFileForTestAsync(_firstPdf!);
        _window.ShowSidebar(true);
        await TextBoxZoomAsync(dir);
        await NarrowSidebarAsync(dir);
        _window.DiscardAllTabsForTest(); // the text box is not saved: no question when the window closes
        await StartButtonAsync(dir);
    }

    private async Task TextBoxZoomAsync(string dir)
    {
        var problems = new List<string>();
        Canvas.SetZoom(1.0);
        Canvas.GoToPage(0);
        await WaitIdleAsync();
        Canvas.Tools.Set(ToolMode.TextBox);
        Canvas.ApplyTextBoxFormat(fontSize: 12, color: new AnnotationColor(255, 0, 0), bold: false, italic: false, alignment: TextBoxAlignment.Left);
        var rect = new RectD(475, 100, 110, 200);
        var input = Canvas.CreateTextBoxForTest(Canvas.PageToViewPoint(0, new PointD(rect.X, rect.Y)), Canvas.PageToViewPoint(0, new PointD(rect.Right, rect.Bottom)));
        if (input is null)
        {
            Log("display checks (text box): FAILED no editor");
            return;
        }

        input.Text = "Grüße aus Köln: Dieser Text steht in einem Textfeld und bricht mehrmals um, damit die Buchstaben bei jedem Zoom zu vergleichen sind.";
        input.Select(60, 0); // the caret inside the text, not at its edge
        await MeasureTextBoxAsync(dir, "editing", rect, problems);
        Canvas.SetZoom(1.0);
        Canvas.CommitTextBoxEdit();
        Canvas.Tools.Set(ToolMode.Select);

        // The new box is selected, and the grips on its frame cover the text at the edges ("jedem" begins left of its line): without them, as after Esc.
        Canvas.HandleAnnotationKey(Key.Escape);
        if (Canvas.SelectedAnnotation is not null)
        {
            problems.Add("text box still selected");
        }

        await MeasureTextBoxAsync(dir, "stored", rect, problems);
        Log($"display: text box has {BoxOn(0)?.Layout.Lines.Count} lines");
        Canvas.SetZoom(1.0);
        Log(problems.Count == 0 ? "display checks (text box): ok" : "display checks (text box): FAILED " + string.Join("; ", problems));
    }

    /// <summary>Counts solid and shaded text pixels per zoom and checks that the text covers the same part of the page.</summary>
    private async Task MeasureTextBoxAsync(string dir, string state, RectD rect, List<string> problems)
    {
        foreach (var scale in DisplayScales)
        {
            RectD? reference = null;
            foreach (var zoom in TextBoxZooms.Reverse())
            {
                Canvas.SetZoom(zoom);
                Canvas.GoToPage(0);
                Canvas.SetHorizontalOffset(double.MaxValue); // the box is at the right of the page
                await WaitIdleAsync();
                var name = string.Create(CultureInfo.InvariantCulture, $"{state}-{zoom * 100:0}-dpi{scale * 100:0}");
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(Canvas.ActualWidth * scale), (int)Math.Ceiling(Canvas.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(Canvas);
                using (var stream = File.Create(Path.Combine(dir, $"textbox-{name}.png")))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    encoder.Save(stream);
                }

                var origin = Canvas.PageToViewPoint(0, new PointD(0, 0));
                var perPoint = (Canvas.PageToViewPoint(0, new PointD(100, 0)).X - origin.X) / 100 * scale;
                var (solid, shaded, bounds) = RedPixels(bitmap);
                var onPage = new RectD((bounds.X - (origin.X * scale)) / perPoint, (bounds.Y - (origin.Y * scale)) / perPoint, bounds.Width / perPoint, bounds.Height / perPoint);
                Log(Inv($"display: text box {name}: solid {solid}, shaded {shaded}, text at {onPage.X:F1},{onPage.Y:F1} size {onPage.Width:F1}x{onPage.Height:F1} pt"));
                // The page itself keeps hard edges: smooth ones would show the seams between its tiles.
                if (HasSoftPageEdge(bitmap, Canvas.PageViewRectForTest(1), scale))
                {
                    problems.Add($"{name}: soft page edge");
                }

                if (shaded < solid / 4 || shaded == 0)
                {
                    problems.Add($"{name}: jagged edges");
                }

                // One pixel of soft edge on either side, at 25 % that is a few points.
                var tolerance = 2.5 / perPoint;
                reference ??= onPage;
                if (Math.Abs(onPage.X - reference.Value.X) > tolerance || Math.Abs(onPage.Y - reference.Value.Y) > tolerance
                    || Math.Abs(onPage.Right - reference.Value.Right) > tolerance || Math.Abs(onPage.Bottom - reference.Value.Bottom) > tolerance
                    || onPage.X < rect.X - tolerance || onPage.Right > rect.Right + tolerance)
                {
                    problems.Add($"{name}: text not at the same place of the page");
                }
            }
        }
    }

    /// <summary>Across the upper edge of a page (below it the white margin): a color between background and paper.</summary>
    private static bool HasSoftPageEdge(BitmapSource bitmap, Rect page, double scale)
    {
        var x = (int)((page.X + (page.Width / 2)) * scale);
        var y = (int)Math.Round(page.Y * scale);
        if (x < 0 || x >= bitmap.PixelWidth || y < 4 || y + 4 > bitmap.PixelHeight)
        {
            return false; // the edge is not in view
        }

        var column = new byte[8 * 4];
        bitmap.CopyPixels(new Int32Rect(x, y - 4, 1, 8), column, 4, 0);
        return Enumerable.Range(0, 8).Any(i => column[i * 4] != column[0] && column[i * 4] != column[7 * 4]);
    }

    /// <summary>Pixels of pure red text: solid ones, those mixed with the white page, and where they are.</summary>
    private static (int Solid, int Shaded, Rect Bounds) RedPixels(BitmapSource bitmap)
    {
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        int solid = 0, shaded = 0, left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var (b, g, r) = (pixels[i], pixels[i + 1], pixels[i + 2]);
            if (r < 250 || g > 225 || Math.Abs(g - b) > 3)
            {
                continue;
            }

            if (g < 30)
            {
                solid++;
            }
            else
            {
                shaded++;
            }

            var (x, y) = (i % stride / 4, i / stride);
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
        }

        return (solid, shaded, right == 0 ? new Rect() : new Rect(left, top, right - left, bottom - top));
    }

    /// <summary>Every sidebar width the splitter allows, every thumbnail size, portrait and landscape pages mixed.</summary>
    private async Task NarrowSidebarAsync(string dir)
    {
        var problems = new List<string>();
        var column = _window.SidebarColumn;
        var widthBefore = column.Width;
        var stepBefore = Thumbnails.SizeStep;
        Canvas.GoToPage(0);
        if (Session.PageSizes[1].Width < Session.PageSizes[1].Height)
        {
            Session.Model.Rotate(LandscapePages, 90); // the document is discarded afterwards
        }

        if (Session.PageSizes[0].Width > Session.PageSizes[0].Height || Session.PageSizes[1].Width < Session.PageSizes[1].Height)
        {
            problems.Add("no mixed orientation");
        }

        for (var step = 0; step < Viewing.ThumbnailPanel.SizeSteps.Count; step++)
        {
            Thumbnails.SizeStep = step;
            foreach (var width in step == 1 ? SidebarWidths : FewSidebarWidths)
            {
                column.Width = new GridLength(width);
                _window.UpdateLayout();
                Thumbnails.SetVerticalOffset(0);
                await WaitThumbnailsIdleAsync();
                var images = Enumerable.Range(0, 5).Select(Thumbnails.ImageViewRectForTest).ToList();
                var viewport = Thumbnails.ViewportWidth;
                Log(Inv($"display: sidebar {width:F0}, size {step}: viewport {viewport:F1}, portrait {images[0].Width:F1}x{images[0].Height:F1} at {images[0].X:F1}, landscape {images[1].Width:F1}x{images[1].Height:F1}, sharp {Thumbnails.IsSharpForTest(0)}"));
                if (images.Any(r => r.Left < 0 || r.Right > viewport + 0.01 || r.Width < 16))
                {
                    problems.Add(Inv($"width {width:F0}, size {step}: thumbnail cut off"));
                }

                if (Enumerable.Range(0, 5).Any(p => Math.Abs((images[p].Height / images[p].Width) - (Session.PageSizes[p].Height / Session.PageSizes[p].Width)) > 0.01))
                {
                    problems.Add(Inv($"width {width:F0}, size {step}: distorted"));
                }

                if (Enumerable.Range(1, 4).Any(p => images[p].Top < images[p - 1].Bottom + 10))
                {
                    problems.Add(Inv($"width {width:F0}, size {step}: overlapping"));
                }

                if (!Thumbnails.IsSharpForTest(0))
                {
                    problems.Add(Inv($"width {width:F0}, size {step}: not sharp"));
                }

                CaptureScaled(_window.SidebarPanel, dir, Inv($"sidebar-size{step}-{width:F0}"), 1.0);
            }
        }

        // Far down in the document the page at the top stays when the sidebar gets narrower and wider again.
        Thumbnails.SizeStep = 1;
        column.Width = new GridLength(240);
        _window.UpdateLayout();
        Thumbnails.SetVerticalOffset(Thumbnails.Layout.GetCellRect(300).Top + 30);
        var kept = new List<int>();
        foreach (var width in SidebarWidths)
        {
            column.Width = new GridLength(width);
            _window.UpdateLayout();
            kept.Add(Thumbnails.Layout.GetPageAt(Thumbnails.VerticalOffset) + 1);
        }

        Log($"display: page at the top while resizing: {string.Join(",", kept)}");
        if (kept.Any(p => p != 301))
        {
            problems.Add("resizing moves the sidebar to other pages");
        }

        Thumbnails.SizeStep = stepBefore;
        Thumbnails.Selection.Reset(Thumbnails.PageCount);
        column.Width = widthBefore;
        await RenderFrameAsync();
        Log(problems.Count == 0 ? "display checks (sidebar): ok" : "display checks (sidebar): FAILED " + string.Join("; ", problems));
    }

    /// <summary>"Datei öffnen" without a document: neutral in every theme, its states and its focus ring still told apart.</summary>
    private async Task StartButtonAsync(string dir)
    {
        var problems = new List<string>();
        var button = _window.EmptyOpenButton;
        try
        {
            foreach (var (name, palette) in new[]
            {
                ("light", ThemePalette.Light),
                ("dark", ThemePalette.Dark),
                ("contrast", ThemePalette.ForContrast(Colors.Black, Colors.White, Colors.Cyan, Colors.Black, Colors.Lime)),
            })
            {
                ThemeResources.Apply(palette);
                await RenderFrameAsync();
                var frame = (Border)button.Template.FindName("Bd", button);
                var (fill, line, text) = (ColorOf(frame.Background), ColorOf(frame.BorderBrush), ColorOf(button.Foreground));
                Log($"display: start button {name}: fill {fill}, border {line}, text {text}, tab stop {button.IsTabStop}");
                if (fill != palette.SurfaceBackground || line != palette.ControlStroke || text != palette.TextPrimary)
                {
                    problems.Add($"{name}: not neutral");
                }

                if (palette.ControlHover == fill || palette.ControlPressed == fill || palette.ControlPressed == palette.ControlHover)
                {
                    problems.Add($"{name}: hover or click not visible");
                }

                if (!button.IsTabStop || !ReferenceEquals(button.FocusVisualStyle, button.TryFindResource("FocusVisual")))
                {
                    problems.Add($"{name}: no focus ring");
                }

                CaptureScaled(Root(_window), dir, $"start-{name}", 1.0);
            }
        }
        finally
        {
            SetAppearance(AppearanceMode.Light);
        }

        Log(problems.Count == 0 ? "display checks (start button): ok" : "display checks (start button): FAILED " + string.Join("; ", problems));
    }

    private static Color ColorOf(Brush brush) => ((SolidColorBrush)brush).Color;
}
