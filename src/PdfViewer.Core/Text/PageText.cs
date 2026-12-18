using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Text;

/// <summary>Result of a hit test.</summary>
/// <param name="CharIndex">Index into <see cref="PageText.Text"/> of the nearest character.</param>
/// <param name="Caret">Caret position in reading order (0..Length): before or after that character.</param>
/// <param name="LineIndex">Index into <see cref="PageText.Lines"/>.</param>
/// <param name="Distance">Distance from the point to the character box in points (0 = on the character).</param>
/// <param name="Stream">Index into <see cref="PageText.Streams"/> (0 = main stream).</param>
public readonly record struct TextHit(int CharIndex, int Caret, int LineIndex, double Distance, int Stream = 0);

/// <summary>
/// Immutable text of one page with per-character boxes, metrics, classification, text streams, lines and
/// reading order.
/// <para>
/// Two index spaces exist: <b>character indices</b> (stream indices) address <see cref="Text"/>/<see cref="Boxes"/>
/// in content order as delivered by PDFium; <b>reading positions</b> (and carets 0..Length between them) follow the
/// visual reading order: the main stream first (text columns one after the other, see <see cref="ColumnDetector"/>;
/// lines top to bottom, characters along the reading direction), then
/// the other streams, then the excluded characters. <see cref="CharAt"/> and <see cref="ReadingPositionOf"/> map
/// between both. Selections use carets so that dragging follows what the user sees.
/// </para>
/// Boxes are in page points in display orientation and do not depend on zoom.
/// </summary>
public sealed class PageText : ISearchLayout
{
    private readonly int[] _readingOrder;
    private readonly int[] _rank;
    private readonly int[] _lineStarts;

    // Per line: the next line continues its paragraph (copying joins them with a space).
    private readonly bool[] _joinsNext;

    // Lowercase words after a line-end hyphen that keep "- " (an elided compound part: "Sach- und Rechtslage").
    private static readonly HashSet<string> Conjunctions = new(StringComparer.Ordinal) { "und", "oder", "bzw", "sowie", "bis", "and", "or", "to" };
    private readonly TextLayoutOptions _options;

    public PageText(int pageIndex, string text, CharBox[] boxes, CharMetrics[]? metrics = null, TextLayoutOptions? options = null)
    {
        if (text.Length != boxes.Length)
        {
            throw new ArgumentException("Text and box arrays must have the same length.", nameof(boxes));
        }

        if (metrics is not null && metrics.Length != text.Length)
        {
            throw new ArgumentException("Text and metrics arrays must have the same length.", nameof(metrics));
        }

        PageIndex = pageIndex;
        Text = text;
        Boxes = boxes;
        Metrics = metrics ?? Enumerable.Range(0, text.Length).Select(i => boxes[i].HasBox ? CharMetrics.Unknown : CharMetrics.Generated).ToArray();
        _options = options ?? TextLayoutOptions.Default;

        var layout = TextLayoutBuilder.Build(text, boxes, Metrics, _options);
        Classes = layout.Classes;
        Lines = layout.Lines;
        Streams = layout.Streams;
        _readingOrder = layout.ReadingOrder;
        _rank = layout.Rank;
        ExcludedStart = layout.ExcludedStart;
        Orientation = layout.Streams.Length > 0 ? Streams[0].Orientation : TextLayoutBuilder.DetectOrientation(boxes);
        _lineStarts = layout.Lines.Select(l => l.Start).ToArray();
        _joinsNext = ParagraphDetector.Compute(layout.Lines, p => text[layout.ReadingOrder[p]], _options);
        HasText = Enumerable.Range(0, text.Length).Any(i => boxes[i].HasBox && !Metrics[i].IsGenerated && !Classes[i].IsExcluded() && !char.IsWhiteSpace(text[i]));
    }

    public static PageText Empty(int pageIndex) => new(pageIndex, string.Empty, Array.Empty<CharBox>());

    /// <summary>Page index as given by the text provider (informational; views address pages themselves).</summary>
    public int PageIndex { get; }

    /// <summary>Text in content order.</summary>
    public string Text { get; }

    /// <summary>Box per character of <see cref="Text"/>; <see cref="CharBox.None"/> where a character has no geometry.</summary>
    public CharBox[] Boxes { get; }

    /// <summary>Angle, font size and generated flag per character of <see cref="Text"/>.</summary>
    public CharMetrics[] Metrics { get; }

    /// <summary>Classification per character of <see cref="Text"/>.</summary>
    public CharClassification[] Classes { get; }

    public int Length => Text.Length;

    /// <summary>Reading orientation of the main stream.</summary>
    public TextOrientation Orientation { get; }

    /// <summary>Text streams; index 0 is the main stream. Empty for pages without text.</summary>
    public IReadOnlyList<TextFlow> Streams { get; }

    /// <summary>Lines of all streams in reading order (main stream first).</summary>
    public IReadOnlyList<TextLine> Lines { get; }

    /// <summary>First reading position of the excluded characters (decorative, duplicates); equals Length if none.</summary>
    public int ExcludedStart { get; }

    /// <summary>False for pages without a text layer (e.g. scans). Such pages offer no selection.</summary>
    public bool HasText { get; }

    /// <summary>
    /// The text is drawn invisibly over an image covering most of the page: a scanned page with an OCR text layer.
    /// Set by the text provider; the app recognizes such pages again and uses its own OCR text (see <see cref="OcrTextMerger"/>).
    /// </summary>
    public bool IsScanWithTextLayer { get; init; }

    /// <summary>Number of words from the own OCR pass (see <see cref="OcrTextMerger"/>); 0 for text taken from the PDF only.</summary>
    public int OcrWordCount { get; init; }

    /// <summary>Thresholds this text was laid out with.</summary>
    public TextLayoutOptions Options => _options;

    /// <summary>Approximate memory footprint, used by the text cache.</summary>
    public long EstimatedBytes => (Length * (2L + 16 + 12 + 1 + 8 + 16)) + (Lines.Count * 96L) + 256;

    /// <summary>Character (stream) index at a reading position.</summary>
    public int CharAt(int readingPosition) => _readingOrder[readingPosition];

    /// <summary>Reading position of a character (stream) index.</summary>
    public int ReadingPositionOf(int charIndex) => _rank[charIndex];

    /// <summary>Text stream of a reading position; -1 for excluded characters and positions outside the page.</summary>
    public int StreamIndexOfPosition(int readingPosition)
    {
        foreach (var s in Streams)
        {
            if (readingPosition >= s.Start && readingPosition < s.End)
            {
                return s.Index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Line containing a reading position. The caret at the end of a stream maps to its last line;
    /// excluded positions map to -1.
    /// </summary>
    public int LineIndexOfPosition(int readingPosition)
    {
        if (Lines.Count == 0 || (ExcludedStart < Length && readingPosition >= ExcludedStart))
        {
            return -1;
        }

        var idx = Array.BinarySearch(_lineStarts, readingPosition);
        if (idx < 0)
        {
            idx = ~idx - 1;
        }

        return Math.Clamp(idx, 0, Lines.Count - 1);
    }

    /// <summary>
    /// Finds the character nearest to <paramref name="point"/> (page points, display orientation).
    /// Without <paramref name="stream"/> the main stream is preferred: a character of another stream is only hit if
    /// no main-stream character lies within <see cref="TextLayoutOptions.MainStreamHitTolerance"/>. With
    /// <paramref name="stream"/> only that stream is searched (a drag stays in the stream it started in).
    /// Cost per stream: O(log lines + log chars per line). Returns null if there is no positioned text or the
    /// nearest character is farther than <paramref name="maxDistance"/>.
    /// </summary>
    public TextHit? HitTest(PointD point, double maxDistance = double.PositiveInfinity, int? stream = null)
    {
        if (Streams.Count == 0)
        {
            return null;
        }

        TextHit best;
        if (stream is { } s)
        {
            if (s < 0 || s >= Streams.Count)
            {
                return null;
            }

            best = HitStream(Streams[s], point);
        }
        else
        {
            best = HitStream(Streams[0], point);
            if (best.Distance > _options.MainStreamHitTolerance)
            {
                for (var i = 1; i < Streams.Count; i++)
                {
                    var other = HitStream(Streams[i], point);
                    if (other.Distance < best.Distance)
                    {
                        best = other;
                    }
                }
            }
        }

        return best.Distance <= maxDistance ? best : null;
    }

    /// <summary>
    /// Highlight rectangles for the caret range [start, end) in display page coordinates:
    /// one rectangle per line segment, characters merged; large gaps (columns) split a line.
    /// Excluded characters never produce rectangles.
    /// </summary>
    public List<RectD> GetRangeRects(int start, int end)
    {
        var rects = new List<RectD>();
        start = Math.Clamp(start, 0, ExcludedStart);
        end = Math.Clamp(end, 0, ExcludedStart);
        if (end <= start || Lines.Count == 0)
        {
            return rects;
        }

        for (var li = LineIndexOfPosition(start); li >= 0 && li < Lines.Count; li++)
        {
            var line = Lines[li];
            if (line.Start >= end)
            {
                break;
            }

            var gapLimit = _options.SegmentGapFactor * Math.Max(line.Height, 1);
            double? segU0 = null;
            var segU1 = 0.0;

            // Boxed characters are sorted by reading position and by u: binary search the first in range.
            var k = Array.BinarySearch(line.BoxedPositions, start);
            if (k < 0)
            {
                k = ~k;
            }

            for (; k < line.BoxedPositions.Length && line.BoxedPositions[k] < end; k++)
            {
                if (segU0 is { } s0 && line.U0[k] - segU1 > gapLimit)
                {
                    rects.Add(ReadingFrame.ToDisplay(line.Orientation, s0, line.V0, segU1, line.V1));
                    segU0 = null;
                }

                if (segU0 is null)
                {
                    segU0 = line.U0[k];
                    segU1 = line.U1[k];
                }
                else
                {
                    segU1 = Math.Max(segU1, line.U1[k]);
                }
            }

            if (segU0 is { } last)
            {
                rects.Add(ReadingFrame.ToDisplay(line.Orientation, last, line.V0, segU1, line.V1));
            }
        }

        return rects;
    }

    /// <summary>Rectangles for a range of character indices (content order), e.g. a search hit.</summary>
    public List<RectD> GetCharRangeRects(int charIndex, int count)
    {
        if (count <= 0 || charIndex < 0 || charIndex + count > Length)
        {
            return new List<RectD>();
        }

        var min = int.MaxValue;
        var max = int.MinValue;
        for (var i = charIndex; i < charIndex + count; i++)
        {
            min = Math.Min(min, _rank[i]);
            max = Math.Max(max, _rank[i]);
        }

        return GetRangeRects(min, max + 1);
    }

    /// <summary>Caret range of the word (or whitespace/punctuation run) at a reading position, within its line.</summary>
    public (int Start, int End) GetWordRange(int readingPosition)
    {
        if (Length == 0 || ExcludedStart == 0)
        {
            return (0, 0);
        }

        readingPosition = Math.Clamp(readingPosition, 0, ExcludedStart - 1);
        var lineIndex = LineIndexOfPosition(readingPosition);
        var line = lineIndex >= 0 ? Lines[lineIndex] : null;
        var lo = line?.Start ?? 0;
        var hi = line?.End ?? ExcludedStart;
        var cls = Classify(Text[_readingOrder[readingPosition]]);
        if (cls == WordClass.Other)
        {
            return (readingPosition, readingPosition + 1);
        }

        var s = readingPosition;
        while (s > lo && Classify(Text[_readingOrder[s - 1]]) == cls)
        {
            s--;
        }

        var e = readingPosition + 1;
        while (e < hi && Classify(Text[_readingOrder[e]]) == cls)
        {
            e++;
        }

        return (s, e);
    }

    /// <summary>Caret range of the whole line at a reading position.</summary>
    public (int Start, int End) GetLineRange(int readingPosition)
    {
        if (Lines.Count == 0)
        {
            return (0, ExcludedStart);
        }

        var lineIndex = LineIndexOfPosition(Math.Clamp(readingPosition, 0, Math.Max(0, ExcludedStart - 1)));
        var line = Lines[Math.Max(0, lineIndex)];
        return (line.Start, line.End);
    }

    /// <summary>
    /// Copyable text for the caret range [start, end): lines of one paragraph joined with a space (see
    /// <see cref="ParagraphDetector"/>), line breaks only between paragraphs, a tab between parts of one row, a space
    /// where a visible gap separates words without a space character. A hyphen at the end of a joined line is removed
    /// before a lowercase word ("Geschäfts-" + "inhaber"), kept before an uppercase word or digit ("SB-Märkten") and
    /// kept with a space before a conjunction ("Sach- und"). Excluded characters (watermarks, duplicates) are never
    /// part of the text.
    /// </summary>
    public string GetText(int start, int end)
    {
        var sb = new StringBuilder();
        AppendText(sb, start, end);
        return sb.ToString();
    }

    internal void AppendText(StringBuilder sb, int start, int end)
    {
        start = Math.Clamp(start, 0, ExcludedStart);
        end = Math.Clamp(end, 0, ExcludedStart);
        if (end <= start)
        {
            return;
        }

        var currentLine = -1;
        var joined = false; // leading spaces of a joined line are dropped (the join already added one)
        var prevBoxed = -1;
        var lineGapThreshold = 0.0;
        TextOrientation orientation = default;
        for (var p = start; p < end; p++)
        {
            var lineIndex = LineIndexOfPosition(p);
            if (lineIndex != currentLine)
            {
                if (currentLine >= 0)
                {
                    TrimTrailingSpaces(sb);

                    // Parts of one row split at a large gap (table cells, margin notes) stay on one line.
                    var sameRow = lineIndex >= 0 && Lines[lineIndex].StreamIndex == Lines[currentLine].StreamIndex && Lines[lineIndex].Row == Lines[currentLine].Row;
                    if (sameRow)
                    {
                        sb.Append('\t');
                    }
                    else if (lineIndex == currentLine + 1 && _joinsNext[currentLine])
                    {
                        JoinLines(sb, FirstWordAt(p, end));
                        joined = true;
                    }
                    else
                    {
                        sb.Append(Environment.NewLine);
                    }
                }

                currentLine = lineIndex;
                prevBoxed = -1;
                lineGapThreshold = lineIndex >= 0 ? _options.SpaceGapFactor * Lines[lineIndex].Height : 0;
                orientation = lineIndex >= 0 ? Lines[lineIndex].Orientation : Orientation;
            }

            var ci = _readingOrder[p];
            var c = Text[ci];
            if (c is '\r' or '\n')
            {
                continue; // line breaks are generated from the line structure
            }

            if (c == '\u0002' || c == '­')
            {
                c = '-'; // PDFium reports soft hyphens as U+0002; keep them visible
            }
            else if (char.IsControl(c) && c != '\t')
            {
                continue;
            }

            if (joined && char.IsWhiteSpace(c))
            {
                continue;
            }

            joined = false;
            var box = Boxes[ci];
            if (box.HasBox && prevBoxed >= 0 && sb.Length > 0 && !char.IsWhiteSpace(sb[^1]) && !char.IsWhiteSpace(c))
            {
                var (pu0, _, pu1, _) = ReadingFrame.ToFrame(orientation, Boxes[prevBoxed]);
                var (cu0, _, _, _) = ReadingFrame.ToFrame(orientation, box);
                if (cu0 - pu1 > lineGapThreshold && pu0 < cu0)
                {
                    sb.Append(' ');
                }
            }

            sb.Append(c);
            if (box.HasBox)
            {
                prevBoxed = ci;
            }
        }

        TrimTrailingSpaces(sb);
    }

    /// <summary>Joins the next line of the same paragraph: a space, or the hyphenation resolved (see GetText).</summary>
    private static void JoinLines(StringBuilder sb, string nextWord)
    {
        var hyphenated = sb.Length >= 2 && sb[^1] == '-' && char.IsLetter(sb[^2]);
        if (!hyphenated || nextWord.Length == 0)
        {
            sb.Append(' ');
        }
        else if (Conjunctions.Contains(nextWord))
        {
            sb.Append(' '); // "Sach- und Rechtslage"
        }
        else if (char.IsLower(nextWord[0]))
        {
            sb.Length--; // "Geschäfts-" + "inhaber"
        }

        // Uppercase or digit after the hyphen: a compound ("SB-Märkten"), the hyphen stays without a space.
    }

    /// <summary>The letters of the first word from a reading position (for hyphenation at a line join).</summary>
    private string FirstWordAt(int position, int end)
    {
        var sb = new StringBuilder();
        for (var p = position; p < end && p < ExcludedStart; p++)
        {
            var c = Text[_readingOrder[p]];
            if (char.IsLetter(c))
            {
                sb.Append(c);
            }
            else if (sb.Length > 0 || !char.IsWhiteSpace(c))
            {
                break;
            }
        }

        return sb.ToString();
    }

    private static void TrimTrailingSpaces(StringBuilder sb)
    {
        while (sb.Length > 0 && sb[^1] is ' ' or '\t')
        {
            sb.Length--;
        }
    }

    /// <summary>Nearest character of one stream: nearest line by binary search, then nearest character in it.</summary>
    private TextHit HitStream(TextFlow stream, PointD point)
    {
        var (u, v) = ReadingFrame.ToFrame(stream.Orientation, point.X, point.Y);
        var lineIndex = stream.FirstLine + FindNearestLine(stream, u, v);
        var line = Lines[lineIndex];

        // Last boxed character starting at or before u, then compare with its right neighbour.
        var k = Array.BinarySearch(line.U0, u);
        if (k < 0)
        {
            k = ~k - 1;
        }

        k = Math.Clamp(k, 0, line.U0.Length - 1);
        if (k + 1 < line.U0.Length && u > line.U1[k] && (line.U0[k + 1] - u) < (u - line.U1[k]))
        {
            k++;
        }

        var du = u < line.U0[k] ? line.U0[k] - u : u > line.U1[k] ? u - line.U1[k] : 0;
        var dv = v < line.V0 ? line.V0 - v : v > line.V1 ? v - line.V1 : 0;
        var distance = Math.Sqrt((du * du) + (dv * dv));
        var position = line.BoxedPositions[k];
        var caret = u > (line.U0[k] + line.U1[k]) / 2 ? position + 1 : position;
        return new TextHit(_readingOrder[position], caret, lineIndex, distance, stream.Index);
    }

    /// <summary>
    /// Line of the stream (relative index) nearest to (u, v): first the nearest block (column), then in it the line
    /// nearest to v; between lines the nearer one wins.
    /// </summary>
    private int FindNearestLine(TextFlow stream, double u, double v)
    {
        const double eps = 1e-6;
        var block = stream.Blocks[0];
        for (var b = 1; b < stream.Blocks.Length; b++)
        {
            if (stream.Blocks[b].DistanceTo(u, v) < block.DistanceTo(u, v) - eps)
            {
                block = stream.Blocks[b];
            }
        }

        var first = block.FirstLine;
        var last = block.FirstLine + block.LineCount - 1;
        var centers = stream.LineCenters;
        var idx = Array.BinarySearch(centers, first, block.LineCount, v);
        if (idx < 0)
        {
            idx = ~idx;
        }

        // Neighbouring rows, widened to all lines of a row: a row split at a large gap shares one band.
        var lo = Math.Max(first, idx - 2);
        while (lo > first && centers[lo - 1] >= centers[lo] - eps)
        {
            lo--;
        }

        var hi = Math.Min(last, idx + 1);
        while (hi < last && centers[hi + 1] <= centers[hi] + eps)
        {
            hi++;
        }

        var best = -1;
        var bestDv = double.MaxValue;
        var bestTie = double.MaxValue;
        for (var i = lo; i <= hi; i++)
        {
            var line = Lines[stream.FirstLine + i];
            var dv = v < line.V0 ? line.V0 - v : v > line.V1 ? v - line.V1 : 0;

            // Equal band distance: the line horizontally nearer wins, then the one whose center is nearer.
            var du = u < line.UMin ? line.UMin - u : u > line.UMax ? u - line.UMax : 0;
            var tie = (du * 1e3) + Math.Abs(line.CenterV - v);
            if (dv < bestDv - eps || (Math.Abs(dv - bestDv) <= eps && tie < bestTie))
            {
                best = i;
                bestDv = dv;
                bestTie = tie;
            }
        }

        return best;
    }

    private static WordClass Classify(char c)
    {
        if (char.IsLetterOrDigit(c) || c == '_' || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
        {
            return WordClass.Word;
        }

        return char.IsWhiteSpace(c) ? WordClass.Space : WordClass.Other;
    }

    private enum WordClass
    {
        Word,
        Space,
        Other,
    }
}
