namespace PdfViewer.Core.Text;

/// <summary>
/// Applies <see cref="SectionSignRules"/> to the two sources of text on a scanned page (decision 157): the characters of
/// the file's text layer (<see cref="Correct(RawPageText)"/>, before any layout, so selection, copying, the search index and
/// provisional search text all see the same characters) and the words of the own OCR (<see cref="Correct(IReadOnlyList{OcrWord})"/>).
/// Only the text in memory changes, never the file. A correction keeps the place on the page: "§" takes the box of the
/// character it replaces, and where several characters stand for one sign, their boxes are joined.
/// </summary>
public static class SectionSignCorrector
{
    /// <summary>Characters whose angle differs more than this from the main text are not part of a line (margin notes).</summary>
    private const double AngleTolerance = 10;

    /// <summary>
    /// The text layer of a scanned page with its misread section signs corrected; the same instance if there are none, or if
    /// the page is no scan: visible text is right as it is.
    /// </summary>
    public static RawPageText Correct(RawPageText raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (!raw.IsScanWithTextLayer || raw.Length == 0)
        {
            return raw;
        }

        var orientation = TextLayoutBuilder.DetectOrientation(raw.Boxes);
        var words = Words(raw, orientation, out var indices);
        var fixes = SectionSignRules.Find(words);
        if (fixes.Count == 0)
        {
            return raw;
        }

        var chars = raw.Text.ToCharArray();
        var boxes = (CharBox[])raw.Boxes.Clone();
        var removed = new bool[chars.Length];
        foreach (var fix in fixes)
        {
            var positions = indices[fix.Word];
            for (var r = 0; r < fix.Replacement.Length; r++)
            {
                // The wrong characters are shared out among the correct ones ("ssss" → "§§": two each).
                var from = fix.Start + (r * fix.Length / fix.Replacement.Length);
                var to = fix.Start + ((r + 1) * fix.Length / fix.Replacement.Length);
                var target = positions[from];
                chars[target] = fix.Replacement[r];
                for (var k = from + 1; k < to; k++)
                {
                    boxes[target] = Union(boxes[target], boxes[positions[k]]);
                    removed[positions[k]] = true;
                }
            }
        }

        if (!removed.Contains(true))
        {
            return raw with { Text = new string(chars), Boxes = boxes };
        }

        var kept = Enumerable.Range(0, chars.Length).Where(i => !removed[i]).ToArray();
        return raw with
        {
            Text = new string(kept.Select(i => chars[i]).ToArray()),
            Boxes = kept.Select(i => boxes[i]).ToArray(),
            Metrics = kept.Select(i => raw.Metrics[i]).ToArray(),
        };
    }

    /// <summary>
    /// The words of the own OCR with their section signs. Words that only stand for unread ink
    /// (<see cref="UnreadSignFinder"/>) and turned out to be none are dropped.
    /// </summary>
    public static IReadOnlyList<OcrWord> Correct(IReadOnlyList<OcrWord> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        var fixes = SectionSignRules.Find(words.Select(w => new SectionWord(w.Text, w.Box.Left, w.Box.Top, w.Box.Right, w.Box.Bottom, IsInkBox: true)).ToArray());
        var unread = words.Any(w => w.Text.Contains(SectionSignRules.Unread, StringComparison.Ordinal));
        if (fixes.Count == 0 && !unread)
        {
            return words;
        }

        var result = words.ToArray();
        foreach (var fix in fixes)
        {
            result[fix.Word] = result[fix.Word] with { Text = fix.Apply(result[fix.Word].Text) };
        }

        return unread ? result.Where(w => !w.Text.Contains(SectionSignRules.Unread, StringComparison.Ordinal)).ToArray() : result;
    }

    /// <summary>Words of the layer in content order: split at spaces, generated characters and jumps in position.</summary>
    private static List<SectionWord> Words(RawPageText raw, TextOrientation orientation, out List<int[]> indices)
    {
        var words = new List<SectionWord>();
        var all = new List<int[]>();
        var current = new List<int>();
        double u0 = 0, v0 = 0, u1 = 0, v1 = 0;

        void Close()
        {
            if (current.Count > 0)
            {
                words.Add(new SectionWord(new string(current.Select(i => raw.Text[i]).ToArray()), u0, v0, u1, v1));
                all.Add(current.ToArray());
                current.Clear();
            }
        }

        for (var i = 0; i < raw.Length; i++)
        {
            var box = raw.Boxes[i];
            if (!box.HasBox || raw.Metrics[i].IsGenerated || char.IsWhiteSpace(raw.Text[i]) || !ReadsAlong(raw.Metrics[i], orientation))
            {
                Close();
                continue;
            }

            var (a, t, b, d) = ReadingFrame.ToFrame(orientation, box);
            if (current.Count > 0)
            {
                var height = Math.Max(v1 - v0, 1);
                if (Math.Abs(a - u1) > 0.5 * height || Math.Abs(((t + d) / 2) - ((v0 + v1) / 2)) > 0.5 * height)
                {
                    Close();
                }
            }

            (u0, v0, u1, v1) = current.Count == 0 ? (a, t, b, d) : (Math.Min(u0, a), Math.Min(v0, t), Math.Max(u1, b), Math.Max(v1, d));
            current.Add(i);
        }

        Close();
        indices = all;
        return words;
    }

    private static bool ReadsAlong(CharMetrics metrics, TextOrientation orientation)
    {
        if (!metrics.HasAngle)
        {
            return true;
        }

        var difference = Math.Abs(metrics.Angle - (int)orientation) % 360;
        return Math.Min(difference, 360 - difference) <= AngleTolerance;
    }

    private static CharBox Union(CharBox a, CharBox b) =>
        new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
}
