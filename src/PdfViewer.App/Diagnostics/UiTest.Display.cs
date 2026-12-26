using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Phase Z: text boxes at every zoom (while typing and afterwards). The text is red, so
/// its pixels are told apart from the page: smooth edges have shades between red and paper, jagged ones have none.
/// </summary>
internal sealed partial class UiTest
{
    private static readonly double[] TextBoxZooms = { 0.25, 0.5, 1.0, 2.0 };
    private static readonly double[] DisplayScales = { 1.0, 1.5 };

    private async Task DisplayScenarioAsync()
    {
        var dir = Path.Combine(_outDir, "display");
        Directory.CreateDirectory(dir);
        await _window.OpenFileForTestAsync(_firstPdf!);
        await TextBoxZoomAsync(dir);
        _window.DiscardAllTabsForTest(); // the text box is not saved: no question when the window closes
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
}
