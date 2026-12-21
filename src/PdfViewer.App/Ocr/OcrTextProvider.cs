using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Text;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Ocr;

/// <summary>
/// Text provider for scanned pages with an OCR text layer (<see cref="PageText.IsScanWithTextLayer"/>): renders the
/// page upright at <see cref="Dpi"/>, recognizes it with <see cref="WindowsOcr"/> and uses that text, keeping only the
/// layer words it misses (<see cref="OcrTextMerger"/>). Other pages pass through unchanged. Runs on the text cache's worker,
/// never on the UI thread. The page is rendered in bands so the PDFium lock is released between them and tile
/// rendering for the view keeps going. Any OCR failure keeps the PDF's own text.
/// </summary>
internal sealed class OcrTextProvider(IPageSource source) : IPageTextProvider
{
    /// <summary>Render resolution for OCR; 200 dpi recognizes noticeably worse on scans of 10 pt text.</summary>
    public const double Dpi = 300;

    private const double MaxPixels = 40_000_000;
    private const int BandHeight = 512;

    public PageText GetPageText(PageRef page, CancellationToken cancellationToken) =>
        Recognize(page, source.GetPageText(page, cancellationToken), cancellationToken);

    /// <summary>Whether <see cref="Recognize"/> would run OCR on a page with this text (a scan with a text layer).</summary>
    public static bool NeedsOcr(bool isScanWithTextLayer) => isScanWithTextLayer && WindowsOcr.IsAvailable;

    /// <summary>
    /// The page text the viewer uses for a page whose PDF text is <paramref name="text"/>: unchanged, or for a scan with a
    /// text layer the OCR result merged with it (the search index calls this with the text it extracted, decision 69).
    /// </summary>
    public PageText Recognize(PageRef page, PageText text, CancellationToken cancellationToken)
    {
        if (!NeedsOcr(text.IsScanWithTextLayer))
        {
            return text;
        }

        try
        {
            var sw = Stopwatch.StartNew();
            var upright = page.Rotated(OcrTextMerger.UprightRotation(text));
            var words = Recognize(upright, cancellationToken);
            var merged = OcrTextMerger.Merge(text, source.GetPageSize(page), words);
            AppLog.Info(LogCategory.General, string.Create(CultureInfo.InvariantCulture,
                $"ocr {page}: {words.Count} words recognized, {merged.OcrWordCount} used, {merged.Lines.Count} lines (PDF layer: {text.Lines.Count}), {sw.Elapsed.TotalMilliseconds:F0} ms"));
            return merged;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            AppLog.Warning(LogCategory.Exception, $"ocr {page} failed, keeping the PDF text layer: {ex.Message}");
            return text;
        }
    }

    private List<OcrWord> Recognize(PageRef upright, CancellationToken cancellationToken)
    {
        var size = source.GetPageSize(upright);
        var scale = Math.Min(Dpi / 72, WindowsOcr.MaxImageDimension / Math.Max(size.Width, size.Height));
        scale = Math.Min(scale, Math.Sqrt(MaxPixels / (size.Width * size.Height)));
        var width = Math.Max(1, (int)Math.Floor(size.Width * scale));
        var height = Math.Max(1, (int)Math.Floor(size.Height * scale));
        var stride = width * 4;

        var pixels = ArrayPool<byte>.Shared.Rent(stride * height);
        try
        {
            for (var y = 0; y < height; y += BandHeight)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bandHeight = Math.Min(BandHeight, height - y);
                var rect = new RectD(0, y / scale, width / scale, bandHeight / scale);
                using var band = source.RenderTile(upright, rect, width, bandHeight, cancellationToken);
                for (var row = 0; row < bandHeight; row++)
                {
                    Buffer.BlockCopy(band.Pixels, row * band.Stride, pixels, (y + row) * stride, stride);
                }
            }

            var words = WindowsOcr.Recognize(pixels, width, height, scale, cancellationToken);

            // Second pass: lines with holes are recognized again on their own (see OcrGapFinder).
            var gaps = OcrGapFinder.FindGaps(words, size);
            var added = 0;
            foreach (var gap in gaps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                added += OcrGapFinder.FillGaps(words, gap, RecognizeCrop(pixels, width, height, scale, gap.Region, cancellationToken));
            }

            if (gaps.Count > 0)
            {
                AppLog.Info(LogCategory.General, string.Create(CultureInfo.InvariantCulture, $"ocr {upright}: {gaps.Count} lines with gaps recognized again, {added} words added"));
            }

            // Section signs in serif fonts, which this OCR skips (decision 159); OcrTextMerger decides about them.
            words.AddRange(UnreadSignFinder.Find(words, pixels, width, height, scale));

            return words;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    /// <summary>
    /// Recognizes a region of the rendered page on its own, with a white border (OCR needs some margin around text).
    /// Returns the words in upright page points.
    /// </summary>
    private static List<OcrWord> RecognizeCrop(byte[] page, int pageWidth, int pageHeight, double scale, RectD region, CancellationToken cancellationToken)
    {
        const int pad = 16;
        var x0 = Math.Clamp((int)Math.Floor(region.Left * scale), 0, pageWidth - 1);
        var y0 = Math.Clamp((int)Math.Floor(region.Top * scale), 0, pageHeight - 1);
        var x1 = Math.Clamp((int)Math.Ceiling(region.Right * scale), x0 + 1, pageWidth);
        var y1 = Math.Clamp((int)Math.Ceiling(region.Bottom * scale), y0 + 1, pageHeight);
        var width = x1 - x0 + (2 * pad);
        var height = y1 - y0 + (2 * pad);
        var stride = width * 4;
        var crop = ArrayPool<byte>.Shared.Rent(stride * height);
        try
        {
            crop.AsSpan(0, stride * height).Fill(255);
            for (var y = y0; y < y1; y++)
            {
                Buffer.BlockCopy(page, ((y * pageWidth) + x0) * 4, crop, ((y - y0 + pad) * stride) + (pad * 4), (x1 - x0) * 4);
            }

            var dx = (x0 - pad) / scale;
            var dy = (y0 - pad) / scale;
            return WindowsOcr.Recognize(crop, width, height, scale, cancellationToken)
                .Select(w => w with { Box = w.Box.Offset(dx, dy) })
                .ToList();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(crop);
        }
    }
}
