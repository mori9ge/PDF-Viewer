namespace PdfViewer.Core.Text;

/// <summary>
/// Decides for each pair of consecutive lines whether the second continues the paragraph of the first, so copied
/// text only breaks at real paragraph ends (pure geometry, computed once per page).
/// <para>
/// Line B continues line A when all of these hold:
/// <list type="bullet">
/// <item>same stream, different rows, and B's row is not split into several parts (tables, margin labels; A may be
/// the text part after a margin label);</item>
/// <item>no extra vertical space: the distance of their centers is at most
/// <see cref="TextLayoutOptions.ParagraphPitchFactor"/> × the stream's typical line pitch;</item>
/// <item>B is not indented by more than <see cref="TextLayoutOptions.ParagraphIndentFactor"/> line heights, and does
/// not start more than 4 line heights left of A (A would be a first-line indent at most);</item>
/// <item>A is full: B's first word would not have fit at A's end before the right edge of the text around them
/// (the longest of the neighbouring lines). A line that ends early (last line of a paragraph, heading, list entry)
/// therefore ends its paragraph, in justified and ragged text alike.</item>
/// </list>
/// </para>
/// </summary>
internal static class ParagraphDetector
{
    private const int MarginWindow = 3;

    /// <returns>Per line: true if the next line continues its paragraph (last entry always false).</returns>
    /// <param name="lines">Lines of the page in reading order.</param>
    /// <param name="charAt">Character at a reading position.</param>
    /// <param name="options">Thresholds.</param>
    public static bool[] Compute(IReadOnlyList<TextLine> lines, Func<int, char> charAt, TextLayoutOptions options)
    {
        var n = lines.Count;
        var joins = new bool[n];
        if (n < 2)
        {
            return joins;
        }

        // Rows split into several lines (same stream and row) never join.
        var parts = new Dictionary<(int Stream, int Row), int>();
        foreach (var l in lines)
        {
            parts[(l.StreamIndex, l.Row)] = parts.GetValueOrDefault((l.StreamIndex, l.Row)) + 1;
        }

        bool Single(TextLine l) => parts[(l.StreamIndex, l.Row)] == 1;
        var pitch = TypicalPitch(lines, Single);

        for (var i = 0; i + 1 < n; i++)
        {
            var a = lines[i];
            var b = lines[i + 1];
            // A may be the last part of a split row ("Problem:" + text): its text part continues below. B must be a
            // whole row; a row starting with a margin label ("Beispiel:" + text) starts a new line. A paragraph never
            // continues into another block (the next column, a footer).
            if (a.StreamIndex != b.StreamIndex || a.Block != b.Block || a.Row == b.Row || !Single(b) || a.U0.Length == 0 || b.U0.Length == 0)
            {
                continue;
            }

            var height = Math.Max(Math.Max(a.Height, b.Height), 1);
            var distance = b.CenterV - a.CenterV;
            var typical = pitch.TryGetValue(a.StreamIndex, out var p) ? p : 1.2 * height;
            if (distance <= 0 || distance > options.ParagraphPitchFactor * typical || distance > 2.5 * height)
            {
                continue;
            }

            // B indented: a new paragraph. B far left of A (A is a label or logo text at the right): unrelated.
            if (b.UMin - a.UMin > options.ParagraphIndentFactor * height || a.UMin - b.UMin > 4 * height)
            {
                continue;
            }

            // Right edge of the text block around A and B.
            var right = double.MinValue;
            for (var k = Math.Max(0, i - MarginWindow); k <= Math.Min(n - 1, i + 1 + MarginWindow); k++)
            {
                var l = lines[k];
                if (l.StreamIndex == a.StreamIndex && l.Block == a.Block && Single(l) && l.U0.Length > 0)
                {
                    right = Math.Max(right, l.UMax);
                }
            }

            var space = 0.25 * height;
            if (a.UMax + space + FirstWordWidth(b, charAt, options) < right)
            {
                continue; // B's first word would have fit on A: the break is intended
            }

            joins[i] = true;
        }

        return joins;
    }

    /// <summary>Median distance between the centers of consecutive single-part rows, per stream.</summary>
    private static Dictionary<int, double> TypicalPitch(IReadOnlyList<TextLine> lines, Func<TextLine, bool> single)
    {
        var pitches = new Dictionary<int, List<double>>();
        for (var i = 0; i + 1 < lines.Count; i++)
        {
            var a = lines[i];
            var b = lines[i + 1];
            var d = b.CenterV - a.CenterV;
            if (a.StreamIndex == b.StreamIndex && a.Block == b.Block && a.Row != b.Row && single(a) && single(b) && d > 0 && d <= 3 * Math.Max(a.Height, 1))
            {
                if (!pitches.TryGetValue(a.StreamIndex, out var list))
                {
                    pitches[a.StreamIndex] = list = new List<double>();
                }

                list.Add(d);
            }
        }

        return pitches.ToDictionary(kv => kv.Key, kv =>
        {
            kv.Value.Sort();
            return kv.Value[kv.Value.Count / 2];
        });
    }

    /// <summary>Extent along the line of its first word (up to the first space or visible gap).</summary>
    private static double FirstWordWidth(TextLine line, Func<int, char> charAt, TextLayoutOptions options)
    {
        var gapLimit = options.SpaceGapFactor * Math.Max(line.Height, 1);
        var end = line.U1[0];
        for (var k = 0; k + 1 < line.BoxedPositions.Length; k++)
        {
            if (char.IsWhiteSpace(charAt(line.BoxedPositions[k])))
            {
                break;
            }

            end = line.U1[k];

            // A space between two boxed characters (generated or real) or a visible gap ends the word.
            var spaceBetween = false;
            for (var p = line.BoxedPositions[k] + 1; p < line.BoxedPositions[k + 1]; p++)
            {
                spaceBetween |= char.IsWhiteSpace(charAt(p));
            }

            if (spaceBetween || line.U0[k + 1] - line.U1[k] > gapLimit || char.IsWhiteSpace(charAt(line.BoxedPositions[k + 1])))
            {
                break;
            }

            end = line.U1[k + 1];
        }

        return end - line.U0[0];
    }
}
