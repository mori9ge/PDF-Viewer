namespace PdfViewer.Core.Text;

/// <summary>A line region to recognize again (upright page points) and the OCR line it belongs to.</summary>
/// <param name="Region">Crop of the upright page: the whole line plus its missing start, with a margin.</param>
/// <param name="Line">Index of the OCR line (<see cref="OcrWord.Line"/>).</param>
public readonly record struct OcrGap(RectD Region, int Line);

/// <summary>
/// Second OCR pass for lines with holes (pure logic, testable with synthetic data).
/// <para>
/// On scans with a gray watermark the page-level OCR sometimes skips words in the middle of a line, although it
/// reads them when it sees only that line (e.g. "„reiner Versuch" ist": "Versuch"" missing on the page, found in the
/// line crop). <see cref="FindGaps"/> lists lines with a gap wider than
/// <see cref="TextLayoutOptions.OcrGapFactor"/> line heights between two words, or a start that lies that far right
/// of the left edge of the lines just above and below. The app recognizes these crops again and
/// <see cref="FillGaps"/> adds the words of the crop that fall into the holes.
/// </para>
/// </summary>
public static class OcrGapFinder
{
    /// <summary>At most this many lines per page are recognized again (bounds the extra time).</summary>
    public const int MaxGapsPerPage = 60;

    public static List<OcrGap> FindGaps(IReadOnlyList<OcrWord> words, SizeD uprightSize, TextLayoutOptions? options = null)
    {
        options ??= TextLayoutOptions.Default;
        var lines = Lines(words);
        var result = new List<OcrGap>();
        foreach (var line in lines)
        {
            var h = line.Height;
            var limit = options.OcrGapFactor * h;
            var hasGap = false;
            for (var k = 0; k + 1 < line.Words.Count && !hasGap; k++)
            {
                hasGap = line.Words[k + 1].Box.Left - line.Words[k].Box.Right > limit;
            }

            // Lines directly above and below (centers within 2.5 line heights) give the left edge of the text block.
            var left = line.Left;
            foreach (var other in lines)
            {
                if (other != line && Math.Abs(other.Center - line.Center) <= 2.5 * h && other.Right > line.Left)
                {
                    left = Math.Min(left, other.Left);
                }
            }

            var lateStart = line.Left - left > limit;
            if (!hasGap && !lateStart)
            {
                continue;
            }

            var region = RectD.FromLtrb(
                Math.Max(0, Math.Min(left, line.Left) - h),
                Math.Max(0, line.Top - (0.5 * h)),
                Math.Min(uprightSize.Width, line.Right + h),
                Math.Min(uprightSize.Height, line.Bottom + (0.5 * h)));
            result.Add(new OcrGap(region, line.Index));
        }

        return result.Count <= MaxGapsPerPage ? result : result.OrderByDescending(g => g.Region.Width).Take(MaxGapsPerPage).ToList();
    }

    /// <summary>
    /// Adds to <paramref name="words"/> the words of a line crop (<paramref name="cropWords"/>, upright page points)
    /// that lie on the gap's line and are not already there (OCR words of the line cover less than
    /// <see cref="TextLayoutOptions.OcrCoverageRatio"/> of their width). They get the gap's line index.
    /// </summary>
    /// <returns>Number of words added.</returns>
    public static int FillGaps(List<OcrWord> words, OcrGap gap, IReadOnlyList<OcrWord> cropWords, TextLayoutOptions? options = null)
    {
        options ??= TextLayoutOptions.Default;
        var lineWords = words.Where(w => w.Line == gap.Line).ToList();
        if (lineWords.Count == 0)
        {
            return 0;
        }

        var top = lineWords.Min(w => w.Box.Top);
        var bottom = lineWords.Max(w => w.Box.Bottom);
        var slack = 0.3 * (bottom - top);
        var added = 0;
        foreach (var c in cropWords)
        {
            var center = c.Box.Center;
            if (c.Text.Trim().Length == 0 || c.Box.IsEmpty || center.Y < top - slack || center.Y > bottom + slack)
            {
                continue; // a neighbouring line cut by the crop
            }

            var covered = lineWords.Sum(w => Math.Max(0, Math.Min(w.Box.Right, c.Box.Right) - Math.Max(w.Box.Left, c.Box.Left)));
            if (covered / c.Box.Width >= options.OcrCoverageRatio)
            {
                continue; // the page OCR has this word
            }

            var word = c with { Line = gap.Line };
            words.Add(word);
            lineWords.Add(word);
            added++;
        }

        return added;
    }

    private static List<LineInfo> Lines(IReadOnlyList<OcrWord> words) =>
        words.Where(w => !w.Box.IsEmpty)
            .GroupBy(w => w.Line)
            .Select(g =>
            {
                var list = g.OrderBy(w => w.Box.Left).ToList();
                var heights = list.Select(w => w.Box.Height).Order().ToList();
                return new LineInfo(g.Key, list, heights[heights.Count / 2]);
            })
            .ToList();

    private sealed record LineInfo(int Index, List<OcrWord> Words, double Height)
    {
        public double Left => Words[0].Box.Left;

        public double Right => Words.Max(w => w.Box.Right);

        public double Top => Words.Min(w => w.Box.Top);

        public double Bottom => Words.Max(w => w.Box.Bottom);

        public double Center => (Top + Bottom) / 2;
    }
}
