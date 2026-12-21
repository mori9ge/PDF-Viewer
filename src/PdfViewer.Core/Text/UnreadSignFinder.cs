namespace PdfViewer.Core.Text;

/// <summary>
/// Finds section signs that Windows OCR left out altogether (decision 157). In serif fonts it often reads
/// "aus § 433" as "aus 433" and says nothing about the ink in between. For every number behind a gap that is wider
/// than a word space, the pixels of the gap are looked at: one or two upright marks as tall as the digits, with white on
/// both sides, become a word of <see cref="SectionSignRules.Unread"/>. Whether it is a "§", the rules decide like for
/// every misreading; otherwise the word is dropped again. Pure logic on the pixels of the page rendered for the OCR.
/// </summary>
public static class UnreadSignFinder
{
    /// <summary>All sizes below are multiples of the height of the number. Gap from which on a sign may be missing.</summary>
    private const double MinGap = 0.95;

    /// <summary>Farthest place before a number that is searched ("§§" and two spaces).</summary>
    private const double Reach = 2.9;

    private const double MinSpace = 0.12;
    private const double MinHeight = 0.9;
    private const double MaxHeight = 1.65;
    private const double MinWidth = 0.28;
    private const double MaxSingleWidth = 0.84;
    private const double MaxWidth = 1.75;

    /// <summary>
    /// Words for the unread signs of a page.
    /// </summary>
    /// <param name="words">OCR words in upright page points.</param>
    /// <param name="bgra">The upright page the OCR saw, 4 bytes per pixel, stride <paramref name="width"/> × 4.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="pixelsPerPoint">Resolution of the image.</param>
    public static List<OcrWord> Find(IReadOnlyList<OcrWord> words, ReadOnlySpan<byte> bgra, int width, int height, double pixelsPerPoint)
    {
        ArgumentNullException.ThrowIfNull(words);
        var result = new List<OcrWord>();
        foreach (var line in words.Where(w => !w.Box.IsEmpty).GroupBy(w => w.Line))
        {
            var ordered = line.OrderBy(w => w.Box.Left).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                var number = ordered[i];
                if (!StartsLikeNumber(number.Text))
                {
                    continue;
                }

                var size = number.Box.Height;
                var left = Math.Max(i > 0 ? ordered[i - 1].Box.Right : 0, number.Box.Left - (Reach * size));
                if (number.Box.Left - left < MinGap * size)
                {
                    continue;
                }

                if (FindInk(bgra, width, height, pixelsPerPoint, left, number.Box, i > 0) is { } ink)
                {
                    var count = ink.Width <= MaxSingleWidth * size ? 1 : 2;
                    result.Add(new OcrWord(new string(SectionSignRules.Unread, count), ink, number.Line));
                }
            }
        }

        return result;
    }

    private static bool StartsLikeNumber(string text) => text.Length > 0 && (char.IsAsciiDigit(text[0]) || text is "I" or "l");

    /// <summary>The ink between <paramref name="left"/> and the number if it has the size of one or two section signs.</summary>
    private static RectD? FindInk(ReadOnlySpan<byte> bgra, int width, int height, double scale, double left, RectD number, bool wordBefore)
    {
        var size = number.Height * scale;
        var x0 = Math.Clamp((int)Math.Floor(left * scale) + 1, 0, width);
        var x1 = Math.Clamp((int)Math.Floor(number.Left * scale), 0, width);

        // Down to where a "§" ends, but not into the line above or below.
        var y0 = Math.Clamp((int)Math.Floor((number.Top * scale) - (0.2 * size)), 0, height);
        var y1 = Math.Clamp((int)Math.Ceiling((number.Bottom * scale) + (0.42 * size)), 0, height);
        if (x1 - x0 < 3 || y1 - y0 < 3 || Threshold(bgra, width, height, scale, number, x0, x1, y0, y1) is not { } limit)
        {
            return null;
        }

        int first = -1, last = -1, top = int.MaxValue, bottom = -1;
        for (var x = x0; x < x1; x++)
        {
            for (var y = y0; y < y1; y++)
            {
                if (Gray(bgra, width, x, y) < limit)
                {
                    first = first < 0 ? x : first;
                    last = x;
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        if (first < 0)
        {
            return null;
        }

        var inkWidth = (last + 1 - first) / size;
        var inkHeight = (bottom + 1 - top) / size;
        var spaceBefore = !wordBefore || (first - x0) / size >= MinSpace;
        var fits = inkWidth is >= MinWidth and <= MaxWidth && inkHeight is >= MinHeight and <= MaxHeight
            && spaceBefore && (x1 - 1 - last) / size >= MinSpace
            && IsSolid(bgra, width, first, last, top, bottom, limit);
        return fits ? RectD.FromLtrb(first / scale, top / scale, (last + 1) / scale, (bottom + 1) / scale) : null;
    }

    /// <summary>
    /// Whether the marks are drawn like one or two letters: every horizontal band of the box has ink (a "§" has curves over
    /// its whole height; dots, dashes and quotation marks do not).
    /// </summary>
    private static bool IsSolid(ReadOnlySpan<byte> bgra, int width, int first, int last, int top, int bottom, int limit)
    {
        const int bands = 8;
        for (var band = 0; band < bands; band++)
        {
            var from = top + ((bottom + 1 - top) * band / bands);
            var to = Math.Max(from + 1, top + ((bottom + 1 - top) * (band + 1) / bands));
            var ink = false;
            for (var y = from; y < to && !ink; y++)
            {
                for (var x = first; x <= last && !ink; x++)
                {
                    ink = Gray(bgra, width, x, y) < limit;
                }
            }

            if (!ink)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gray level between the paper of the gap and the ink of the number, so a watermark or gray paper does not count as ink;
    /// null without contrast.
    /// </summary>
    private static int? Threshold(ReadOnlySpan<byte> bgra, int width, int height, double scale, RectD number, int x0, int x1, int y0, int y1)
    {
        var ink = 255;
        for (var y = Math.Max(0, (int)(number.Top * scale)); y < Math.Min(height, (int)(number.Bottom * scale)); y++)
        {
            for (var x = Math.Max(0, (int)(number.Left * scale)); x < Math.Min(width, (int)(number.Right * scale)); x++)
            {
                ink = Math.Min(ink, Gray(bgra, width, x, y));
            }
        }

        Span<int> histogram = stackalloc int[256];
        histogram.Clear();
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                histogram[Gray(bgra, width, x, y)]++;
            }
        }

        // Median of the gap: paper, since the marks fill less than half of it.
        var rest = (x1 - x0) * (y1 - y0) / 2;
        var paper = 0;
        while (paper < 255 && rest >= histogram[paper])
        {
            rest -= histogram[paper++];
        }

        return paper - ink >= 40 ? (paper + ink) / 2 : null;
    }

    private static int Gray(ReadOnlySpan<byte> bgra, int width, int x, int y)
    {
        var i = ((y * width) + x) * 4;
        return (bgra[i] + (2 * bgra[i + 1]) + bgra[i + 2]) / 4;
    }
}
