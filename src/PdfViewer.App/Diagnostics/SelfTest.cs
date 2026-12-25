using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Pdfium;
using PdfViewer.Core;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Selection;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Headless verification: <c>PdfViewer.exe --selftest file.pdf outDir [pages]</c>.
/// Renders pages with the detected text lines drawn on top (to check that text boxes match the glyphs,
/// also on rotated and cropped pages), compares tiled against whole-page rendering pixel by pixel and
/// writes timings to report.txt.
/// </summary>
internal static class SelfTest
{
    private const double Scale = 1.5; // device pixels per point

    private static readonly List<string> MismatchSamples = new();

    public static int Run(string pdfPath, string outDir, string? pageList)
    {
        Directory.CreateDirectory(outDir);
        var report = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        var sw = Stopwatch.StartNew();
        using var sources = new PdfiumSources();
        var doc = PdfiumDocument.Open(pdfPath); // PDFium itself, in this process (debug build only)
        var source = sources.Add(doc, Path.GetFileName(pdfPath), pdfPath);
        var textProvider = new Ocr.OcrTextProvider(sources); // same text as the app: OCR gap filling on scans
        report.AppendLine(inv, $"file: {pdfPath}");
        report.AppendLine(inv, $"pages: {doc.PageCount}, open: {sw.ElapsedMilliseconds} ms");

        var pages = pageList is null
            ? Enumerable.Range(0, Math.Min(doc.PageCount, 8))
            : pageList.Split(',').Select(p => int.Parse(p, inv) - 1);

        var failures = 0;
        foreach (var page in pages)
        {
            var size = doc.GetPageSize(page);
            var w = (int)Math.Ceiling(size.Width * Scale);
            var h = (int)Math.Ceiling(size.Height * Scale);

            sw.Restart();
            var whole = doc.RenderTile(page, new RectD(0, 0, w / Scale, h / Scale), w, h, CancellationToken.None);
            var renderMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            var text = textProvider.GetPageText(new Core.Documents.PageRef(source.Id, page), CancellationToken.None);
            var textMs = sw.Elapsed.TotalMilliseconds;

            // Hit test timing on real data.
            var rnd = new Random(page);
            sw.Restart();
            for (var i = 0; i < 10_000; i++)
            {
                text.HitTest(new PointD(rnd.NextDouble() * size.Width, rnd.NextDouble() * size.Height));
            }

            var hitUs = sw.Elapsed.TotalMilliseconds * 1000 / 10_000;

            // PDFium positions glyphs in float precision, so a different bitmap origin can shift a single
            // glyph by one pixel. Seams must match; a tiny share of isolated differences is tolerated.
            var tileDiff = CompareTiles(doc, page, size, whole);
            if (tileDiff > w * h / 10_000)
            {
                failures++;
            }

            var selection = new SelectionModel();
            selection.SelectAll(doc.PageCount);
            var firstLine = text.Lines.Count > 0 ? text.GetText(text.Lines[0].Start, text.Lines[0].End) : "(kein Text)";
            report.AppendLine(inv, $"page {page + 1}: {size.Width:F1}x{size.Height:F1} pt, rot {doc.GetPageRotation(page)}, render {renderMs:F1} ms, text {textMs:F1} ms ({text.Length} chars, {text.Lines.Count} lines, {text.Orientation}, hasText={text.HasText}, scan={text.IsScanWithTextLayer}, ocr words={text.OcrWordCount}), hit test {hitUs:F2} µs, tile mismatch px={tileDiff}");
            report.AppendLine(inv, $"    first line: {firstLine}");
            foreach (var m in MismatchSamples)
            {
                report.AppendLine(inv, $"    mismatch {m}");
            }

            MismatchSamples.Clear();

            SaveOverlay(Path.Combine(outDir, $"page{page + 1}.png"), whole, text.Lines.Select(l => l.Bounds).ToList());
        }

        report.AppendLine(inv, $"result: {(failures == 0 ? "OK" : $"{failures} page(s) with tile mismatches")}");
        File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
        return failures == 0 ? 0 : 1;
    }

    /// <summary>Renders the page as 300 px tiles and counts pixels that differ from the whole-page render.</summary>
    private static int CompareTiles(PdfiumDocument doc, int page, SizeD size, PixelBuffer whole)
    {
        var grid = new TileGrid(100, Scale / DocumentLayout.DipsPerPoint, 300);
        var (cols, rows) = grid.GetGridSize(size);
        var diff = 0;
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < cols; c++)
            {
                var spec = grid.GetTile(new PdfViewer.Core.Documents.PageRef(0, page), c, r, size);
                var tile = doc.RenderTile(page, spec.SourceRect, spec.PixelWidth, spec.PixelHeight, CancellationToken.None);
                for (var y = 0; y < tile.Height; y++)
                {
                    var wy = (r * 300) + y;
                    if (wy >= whole.Height)
                    {
                        break;
                    }

                    for (var x = 0; x < tile.Width; x++)
                    {
                        var wx = (c * 300) + x;
                        if (wx >= whole.Width)
                        {
                            break;
                        }

                        var a = (y * tile.Stride) + (x * 4);
                        var b = (wy * whole.Stride) + (wx * 4);

                        // Anti-aliased edges may differ by a few levels; count real differences only.
                        if (Math.Abs(tile.Pixels[a] - whole.Pixels[b]) > 24 ||
                            Math.Abs(tile.Pixels[a + 1] - whole.Pixels[b + 1]) > 24 ||
                            Math.Abs(tile.Pixels[a + 2] - whole.Pixels[b + 2]) > 24)
                        {
                            diff++;
                            if (diff <= 12)
                            {
                                MismatchSamples.Add($"({wx},{wy}) tile {c}/{r} local ({x},{y}) tile={tile.Pixels[a]} whole={whole.Pixels[b]}");
                            }
                        }
                    }
                }
            }
        }

        return diff;
    }

    private static void SaveOverlay(string path, PixelBuffer buffer, List<RectD> lineRects)
    {
        var bitmap = BitmapSource.Create(buffer.Width, buffer.Height, 96, 96, PixelFormats.Bgr32, null, buffer.Pixels, buffer.Stride);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(bitmap, new Rect(0, 0, buffer.Width, buffer.Height));
            var fill = new SolidColorBrush(Color.FromArgb(0x40, 0x00, 0x60, 0xFF));
            var pen = new Pen(Brushes.Red, 1);
            foreach (var r in lineRects)
            {
                dc.DrawRectangle(fill, pen, new Rect(r.X * Scale, r.Y * Scale, r.Width * Scale, r.Height * Scale));
            }
        }

        var target = new RenderTargetBitmap(buffer.Width, buffer.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
