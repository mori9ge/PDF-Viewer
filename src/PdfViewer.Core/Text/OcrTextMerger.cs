namespace PdfViewer.Core.Text;

/// <summary>
/// Replaces the text layer of a scanned page by the words of an own OCR pass and keeps only those words of the layer
/// that the own OCR missed (pure logic, testable with synthetic data).
/// <para>
/// Scans often carry an invisible OCR text layer made by the scanner software. On real files that layer is both
/// incomplete (no text over a gray watermark or logo in the scan) and full of misreadings ("Tä+er", "fiemden",
/// stray characters for a rotated margin note). The app recognizes the rendered page again and passes the words here:
/// </para>
/// <list type="number">
/// <item>Every OCR word becomes text: one box per character (the word box split, punctuation half as wide), the
/// height of its OCR line, the angle of the main stream and a generated space after it. Lines that consist of one
/// single non-digit character are dropped as noise (margin marks, specks).</item>
/// <item>A word of the layer is dropped when OCR words on its line cover at least
/// <see cref="TextLayoutOptions.OcrCoverageRatio"/> of its width: OCR read it, too (usually better).</item>
/// <item>An uncovered layer word is kept if it lies within <see cref="TextLayoutOptions.OcrNeighborGapFactor"/> line
/// heights of an OCR word on its line (a word the OCR skipped: "StR 373/14 Rn 4"), or if it has at least three
/// letters or digits (text the OCR could not read at all, e.g. a faded header; better its reading than a hole),
/// and then also its neighbours. Isolated stray characters ("€", "{}" made of a margin note) are dropped.
/// Words of other streams (rotated text) are always kept, the OCR only reads upright text.</item>
/// <item>Section signs, which Windows OCR does not know, are restored (<see cref="SectionSignRules"/>).</item>
/// </list>
/// Layout (lines, reading order) then treats the result like any other page text.
/// </summary>
public static class OcrTextMerger
{
    /// <summary>An uncovered layer word with at least this many letters or digits is text the OCR could not read.</summary>
    private const int MinSeedLetters = 3;

    /// <summary>
    /// Clockwise rotation (degrees, 0/90/180/270) to add to the displayed page so that its main text reads left to
    /// right: the orientation in which OCR has to see the page.
    /// </summary>
    public static int UprightRotation(PageText text) => (360 - (int)text.Orientation) % 360;

    /// <summary>
    /// Text of the page from <paramref name="words"/> plus the layer words they miss (see class remarks);
    /// <paramref name="text"/> itself if OCR delivered no usable word.
    /// </summary>
    /// <param name="text">Text layer of the page (display orientation).</param>
    /// <param name="displaySize">Display size of the page (the size <paramref name="text"/>'s boxes refer to).</param>
    /// <param name="words">OCR words in upright page points.</param>
    public static PageText Merge(PageText text, SizeD displaySize, IReadOnlyList<OcrWord> words)
    {
        var orientation = text.Orientation;
        var ocr = ToFrame(SectionSignCorrector.Correct(words), orientation, displaySize);
        if (ocr.Count == 0)
        {
            return text;
        }

        var options = text.Options;
        var output = new List<OutputWord>(ocr.Count + 16);

        var layerWords = LayerWords(text, orientation);
        TakeSectionSigns(text, layerWords, ocr);

        // 1. All OCR words.
        var angle = (float)(int)orientation;
        foreach (var w in ocr)
        {
            var edges = CharEdges(w.Text, w.U0, w.U1);
            var word = new OutputWord(w.U0, w.V0, w.U1, w.V1);
            for (var i = 0; i < w.Text.Length; i++)
            {
                word.Add(w.Text[i], CharBox.FromRect(ReadingFrame.ToDisplay(orientation, edges[i], w.V0, edges[i + 1], w.V1)), new CharMetrics(angle, 0, false));
            }

            output.Add(word);
        }

        // 2. Layer words the OCR did not read (see class remarks).
        foreach (var layerWord in KeptLayerWords(text, layerWords, ocr))
        {
            var word = new OutputWord(layerWord.U0, layerWord.V0, layerWord.U1, layerWord.V1) { IsFromLayer = true };
            foreach (var i in layerWord.Chars)
            {
                word.Add(text.Text[i], text.Boxes[i], text.Metrics[i]);
            }

            output.Add(word);
        }

        FixSectionSigns(output);

        // Every word is followed by a generated space (attached to its last character).
        var chars = new List<char>(text.Length);
        var boxes = new List<CharBox>(text.Length);
        var metrics = new List<CharMetrics>(text.Length);
        foreach (var word in output)
        {
            chars.AddRange(word.Chars);
            boxes.AddRange(word.Boxes);
            metrics.AddRange(word.Metrics);
            chars.Add(' ');
            boxes.Add(CharBox.None);
            metrics.Add(CharMetrics.Generated);
        }

        return new PageText(text.PageIndex, new string(chars.ToArray()), boxes.ToArray(), metrics.ToArray(), options)
        {
            IsScanWithTextLayer = text.IsScanWithTextLayer,
            OcrWordCount = ocr.Count,
        };
    }

    /// <summary>
    /// Section signs between both sources (see <see cref="SectionSignRules"/>; the OCR words and the layer were already
    /// corrected on their own): a misread sign the layer has and the OCR skipped, with the number read by the OCR, or the
    /// other way round. The boxes here only follow the line, so an "S" or "5" of the OCR is not judged again.
    /// </summary>
    private static void FixSectionSigns(List<OutputWord> words)
    {
        var fixes = SectionSignRules.Find(words.Select(w => new SectionWord(new string(w.Chars.ToArray()), w.U0, w.V0, w.U1, w.V1)).ToArray());
        foreach (var fix in fixes)
        {
            var word = words[fix.Word];
            if (word.IsFromLayer || word.Chars[fix.Start] is '$' or 'g' || fix.Replacement == "1")
            {
                word.Replace(fix);
            }
        }
    }

    /// <summary>
    /// Windows OCR has no section sign, so where it read a look-alike ("S", "55") and the layer has "§" at the same place,
    /// the layer is right.
    /// </summary>
    private static void TakeSectionSigns(PageText text, List<LayerWord> layerWords, List<FrameWord> ocr)
    {
        foreach (var layerWord in layerWords)
        {
            var sign = new string(layerWord.Chars.Select(i => text.Text[i]).ToArray());
            if (layerWord.Rotated || !SectionSignRules.IsSectionSign(sign))
            {
                continue;
            }

            var u = (layerWord.U0 + layerWord.U1) / 2;
            var k = ocr.FindIndex(w => u >= w.U0 && u <= w.U1 && layerWord.CenterV >= w.V0 && layerWord.CenterV <= w.V1);
            if (k >= 0 && SectionSignRules.CanBeSign(ocr[k].Text))
            {
                ocr[k] = ocr[k] with { Text = sign };
            }
        }
    }

    /// <summary>
    /// OCR words in the reading frame of the page. Words of one OCR line share the line's vertical extent (union of
    /// its word boxes) unless that is much taller than its typical word (skewed scans). Noise lines are dropped.
    /// </summary>
    private static List<FrameWord> ToFrame(IReadOnlyList<OcrWord> words, TextOrientation orientation, SizeD displaySize)
    {
        // Upright coordinates are reading-frame coordinates relative to the frame origin of the displayed page.
        var (originU, originV, _, _) = ReadingFrame.ToFrame(orientation, new CharBox(0, 0, (float)displaySize.Width, (float)displaySize.Height));
        var result = new List<FrameWord>(words.Count);
        foreach (var line in words.Where(w => !w.Box.IsEmpty && w.Text.Trim().Length > 0).GroupBy(w => w.Line))
        {
            var lineWords = line.ToList();
            if (lineWords.Count == 1 && lineWords[0].Text.Trim() is { Length: 1 } single && !char.IsDigit(single[0]))
            {
                continue; // a lone mark or speck
            }

            var top = lineWords.Min(w => w.Box.Top);
            var bottom = lineWords.Max(w => w.Box.Bottom);
            var heights = lineWords.Select(w => w.Box.Height).Order().ToList();
            var shared = bottom - top <= 1.6 * heights[heights.Count / 2];
            foreach (var w in lineWords)
            {
                var (t, b) = shared ? (top, bottom) : (w.Box.Top, w.Box.Bottom);
                result.Add(new FrameWord(w.Text.Trim(), w.Box.Left + originU, t + originV, w.Box.Right + originU, b + originV));
            }
        }

        return result;
    }

    /// <summary>
    /// Layer words to keep, in content order: rotated text; and uncovered words that are real words (at least
    /// <see cref="MinSeedLetters"/> letters or digits) or lie next to OCR text or to another kept word on their line
    /// (closure over <see cref="TextLayoutOptions.OcrNeighborGapFactor"/>).
    /// </summary>
    private static List<LayerWord> KeptLayerWords(PageText text, List<LayerWord> words, List<FrameWord> ocr)
    {
        var options = text.Options;
        var kept = new bool[words.Count];
        var anchors = new List<FrameWord>(ocr);
        var candidates = new List<int>();
        for (var k = 0; k < words.Count; k++)
        {
            var w = words[k];
            if (w.Rotated)
            {
                kept[k] = true;
            }
            else if (Coverage(ocr, w.U0, w.U1, w.CenterV) < options.OcrCoverageRatio)
            {
                candidates.Add(k);
                if (w.Chars.Count(i => char.IsLetterOrDigit(text.Text[i])) >= MinSeedLetters)
                {
                    kept[k] = true;
                    anchors.Add(w.ToFrameWord());
                }
            }
        }

        // Neighbours of kept text join until nothing changes (a few rounds at most).
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var k in candidates)
            {
                var w = words[k];
                if (!kept[k] && NearestGap(anchors, w.U0, w.U1, w.CenterV) <= options.OcrNeighborGapFactor * Math.Max(w.V1 - w.V0, 1))
                {
                    kept[k] = true;
                    anchors.Add(w.ToFrameWord());
                    changed = true;
                }
            }
        }

        return words.Where((_, k) => kept[k]).ToList();
    }

    /// <summary>
    /// Words of the layer: runs of visible characters in content order, split at spaces, generated characters and
    /// jumps in position. Excluded characters (watermarks, duplicates) are left out.
    /// </summary>
    private static List<LayerWord> LayerWords(PageText text, TextOrientation orientation)
    {
        var result = new List<LayerWord>();
        LayerWord? current = null;
        for (var i = 0; i < text.Length; i++)
        {
            var b = text.Boxes[i];
            if (!b.HasBox || text.Metrics[i].IsGenerated || text.Classes[i].IsExcluded() || char.IsWhiteSpace(text.Text[i]))
            {
                current = null;
                continue;
            }

            var rotated = text.Classes[i] == CharClassification.Rotated;
            var (u0, v0, u1, v1) = ReadingFrame.ToFrame(orientation, b);
            if (current is not null)
            {
                var height = Math.Max(current.V1 - current.V0, 1);
                var jump = u0 - current.U1 > 0.5 * height || Math.Abs(((v0 + v1) / 2) - ((current.V0 + current.V1) / 2)) > 0.5 * height;
                if (jump || rotated != current.Rotated)
                {
                    current = null;
                }
            }

            if (current is null)
            {
                current = new LayerWord(rotated) { U0 = u0, V0 = v0, U1 = u1, V1 = v1 };
                result.Add(current);
            }

            current.Chars.Add(i);
            current.U0 = Math.Min(current.U0, u0);
            current.U1 = Math.Max(current.U1, u1);
            current.V0 = Math.Min(current.V0, v0);
            current.V1 = Math.Max(current.V1, v1);
        }

        return result;
    }

    /// <summary>Share of [u0, u1] covered by OCR words whose vertical extent contains <paramref name="v"/>.</summary>
    private static double Coverage(List<FrameWord> ocr, double u0, double u1, double v)
    {
        if (u1 <= u0)
        {
            return 1;
        }

        var spans = ocr.Where(w => v >= w.V0 && v <= w.V1)
            .Select(w => (A: Math.Max(u0, w.U0), B: Math.Min(u1, w.U1)))
            .Where(s => s.B > s.A)
            .OrderBy(s => s.A)
            .ToList();
        var covered = 0.0;
        var end = double.MinValue;
        foreach (var (a, b) in spans)
        {
            var start = Math.Max(a, end);
            if (b > start)
            {
                covered += b - start;
            }

            end = Math.Max(end, b);
        }

        return covered / (u1 - u0);
    }

    /// <summary>Horizontal gap to the nearest OCR word on the same line; infinity if the line has none.</summary>
    private static double NearestGap(List<FrameWord> ocr, double u0, double u1, double v)
    {
        var best = double.PositiveInfinity;
        foreach (var w in ocr)
        {
            if (v >= w.V0 && v <= w.V1)
            {
                var gap = w.U0 >= u1 ? w.U0 - u1 : u0 >= w.U1 ? u0 - w.U1 : 0;
                best = Math.Min(best, gap);
            }
        }

        return best;
    }

    /// <summary>
    /// Splits [u0, u1] into one box per character (edges[i]..edges[i + 1]). OCR only delivers word boxes; punctuation
    /// counts half as wide as other characters, which keeps the split close to the real glyph positions.
    /// </summary>
    private static double[] CharEdges(string letters, double u0, double u1)
    {
        static double Weight(char c) => char.IsPunctuation(c) ? 0.5 : 1;
        var total = letters.Sum(Weight);
        var edges = new double[letters.Length + 1];
        edges[0] = u0;
        var sum = 0.0;
        for (var i = 0; i < letters.Length; i++)
        {
            sum += Weight(letters[i]);
            edges[i + 1] = u0 + ((u1 - u0) * sum / total);
        }

        edges[^1] = u1;
        return edges;
    }

    /// <summary>A word of the result: its characters with boxes and metrics, and its frame bounds.</summary>
    private sealed class OutputWord(double u0, double v0, double u1, double v1)
    {
        public double U0 { get; } = u0;

        public double V0 { get; } = v0;

        public double U1 { get; } = u1;

        public double V1 { get; } = v1;

        /// <summary>Kept from the text layer of the file, not read by the own OCR.</summary>
        public bool IsFromLayer { get; init; }

        public List<char> Chars { get; } = new();

        public List<CharBox> Boxes { get; } = new();

        public List<CharMetrics> Metrics { get; } = new();

        /// <summary>Applies a correction; the last correct character takes the place of all remaining wrong ones.</summary>
        public void Replace(SectionSignFix fix)
        {
            for (var i = 0; i < fix.Replacement.Length; i++)
            {
                Chars[fix.Start + i] = fix.Replacement[i];
            }

            var last = fix.Start + fix.Replacement.Length - 1;
            var extra = fix.Length - fix.Replacement.Length;
            if (extra > 0)
            {
                var (a, b) = (Boxes[last], Boxes[last + extra]);
                Boxes[last] = new CharBox(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
                Chars.RemoveRange(last + 1, extra);
                Boxes.RemoveRange(last + 1, extra);
                Metrics.RemoveRange(last + 1, extra);
            }
        }

        public void Add(char c, CharBox box, CharMetrics metrics)
        {
            Chars.Add(c);
            Boxes.Add(box);
            Metrics.Add(metrics);
        }
    }

    /// <summary>An OCR word in the reading frame.</summary>
    private sealed record FrameWord(string Text, double U0, double V0, double U1, double V1);

    /// <summary>A word of the PDF's text layer: its character indices and frame bounds.</summary>
    private sealed class LayerWord(bool rotated)
    {
        public bool Rotated { get; } = rotated;

        public List<int> Chars { get; } = new();

        public double U0 { get; set; }

        public double V0 { get; set; }

        public double U1 { get; set; }

        public double V1 { get; set; }

        public double CenterV => (V0 + V1) / 2;

        public FrameWord ToFrameWord() => new(string.Empty, U0, V0, U1, V1);
    }
}
