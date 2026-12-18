namespace PdfViewer.Core.Text;

/// <summary>
/// Finds text columns in one text stream (decision 102), so lines, selection and copying follow the columns instead of
/// running across them. Pure geometry in the stream's reading frame, computed once per page.
/// <para>
/// Recursive XY-cut over the character boxes: a block is first split at <b>gutters</b>, vertical strips without any
/// character over the whole height of the block that are at least <see cref="TextLayoutOptions.ColumnGutterFactor"/>
/// median character heights wide. A vertical split is only kept if every part is a text column (or contains columns
/// itself): at least <see cref="TextLayoutOptions.ColumnMinChars"/> median character widths wide, at least
/// <see cref="TextLayoutOptions.ColumnMinLines"/> lines, and running text, i.e. most consecutive lines are full (the
/// first word of the next line would not have fit, see <see cref="TextLayoutOptions.ColumnFlowRatio"/>). Word gaps of
/// justified text never line up over a whole column, and table columns of short cells (numbers, labels, one entry per
/// line) fail these tests, so tables keep their rows.
/// </para>
/// <para>
/// Before that, text running across the columns is cut off: the block is divided into bands at horizontal gaps of at
/// least <see cref="TextLayoutOptions.ColumnBlockGapFactor"/> character heights, and every band whose ink lies in a
/// gutter of the largest band (a heading over a table, a footer, a paragraph between two column blocks) becomes a block
/// of its own; the bands in between stay together. Without a gutter over the whole block, the bands are searched
/// separately as a last resort. Such horizontal cuts are only kept if a part contains columns. Otherwise gutters take
/// precedence: columns are read one after the other, each from top to bottom, even if paragraph gaps happen to line up
/// across them. Vertical bar glyphs (OCR'd or typed table rules) do not block a gutter.
/// </para>
/// Without columns the whole stream is one block and the layout is exactly the one without this detection.
/// </summary>
internal static class ColumnDetector
{
    /// <summary>Nesting limit of the recursion (columns inside columns inside blocks).</summary>
    private const int MaxDepth = 8;

    /// <summary>Lines around a line that define the right edge of the text at it (as in <see cref="ParagraphDetector"/>).</summary>
    private const int EdgeWindow = 3;

    /// <summary>
    /// Splits the characters of one stream into blocks in reading order: columns left to right (along the reading
    /// direction), each top to bottom, with blocks above and below them in between. Returns
    /// <paramref name="members"/> itself as the only block if there are no columns.
    /// </summary>
    /// <param name="text">Page text.</param>
    /// <param name="boxes">Boxes of the page text.</param>
    /// <param name="members">Positioned characters of the stream (indices into the text).</param>
    /// <param name="orientation">Reading frame of the stream.</param>
    /// <param name="medianHeight">Median character height of the stream.</param>
    /// <param name="options">Thresholds.</param>
    /// <param name="rules">Receives vertical bar glyphs standing in an accepted gutter (table rules, no text): they are
    /// in no block and are excluded like decorative characters.</param>
    public static List<List<int>> Split(string text, CharBox[] boxes, List<int> members, TextOrientation orientation, double medianHeight, TextLayoutOptions options, List<int> rules)
    {
        var single = new List<List<int>> { members };
        if (options.ColumnMinChars <= 0 || options.ColumnMinLines < 1 || members.Count < 2 * options.ColumnMinChars * options.ColumnMinLines)
        {
            return single;
        }

        var g = new Geometry(text, boxes, members, orientation, medianHeight, options);
        if (g.InkCount == 0)
        {
            return single;
        }

        var root = g.Cut(Enumerable.Range(0, members.Count).ToArray(), 0);
        if (!root.HasColumns)
        {
            return single;
        }

        var blocks = new List<List<int>>();
        Collect(root, members, blocks, rules);
        return blocks;
    }

    private static void Collect(Node node, List<int> members, List<List<int>> blocks, List<int> rules)
    {
        if (node.Children is null)
        {
            blocks.Add(node.Items.Select(k => members[k]).ToList());
            return;
        }

        rules.AddRange(node.Rules.Select(k => members[k]));
        foreach (var child in node.Children)
        {
            Collect(child, members, blocks, rules);
        }
    }

    /// <summary>A block: a leaf, or its parts split at gutters (vertical) or at horizontal gaps.</summary>
    private sealed record Node(int[] Items, List<Node>? Children, bool Vertical)
    {
        /// <summary>Rule glyphs in the gutters of a vertical split (in no part).</summary>
        public IReadOnlyList<int> Rules { get; init; } = Array.Empty<int>();

        /// <summary>The block is split into columns somewhere inside.</summary>
        public bool HasColumns => Children is not null && (Vertical || Children.Any(c => c.HasColumns));
    }

    /// <summary>Frame geometry of the stream's characters (indexed like the member list).</summary>
    private sealed class Geometry
    {
        private readonly List<int> _members;
        private readonly double[] _u0;
        private readonly double[] _v0;
        private readonly double[] _u1;
        private readonly double[] _v1;
        private readonly bool[] _ink;
        private readonly bool[] _rule;
        private readonly double _height;
        private readonly double _minWidth;
        private readonly double _gutter;
        private readonly double _blockGap;
        private readonly TextLayoutOptions _options;

        public Geometry(string text, CharBox[] boxes, List<int> members, TextOrientation orientation, double medianHeight, TextLayoutOptions options)
        {
            _members = members;
            _options = options;
            var n = members.Count;
            _u0 = new double[n];
            _v0 = new double[n];
            _u1 = new double[n];
            _v1 = new double[n];
            _ink = new bool[n];
            _rule = new bool[n];
            var widths = new List<double>(n);
            for (var k = 0; k < n; k++)
            {
                var c = text[members[k]];
                (_u0[k], _v0[k], _u1[k], _v1[k]) = ReadingFrame.ToFrame(orientation, boxes[members[k]]);

                // Spaces and table rule glyphs never block a gutter.
                _rule[k] = IsRuleGlyph(c);
                _ink[k] = !char.IsWhiteSpace(c) && !_rule[k] && _u1[k] > _u0[k];
                if (_ink[k])
                {
                    InkCount++;
                    widths.Add(_u1[k] - _u0[k]);
                }
            }

            widths.Sort();
            var charWidth = widths.Count > 0 ? widths[widths.Count / 2] : 0;
            _height = Math.Max(medianHeight, 1e-6);
            _minWidth = options.ColumnMinChars * charWidth;
            _gutter = options.ColumnGutterFactor * _height;
            _blockGap = options.ColumnBlockGapFactor * _height;
        }

        public int InkCount { get; }

        public Node Cut(int[] items, int depth)
        {
            var leaf = new Node(items, null, false);
            if (depth >= MaxDepth)
            {
                return leaf;
            }

            // 1. Text across the columns (a heading over a table, a footer, a paragraph between two column blocks) is cut
            // off first: bands, separated by horizontal gaps, whose ink crosses a gutter of the largest band.
            var bands = SplitAtGaps(items, vertical: false, _blockGap);
            if (bands.Count > 1)
            {
                var largest = bands.MaxBy(b => b.Length)!;
                var gutters = Gaps(largest, vertical: true, _gutter);
                if (gutters.Count > 0)
                {
                    var groups = new List<int[]>();
                    var pending = new List<int>();
                    foreach (var band in bands)
                    {
                        if (band != largest && Crosses(band, gutters))
                        {
                            if (pending.Count > 0)
                            {
                                groups.Add(pending.Order().ToArray());
                                pending.Clear();
                            }

                            groups.Add(band);
                        }
                        else
                        {
                            pending.AddRange(band);
                        }
                    }

                    if (pending.Count > 0)
                    {
                        groups.Add(pending.Order().ToArray());
                    }

                    if (groups.Count > 1)
                    {
                        var children = groups.Select(g => Cut(g, depth + 1)).ToList();
                        if (children.Any(c => c.HasColumns))
                        {
                            return new Node(items, MergeLeaves(children), Vertical: false);
                        }
                    }
                }
            }

            // 2. Gutters over the whole block: every part must be a column (or hold columns).
            var rules = new List<int>();
            var parts = SplitAt(items, ColumnGutters(items), vertical: true, rules);
            if (parts.Count > 1)
            {
                var children = new List<Node>(parts.Count);
                foreach (var part in parts)
                {
                    var child = Cut(part, depth + 1);
                    if (!child.HasColumns && !IsTextColumn(part))
                    {
                        children = null;
                        break;
                    }

                    children.Add(child);
                }

                if (children is not null)
                {
                    return new Node(items, children, Vertical: true) { Rules = rules };
                }
            }

            // 3. Blocks above and below: only kept if one of them holds columns.
            if (bands.Count > 1)
            {
                var children = bands.Select(b => Cut(b, depth + 1)).ToList();
                if (children.Any(c => c.HasColumns))
                {
                    return new Node(items, MergeLeaves(children), Vertical: false);
                }
            }

            return leaf;
        }

        /// <summary>Consecutive blocks without columns (paragraphs above a table) become one block again.</summary>
        private static List<Node> MergeLeaves(List<Node> children)
        {
            var merged = new List<Node>();
            foreach (var child in children)
            {
                if (child.Children is null && merged.Count > 0 && merged[^1].Children is null)
                {
                    merged[^1] = new Node(merged[^1].Items.Concat(child.Items).Order().ToArray(), null, false);
                }
                else
                {
                    merged.Add(child);
                }
            }

            return merged;
        }

        /// <summary>
        /// Splits at gaps of the projection of the ink onto u (<paramref name="vertical"/>: gutters) or v (horizontal
        /// gaps) of at least <paramref name="minGap"/>. Every character goes to the part its center lies in, a space in
        /// a gap to the nearer side. Parts keep the ascending order of <paramref name="items"/>.
        /// </summary>
        private List<int[]> SplitAtGaps(int[] items, bool vertical, double minGap) =>
            SplitAt(items, Gaps(items, vertical, minGap), vertical, null);

        /// <summary>
        /// Splits at the given gaps. With <paramref name="rules"/>, rule glyphs inside a gap go there instead of into a
        /// part (they are no text of either column).
        /// </summary>
        private List<int[]> SplitAt(int[] items, List<(double Lo, double Hi)> gaps, bool vertical, List<int>? rules)
        {
            var start = vertical ? _u0 : _v0;
            var end = vertical ? _u1 : _v1;
            if (gaps.Count == 0)
            {
                return new List<int[]> { items };
            }

            var parts = new List<int>[gaps.Count + 1];
            for (var p = 0; p < parts.Length; p++)
            {
                parts[p] = new List<int>();
            }

            foreach (var k in items)
            {
                var center = (start[k] + end[k]) / 2;
                if (rules is not null && _rule[k] && gaps.Any(g => center > g.Lo && center < g.Hi))
                {
                    rules.Add(k);
                    continue;
                }

                var p = 0;
                while (p < gaps.Count && center >= (gaps[p].Lo + gaps[p].Hi) / 2)
                {
                    p++;
                }

                parts[p].Add(k);
            }

            return parts.Where(p => p.Count > 0).Select(p => p.ToArray()).ToList();
        }

        /// <summary>
        /// Gutters of a block that leave every part at least a column wide: a part narrower than that (a word aligned
        /// on every line, a number column) is joined with its neighbour across the narrower gutter.
        /// </summary>
        private List<(double Lo, double Hi)> ColumnGutters(int[] items)
        {
            var gaps = Gaps(items, vertical: true, _gutter);
            if (gaps.Count == 0)
            {
                return gaps;
            }

            var lo = double.MaxValue;
            var hi = double.MinValue;
            foreach (var k in items)
            {
                if (_ink[k])
                {
                    lo = Math.Min(lo, _u0[k]);
                    hi = Math.Max(hi, _u1[k]);
                }
            }

            while (gaps.Count > 0)
            {
                var narrowest = -1;
                var narrowestWidth = _minWidth;
                for (var p = 0; p <= gaps.Count; p++)
                {
                    var width = (p == gaps.Count ? hi : gaps[p].Lo) - (p == 0 ? lo : gaps[p - 1].Hi);
                    if (width < narrowestWidth)
                    {
                        (narrowest, narrowestWidth) = (p, width);
                    }
                }

                if (narrowest < 0)
                {
                    break;
                }

                // Remove the gutter on the side of the nearer neighbour.
                var left = narrowest - 1;
                var right = narrowest;
                var removeLeft = right >= gaps.Count || (left >= 0 && gaps[left].Hi - gaps[left].Lo <= gaps[right].Hi - gaps[right].Lo);
                gaps.RemoveAt(removeLeft ? left : right);
            }

            return gaps;
        }

        /// <summary>Empty strips of at least <paramref name="minGap"/> between the ink of a block, ascending.</summary>
        private List<(double Lo, double Hi)> Gaps(int[] items, bool vertical, double minGap)
        {
            var start = vertical ? _u0 : _v0;
            var end = vertical ? _u1 : _v1;
            var ink = items.Where(k => _ink[k]).ToArray();
            var gaps = new List<(double Lo, double Hi)>();
            if (ink.Length < 2)
            {
                return gaps;
            }

            Array.Sort(ink, (a, b) => start[a].CompareTo(start[b]));
            var reach = end[ink[0]];
            for (var i = 1; i < ink.Length; i++)
            {
                var k = ink[i];
                if (start[k] - reach >= minGap)
                {
                    gaps.Add((reach, start[k]));
                }

                reach = Math.Max(reach, end[k]);
            }

            return gaps;
        }

        /// <summary>
        /// The block runs across one of the gutters: it has ink on both sides of the gutter's center and no gap of its
        /// own there. Column heads that only reach into a gutter (wider than the text below) do not cross it.
        /// </summary>
        private bool Crosses(int[] items, List<(double Lo, double Hi)> gutters)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var k in items)
            {
                if (_ink[k])
                {
                    lo = Math.Min(lo, _u0[k]);
                    hi = Math.Max(hi, _u1[k]);
                }
            }

            var own = Gaps(items, vertical: true, _gutter);
            return gutters.Select(g => (g.Lo + g.Hi) / 2).Any(c => lo < c && c < hi && !own.Any(o => o.Lo <= c && c <= o.Hi));
        }

        /// <summary>
        /// Running text in a column: enough lines, and most consecutive lines are full (the first word of the next
        /// line would not have fit before the right edge of the text around them).
        /// </summary>
        private bool IsTextColumn(int[] items)
        {
            var rows = Rows(items);
            if (rows.Count < _options.ColumnMinLines)
            {
                return false;
            }

            var pairs = 0;
            var full = 0;
            for (var i = 0; i + 1 < rows.Count; i++)
            {
                var a = rows[i];
                var b = rows[i + 1];
                var distance = b.Center - a.Center;
                if (distance <= 0 || distance > 2.5 * _height)
                {
                    continue; // a paragraph gap or a block below
                }

                pairs++;
                var right = double.MinValue;
                for (var j = Math.Max(0, i - EdgeWindow); j <= Math.Min(rows.Count - 1, i + 1 + EdgeWindow); j++)
                {
                    right = Math.Max(right, rows[j].U1);
                }

                if (a.U1 + (0.25 * _height) + b.FirstWord >= right)
                {
                    full++;
                }
            }

            return pairs >= _options.ColumnMinLines - 1 && full >= _options.ColumnFlowRatio * pairs;
        }

        /// <summary>Lines of a part: ink clustered by center like the line building, sorted top to bottom.</summary>
        private List<RowInfo> Rows(int[] items)
        {
            var ink = items.Where(k => _ink[k]).ToArray();
            KeySort.Sort(ink, k => _v0[k] + _v1[k], k => _u0[k], k => k);
            var tolerance = _options.LineCenterTolerance * _height;
            var groups = new List<List<int>>();
            var reference = 0.0;
            foreach (var k in ink)
            {
                var center = (_v0[k] + _v1[k]) / 2;
                if (groups.Count == 0 || Math.Abs(center - reference) > tolerance)
                {
                    groups.Add(new List<int>());
                    reference = center;
                }

                var g = groups[^1];
                g.Add(k);
                reference += (center - reference) / g.Count; // running mean
            }

            var spaceGap = _options.SpaceGapFactor * _height;
            var rows = new List<RowInfo>(groups.Count);
            foreach (var g in groups)
            {
                var ks = g.ToArray();
                KeySort.Sort(ks, k => _u0[k], k => _members[k], k => k);
                var wordEnd = _u1[ks[0]];
                for (var i = 1; i < ks.Length && _u0[ks[i]] - wordEnd <= spaceGap; i++)
                {
                    wordEnd = Math.Max(wordEnd, _u1[ks[i]]);
                }

                rows.Add(new RowInfo(g.Average(k => (_v0[k] + _v1[k]) / 2), ks.Max(k => _u1[k]), wordEnd - _u0[ks[0]]));
            }

            rows.Sort((a, b) => a.Center.CompareTo(b.Center));
            return rows;
        }

        private static bool IsRuleGlyph(char c) => c is '|' or '¦' or '│' or '┃' or '║' or '｜';

        private readonly record struct RowInfo(double Center, double U1, double FirstWord);
    }
}
