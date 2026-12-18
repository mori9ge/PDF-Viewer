namespace PdfViewer.Core.Text;

/// <summary>Result of <see cref="TextLayoutBuilder.Build"/>.</summary>
internal sealed record TextLayout(
    CharClassification[] Classes,
    TextLine[] Lines,
    TextFlow[] Streams,
    int[] ReadingOrder,
    int[] Rank,
    int ExcludedStart);

/// <summary>
/// Classifies characters, splits them into text streams and builds lines and the reading order per stream.
/// Runs once per page on a worker thread.
/// <para>
/// Algorithm per stream: transform the boxes into the stream's reading frame, take the median character height H,
/// sort by vertical center and cluster greedily: a character joins the current line if its center is within
/// <see cref="TextLayoutOptions.LineCenterTolerance"/> × H of the line's reference center (mean of its regular
/// characters). Unlike the former overlap rule, a single huge box can therefore never merge lines: band and
/// reference only come from characters up to <see cref="TextLayoutOptions.LineBandOutlierFactor"/> × H.
/// Lines are sorted by their reference center, characters within a line along the reading direction. Before that,
/// <see cref="ColumnDetector"/> splits a stream with text columns into blocks (columns left to right, text across them
/// above and below), and every block gets its own lines; a stream without columns is one block.
/// </para>
/// <para>
/// Characters without a box (generated spaces and line breaks) are attached after their preceding positioned
/// character in content order, so they stay where PDFium put them. Decorative characters and duplicates (and
/// what is attached to them) form the excluded range after all streams: they stay in the model but are never hit,
/// selected or copied.
/// </para>
/// </summary>
internal static class TextLayoutBuilder
{
    public static TextOrientation DetectOrientation(CharBox[] boxes)
    {
        Span<int> votes = stackalloc int[4]; // +x, +y, -x, -y
        var prev = -1;
        for (var i = 0; i < boxes.Length; i++)
        {
            var b = boxes[i];
            if (!b.HasBox)
            {
                continue;
            }

            if (prev >= 0)
            {
                var a = boxes[prev];
                var size = Math.Max(Math.Max(a.Width, a.Height), Math.Max(b.Width, b.Height));
                var dx = ((b.Left + b.Right) - (a.Left + a.Right)) / 2;
                var dy = ((b.Top + b.Bottom) - (a.Top + a.Bottom)) / 2;
                var adx = Math.Abs(dx);
                var ady = Math.Abs(dy);

                // Only same-line neighbours vote: clear step along one axis, nearly none on the other.
                if (size > 0 && Math.Max(adx, ady) < 2 * size && Math.Min(adx, ady) < 0.25 * size && Math.Max(adx, ady) > 0.05 * size)
                {
                    var idx = adx >= ady ? (dx > 0 ? 0 : 2) : (dy > 0 ? 1 : 3);
                    votes[idx]++;
                }
            }

            prev = i;
        }

        var best = 0;
        for (var i = 1; i < 4; i++)
        {
            if (votes[i] > votes[best])
            {
                best = i;
            }
        }

        return (TextOrientation)(best * 90);
    }

    public static TextLayout Build(string text, CharBox[] boxes, CharMetrics[] metrics, TextLayoutOptions options)
    {
        var n = text.Length;
        var (classes, buckets, mainBucket) = TextClassifier.Classify(text, boxes, metrics, options);

        // 1. Characters without box follow their preceding positioned character (content order).
        var attachAfter = new Dictionary<int, List<int>>();
        var leading = new List<int>();
        var lastBoxed = -1;
        for (var i = 0; i < n; i++)
        {
            if (buckets[i] >= 0)
            {
                lastBoxed = i;
            }
            else if (lastBoxed < 0)
            {
                leading.Add(i);
            }
            else
            {
                if (!attachAfter.TryGetValue(lastBoxed, out var list))
                {
                    attachAfter[lastBoxed] = list = new List<int>();
                }

                list.Add(i);
            }

            // Generated characters share the classification of the character they belong to.
            if (buckets[i] < 0 && lastBoxed >= 0)
            {
                classes[i] = classes[lastBoxed];
            }
        }

        // 2. Streams: positioned, non-excluded characters grouped by orientation bucket; main stream first.
        var groups = new Dictionary<int, List<int>>();
        for (var i = 0; i < n; i++)
        {
            if (buckets[i] >= 0 && !classes[i].IsExcluded())
            {
                if (!groups.TryGetValue(buckets[i], out var g))
                {
                    groups[buckets[i]] = g = new List<int>();
                }

                g.Add(i);
            }
        }

        var streamBuckets = groups.Keys
            .OrderBy(b => b == mainBucket ? 0 : 1)
            .ThenByDescending(b => groups[b].Count)
            .ThenBy(b => b)
            .ToList();

        // 3. Emit lines stream by stream; leftover characters form the excluded range.
        var order = new int[n];
        var emitted = new bool[n];
        var pos = 0;
        var lines = new List<TextLine>();
        var streams = new List<TextFlow>();

        // Streams to emit: per orientation bucket its lines; margin labels of the main bucket form their own stream
        // right after the main stream (see SplitMarginLabels).
        var plans = new List<(TextOrientation Orientation, bool OtherAngle, List<Segment> Rows)>();
        foreach (var bucket in streamBuckets)
        {
            var orientation = TextClassifier.OrientationOf(bucket);
            var other = bucket >= TextClassifier.OtherAngleOffset;
            var rules = new List<int>();
            var segments = BuildBlocks(text, boxes, groups[bucket], orientation, options, rules); // segments = lines
            foreach (var r in rules)
            {
                // Table rules between columns are no text: excluded, with what is attached to them.
                classes[r] = CharClassification.TableRule;
                foreach (var t in attachAfter.GetValueOrDefault(r) ?? new List<int>())
                {
                    classes[t] = CharClassification.TableRule;
                }
            }

            if (bucket == mainBucket)
            {
                var (body, labels) = SplitMarginLabels(text, boxes, segments, orientation, options);
                plans.Add((orientation, other, body));
                if (labels.Count > 0)
                {
                    plans.Add((orientation, other, labels));
                }
            }
            else
            {
                plans.Add((orientation, other, segments));
            }
        }

        for (var si = 0; si < plans.Count; si++)
        {
            var (orientation, otherAngle, rows) = plans[si];
            var streamStart = pos;
            var firstLine = lines.Count;
            var centers = new double[rows.Count];
            for (var r = 0; r < rows.Count; r++)
            {
                var row = rows[r];
                var start = pos;
                if (si == 0 && r == 0)
                {
                    foreach (var c in leading)
                    {
                        order[pos++] = c;
                        emitted[c] = true;
                    }
                }

                var count = row.Members.Count;
                var boxedPositions = new int[count];
                var lu0 = new double[count];
                var lu1 = new double[count];
                for (var k = 0; k < count; k++)
                {
                    var c = row.Members[k];
                    var (u0, _, u1, _) = ReadingFrame.ToFrame(orientation, boxes[c]);
                    boxedPositions[k] = pos;
                    lu0[k] = u0;
                    lu1[k] = u1;
                    order[pos++] = c;
                    emitted[c] = true;
                    if (attachAfter.TryGetValue(c, out var trailing))
                    {
                        foreach (var t in trailing)
                        {
                            order[pos++] = t;
                            emitted[t] = true;
                        }
                    }
                }

                var bounds = ReadingFrame.ToDisplay(orientation, lu0.Min(), row.V0, lu1.Max(), row.V1);
                lines.Add(new TextLine(start, pos, si, row.Row, orientation, row.V0, row.V1, boxedPositions, lu0, lu1, bounds) { Block = row.Block });
                centers[r] = (row.V0 + row.V1) / 2;
            }

            var blocks = Blocks(lines, firstLine);
            streams.Add(new TextFlow(si, orientation, otherAngle, streamStart, pos, firstLine, rows.Count, rows.Sum(r => r.Members.Count), centers, blocks));
        }

        var excludedStart = pos;
        for (var i = 0; i < n; i++)
        {
            if (!emitted[i])
            {
                order[pos++] = i;
            }
        }

        var rank = new int[n];
        for (var p = 0; p < n; p++)
        {
            rank[order[p]] = p;
        }

        return new TextLayout(classes, lines.ToArray(), streams.ToArray(), order, rank, excludedStart);
    }

    /// <summary>
    /// Lines of one stream: the characters are split into blocks (columns and the blocks around them, see
    /// <see cref="ColumnDetector"/>), each block gets its own rows. Without columns this is one block, the whole stream.
    /// Rows are numbered through the stream, so lines of different blocks never share a row.
    /// </summary>
    private static List<Segment> BuildBlocks(string text, CharBox[] boxes, List<int> members, TextOrientation orientation, TextLayoutOptions options, List<int> rules)
    {
        var heights = new List<double>(members.Count);
        foreach (var i in members)
        {
            var (_, v0, _, v1) = ReadingFrame.ToFrame(orientation, boxes[i]);
            if (!char.IsWhiteSpace(text[i]) && v1 > v0)
            {
                heights.Add(v1 - v0);
            }
        }

        heights.Sort();
        var medianHeight = heights.Count > 0 ? heights[heights.Count / 2] : 1;
        var blocks = ColumnDetector.Split(text, boxes, members, orientation, medianHeight, options, rules);
        var segments = new List<Segment>();
        var rowOffset = 0;
        for (var b = 0; b < blocks.Count; b++)
        {
            rowOffset += BuildRows(text, boxes, blocks[b], orientation, options, medianHeight, b, rowOffset, segments);
        }

        return segments;
    }

    /// <summary>
    /// Clusters the characters of one block into rows (see class remarks), sorted top to bottom, and splits rows at
    /// very large gaps into separate lines (segments), appended to <paramref name="segments"/>.
    /// </summary>
    /// <returns>The number of rows.</returns>
    private static int BuildRows(string text, CharBox[] boxes, List<int> members, TextOrientation orientation, TextLayoutOptions options, double medianHeight, int block, int rowOffset, List<Segment> segments)
    {
        var count = members.Count;
        var v0 = new double[count];
        var v1 = new double[count];
        var u0 = new double[count];
        var u1 = new double[count];
        for (var k = 0; k < count; k++)
        {
            (u0[k], v0[k], u1[k], v1[k]) = ReadingFrame.ToFrame(orientation, boxes[members[k]]);
        }

        var tolerance = options.LineCenterTolerance * medianHeight;
        var outlier = options.LineBandOutlierFactor * medianHeight;

        // Top to bottom, then along the line. Characters with the same center and start (ties of the former comparison)
        // join the same row in any order with the same result, so the index as last key changes nothing.
        var sorted = Enumerable.Range(0, count).ToArray();
        KeySort.Sort(sorted, k => v0[k] + v1[k], k => u0[k], k => k);

        var rows = new List<Row>();
        foreach (var k in sorted)
        {
            var center = (v0[k] + v1[k]) / 2;
            var row = rows.Count > 0 ? rows[^1] : null;
            if (row is null || Math.Abs(center - row.Reference) > tolerance)
            {
                row = new Row();
                rows.Add(row);
            }

            var i = members[k];
            var height = v1[k] - v0[k];
            var regular = !char.IsWhiteSpace(text[i]) && height > 0 && height <= outlier;
            row.Add(k, v0[k], v1[k], center, regular);
        }

        rows.Sort((a, b) => a.Reference.CompareTo(b.Reference));

        // Band per row: median edges of its regular characters (OCR layers give every word its own font size, so the
        // union of all boxes would reach into the neighbouring lines). Then neighbouring bands never overlap.
        var bands = rows.Select(r => r.Band()).ToArray();
        for (var r = 1; r < bands.Length; r++)
        {
            if (bands[r].V0 < bands[r - 1].V1)
            {
                var mid = (bands[r].V0 + bands[r - 1].V1) / 2;
                bands[r - 1] = (bands[r - 1].V0, Math.Max(bands[r - 1].V0, mid));
                bands[r] = (Math.Min(bands[r].V1, mid), bands[r].V1);
            }
        }

        // Rows are split at very large gaps (margin notes, labels far left, distant columns) into separate lines.
        var splitGap = options.RowSplitGapFactor * medianHeight;
        for (var r = 0; r < rows.Count; r++)
        {
            var ks = rows[r].Members.ToArray();
            KeySort.Sort(ks, k => u0[k], k => members[k], k => k);

            var current = new List<int>();
            var reach = double.MinValue;
            foreach (var k in ks)
            {
                if (current.Count > 0 && u0[k] - reach > splitGap)
                {
                    segments.Add(new Segment(current, bands[r].V0, bands[r].V1, rowOffset + r, block));
                    current = new List<int>();
                    reach = double.MinValue;
                }

                current.Add(members[k]);
                reach = Math.Max(reach, u1[k]);
            }

            segments.Add(new Segment(current, bands[r].V0, bands[r].V1, rowOffset + r, block));
        }

        return rows.Count;
    }

    /// <summary>Blocks of a stream's lines (runs of consecutive lines of one block) with their extent in the reading frame.</summary>
    private static TextBlock[] Blocks(List<TextLine> lines, int firstLine)
    {
        var blocks = new List<TextBlock>();
        for (var i = firstLine; i < lines.Count;)
        {
            var block = lines[i].Block;
            double u0 = double.MaxValue, v0 = double.MaxValue, u1 = double.MinValue, v1 = double.MinValue;
            var start = i;
            for (; i < lines.Count && lines[i].Block == block; i++)
            {
                var l = lines[i];
                u0 = Math.Min(u0, l.UMin);
                u1 = Math.Max(u1, l.UMax);
                v0 = Math.Min(v0, l.V0);
                v1 = Math.Max(v1, l.V1);
            }

            blocks.Add(new TextBlock(start - firstLine, i - start, u0, v0, u1, v1));
        }

        return blocks.ToArray();
    }

    /// <summary>
    /// Separates margin labels from the running text: short captions in a box or column left of the text ("Lösung:",
    /// "Beispiel:", "Problem 3:") that would otherwise land in the middle of a paragraph in reading order.
    /// <para>
    /// The text column's left edge is where most characters' lines start (the densest window of one line height over
    /// the segments' starts, weighted by characters, with at least <see cref="MinBodyLines"/> lines). A label is a
    /// line (segment) that ends at least one line height left of that edge, has at most
    /// <see cref="TextLayoutOptions.MarginLabelMaxChars"/> visible characters and is at most
    /// <see cref="TextLayoutOptions.MarginLabelMaxWidth"/> of the typical text line wide. If labels would make up more
    /// than 10 % of the characters (a real column, two-column layout) or stand next to more than every fourth line of
    /// the text column (the first column of a table), nothing is split.
    /// </para>
    /// </summary>
    private static (List<Segment> Body, List<Segment> Labels) SplitMarginLabels(string text, CharBox[] boxes, List<Segment> segments, TextOrientation orientation, TextLayoutOptions options)
    {
        var none = (segments, new List<Segment>());
        if (segments.Count < MinBodyLines || options.MarginLabelMaxChars <= 0)
        {
            return none;
        }

        var info = segments.Select(s =>
        {
            double u0 = double.MaxValue, u1 = double.MinValue;
            var visible = 0;
            foreach (var c in s.Members)
            {
                var (a, _, b, _) = ReadingFrame.ToFrame(orientation, boxes[c]);
                u0 = Math.Min(u0, a);
                u1 = Math.Max(u1, b);
                if (!char.IsWhiteSpace(text[c]))
                {
                    visible++;
                }
            }

            return (U0: u0, U1: u1, Visible: visible);
        }).ToArray();

        var heights = segments.Select(s => s.V1 - s.V0).Where(h => h > 0).Order().ToList();
        if (heights.Count == 0)
        {
            return none;
        }

        var h = heights[heights.Count / 2];

        // Densest start window: the left edge of the text column.
        var starts = Enumerable.Range(0, segments.Count).OrderBy(i => info[i].U0).ToArray();
        int bestFirst = 0, bestLast = -1, bestWeight = -1;
        for (int first = 0, last = 0, weight = 0; first < starts.Length; first++)
        {
            while (last < starts.Length && info[starts[last]].U0 - info[starts[first]].U0 <= h)
            {
                weight += info[starts[last]].Visible;
                last++;
            }

            if (weight > bestWeight)
            {
                (bestFirst, bestLast, bestWeight) = (first, last - 1, weight);
            }

            weight -= info[starts[first]].Visible;
        }

        if (bestLast - bestFirst + 1 < MinBodyLines)
        {
            return none;
        }

        var bodyLeft = info[starts[bestFirst]].U0;
        var widths = Enumerable.Range(bestFirst, bestLast - bestFirst + 1).Select(k => info[starts[k]].U1 - info[starts[k]].U0).Order().ToList();
        var bodyWidth = widths[widths.Count / 2];

        var isLabel = new bool[segments.Count];
        var labelChars = 0;
        for (var i = 0; i < segments.Count; i++)
        {
            var (u0, u1, visible) = info[i];
            if (u1 < bodyLeft - h && visible > 0 && visible <= options.MarginLabelMaxChars && u1 - u0 <= options.MarginLabelMaxWidth * bodyWidth)
            {
                isLabel[i] = true;
                labelChars += visible;
            }
        }

        // Labels are sparse: a cell next to nearly every line is a table column, a long one a real text column.
        var total = info.Sum(x => x.Visible);
        var labelCount = isLabel.Count(l => l);
        var bodyLines = bestLast - bestFirst + 1;
        if (labelChars == 0 || labelChars > 0.1 * total || labelCount * 4 > bodyLines)
        {
            return none;
        }

        return (
            segments.Where((_, i) => !isLabel[i]).ToList(),
            segments.Where((_, i) => isLabel[i]).ToList());
    }

    /// <summary>A text column needs at least this many lines starting at its left edge before labels are split off.</summary>
    private const int MinBodyLines = 5;

    /// <summary>One line: characters (indices into the text) along the reading direction, the band across it, its row and block.</summary>
    private sealed record Segment(List<int> Members, double V0, double V1, int Row, int Block);

    private sealed class Row
    {
        private readonly List<double> _regularV0 = new();
        private readonly List<double> _regularV1 = new();
        private double _centerSum;
        private double _allCenterSum;
        private double _allV0 = double.MaxValue;
        private double _allV1 = double.MinValue;

        /// <summary>Indices into the stream's member list.</summary>
        public List<int> Members { get; } = new();

        /// <summary>Mean center of the regular characters (all characters while there is no regular one).</summary>
        public double Reference => _regularV0.Count > 0 ? _centerSum / _regularV0.Count : _allCenterSum / Math.Max(1, Members.Count);

        public void Add(int member, double v0, double v1, double center, bool regular)
        {
            Members.Add(member);
            _allCenterSum += center;
            _allV0 = Math.Min(_allV0, v0);
            _allV1 = Math.Max(_allV1, v1);
            if (regular)
            {
                _centerSum += center;
                _regularV0.Add(v0);
                _regularV1.Add(v1);
            }
        }

        /// <summary>Median top and bottom of the regular characters; without any, the union of all boxes.</summary>
        public (double V0, double V1) Band()
        {
            if (_regularV0.Count == 0)
            {
                return (_allV0, _allV1);
            }

            _regularV0.Sort();
            _regularV1.Sort();
            return (Median(_regularV0), Median(_regularV1));
        }

        private static double Median(List<double> sorted) =>
            sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[(sorted.Count / 2) - 1] + sorted[sorted.Count / 2]) / 2;
    }
}
