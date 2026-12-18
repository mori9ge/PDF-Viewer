namespace PdfViewer.Core.Text;

/// <summary>Horizontal alignment of a text box (values of /Q).</summary>
public enum TextBoxAlignment
{
    Left = 0,
    Center = 1,
    Right = 2,
}

/// <summary>One laid-out line: characters [Start, Start + Length) of the text (without the line break).</summary>
/// <param name="Width">Width of the visible characters (trailing spaces hang and do not count), in points.</param>
/// <param name="X">Left edge of the line inside the frame (padding and alignment applied).</param>
/// <param name="Top">Top of the line inside the frame.</param>
/// <param name="Height">Line height: 1.15 em of the largest size on the line.</param>
/// <param name="Baseline">Baseline inside the frame: one ascender of the largest size below <paramref name="Top"/>.</param>
public readonly record struct TextBoxLine(int Start, int Length, double Width, double X, double Top = 0, double Height = 0, double Baseline = 0)
{
    public int End => Start + Length;

    public double Bottom => Top + Height;
}

/// <summary>
/// THE line breaking and layout of text boxes (decision 44): used by the editor (caret, selection, hit test), the display
/// and the appearance stream written into the PDF, so what is shown is what is saved.
/// <list type="bullet">
/// <item>Frame coordinates: points, origin at the top-left of the text frame, x along the text, y down. The frame is the
/// box in the orientation of its text (width and height swap for text rotated by 90 or 270 degrees).</item>
/// <item>Paragraphs are separated by "\n", "\r\n" or "\r"; inside a paragraph lines break at spaces (greedy, spaces at
/// the end of a line hang into the margin); a word longer than the line is broken between characters.</item>
/// <item>Every character has its own style (<see cref="StyledText"/>): width from Helvetica's metrics
/// (<see cref="StandardFontMetrics"/>) at its size and weight. A line is 1.15 em of its largest size high, its baseline
/// one ascender of that size below its top. Text below the frame is not dropped, only clipped when drawn.</item>
/// </list>
/// Immutable; caret indices are indices into <see cref="Text"/>.
/// </summary>
public sealed class TextBoxLayout
{
    /// <summary>Inner margin on all sides, in points.</summary>
    public const double Padding = 2;

    /// <summary>Distance between baselines in em.</summary>
    public const double LineHeightFactor = 1.15;

    private readonly double[] _advances;
    private readonly TextStyle[] _styles;

    private TextBoxLayout(StyledText content, double frameWidth, TextBoxAlignment alignment, double[] advances, TextStyle[] styles, List<TextBoxLine> lines)
    {
        Content = content;
        FrameWidth = frameWidth;
        Alignment = alignment;
        _advances = advances;
        _styles = styles;
        Lines = lines;
    }

    public StyledText Content { get; }

    public string Text => Content.Text;

    /// <summary>Size of the first character (uniform boxes: the size of all text).</summary>
    public double FontSize => Content.FirstStyle.FontSize;

    public TextBoxFont Font => Content.FirstStyle.Font;

    public double FrameWidth { get; }

    public TextBoxAlignment Alignment { get; }

    public IReadOnlyList<TextBoxLine> Lines { get; }

    /// <summary>Height of the first line (uniform boxes: of every line).</summary>
    public double LineHeight => Lines[0].Height;

    /// <summary>Height needed to show all lines (with padding).</summary>
    public double ContentHeight => (2 * Padding) + Lines.Sum(l => l.Height);

    /// <summary>Lays out plain text in one style.</summary>
    public static TextBoxLayout Create(string? text, double fontSize, TextBoxFont font, double frameWidth, TextBoxAlignment alignment = TextBoxAlignment.Left) =>
        Create(StyledText.Plain(text, new TextStyle(double.IsFinite(fontSize) && fontSize > 0 ? fontSize : 12, font, default)), frameWidth, alignment);

    /// <summary>Lays out styled text for a frame of <paramref name="frameWidth"/> points.</summary>
    public static TextBoxLayout Create(StyledText content, double frameWidth, TextBoxAlignment alignment = TextBoxAlignment.Left)
    {
        var text = content.Text;
        var styles = new TextStyle[text.Length];
        var advances = new double[text.Length];
        var pos = 0;
        foreach (var run in content.Runs)
        {
            for (var i = 0; i < run.Length; i++, pos++)
            {
                styles[pos] = run.Style;
                advances[pos] = StandardFontMetrics.Width(text[pos], run.Style.Font) * run.Style.FontSize / 1000;
            }
        }

        var available = Math.Max(1, frameWidth - (2 * Padding));
        var lines = new List<TextBoxLine>();
        var start = 0;
        while (true)
        {
            var paragraphEnd = start;
            while (paragraphEnd < text.Length && text[paragraphEnd] is not ('\n' or '\r'))
            {
                paragraphEnd++;
            }

            BreakParagraph(text, advances, start, paragraphEnd, available, frameWidth, alignment, lines);
            if (paragraphEnd >= text.Length)
            {
                break;
            }

            start = paragraphEnd + (text[paragraphEnd] == '\r' && paragraphEnd + 1 < text.Length && text[paragraphEnd + 1] == '\n' ? 2 : 1);
        }

        // Vertical metrics per line from the sizes on it (an empty line takes the size of the text before it).
        var top = Padding;
        for (var l = 0; l < lines.Count; l++)
        {
            var line = lines[l];
            var size = 0.0;
            for (var i = line.Start; i < line.End; i++)
            {
                size = Math.Max(size, styles[i].FontSize);
            }

            if (size <= 0)
            {
                size = content.StyleBefore(line.Start).FontSize;
            }

            lines[l] = line with { Top = top, Height = size * LineHeightFactor, Baseline = top + (size * StandardFontMetrics.Ascent / 1000) };
            top += size * LineHeightFactor;
        }

        return new TextBoxLayout(content, frameWidth, alignment, advances, styles, lines);
    }

    private static void BreakParagraph(string text, double[] advances, int start, int end, double available, double frameWidth, TextBoxAlignment alignment, List<TextBoxLine> lines)
    {
        var lineStart = start;
        do
        {
            double x = 0;
            var lastBreak = -1;
            var i = lineStart;
            var lineEnd = end;
            while (i < end)
            {
                if (text[i] == ' ')
                {
                    x += advances[i];
                    lastBreak = i + 1;
                    i++;
                    continue;
                }

                if (x + advances[i] > available + 1e-9 && i > lineStart)
                {
                    lineEnd = lastBreak > lineStart ? lastBreak : i;
                    break;
                }

                x += advances[i];
                i++;
            }

            lines.Add(MakeLine(text, advances, lineStart, lineEnd, available, frameWidth, alignment));
            lineStart = lineEnd;
        }
        while (lineStart < end);
    }

    private static TextBoxLine MakeLine(string text, double[] advances, int start, int end, double available, double frameWidth, TextBoxAlignment alignment)
    {
        var visibleEnd = end;
        while (visibleEnd > start && text[visibleEnd - 1] == ' ')
        {
            visibleEnd--;
        }

        double width = 0;
        for (var i = start; i < visibleEnd; i++)
        {
            width += advances[i];
        }

        var x = alignment switch
        {
            TextBoxAlignment.Center => Padding + ((available - width) / 2),
            TextBoxAlignment.Right => Padding + available - width,
            _ => Padding,
        };

        // A frame narrower than the padding still starts at the padding.
        return new TextBoxLine(start, end - start, width, Math.Max(Math.Min(Padding, frameWidth / 2), x));
    }

    /// <summary>Baseline of a line, from the top of the frame.</summary>
    public double Baseline(int line) => Lines[line].Baseline;

    /// <summary>Top of a line (selection and caret), from the top of the frame.</summary>
    public double LineTop(int line) => Lines[line].Top;

    /// <summary>The line of a caret index (at a soft break the caret belongs to the next line).</summary>
    public int LineOf(int index)
    {
        index = Math.Clamp(index, 0, Text.Length);
        for (var i = Lines.Count - 1; i > 0; i--)
        {
            if (Lines[i].Start <= index)
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>X of the caret before character <paramref name="index"/> on its line.</summary>
    public double CaretX(int index)
    {
        index = Math.Clamp(index, 0, Text.Length);
        var line = Lines[LineOf(index)];
        var x = line.X;
        for (var i = line.Start; i < Math.Min(index, line.End); i++)
        {
            x += _advances[i];
        }

        return x;
    }

    /// <summary>Caret rectangle (zero width, the height of its line) of an index, in frame coordinates.</summary>
    public RectD CaretRect(int index)
    {
        var line = Lines[LineOf(index)];
        return new RectD(CaretX(index), line.Top, 0, line.Height);
    }

    /// <summary>The caret index nearest to a point in frame coordinates.</summary>
    public int HitTest(PointD point)
    {
        var lineIndex = Lines.Count - 1;
        for (var i = 0; i < Lines.Count; i++)
        {
            if (point.Y < Lines[i].Bottom)
            {
                lineIndex = i;
                break;
            }
        }

        return IndexAtX(lineIndex, point.X);
    }

    /// <summary>The caret index on a line nearest to x (keyboard up/down keeps the x position).</summary>
    public int IndexAtX(int lineIndex, double x)
    {
        var line = Lines[Math.Clamp(lineIndex, 0, Lines.Count - 1)];
        var pos = line.X;
        for (var i = line.Start; i < line.End; i++)
        {
            if (x < pos + (_advances[i] / 2))
            {
                return i;
            }

            pos += _advances[i];
        }

        // After the last character; for a soft-wrapped line that is the start of the next line, so stay before the
        // hanging space if there is one.
        var isLastOfParagraph = lineIndex + 1 >= Lines.Count || Lines[lineIndex + 1].Start != line.End;
        return isLastOfParagraph || line.Length == 0 ? line.End : line.End - (Text[line.End - 1] == ' ' ? 1 : 0);
    }

    /// <summary>Selection rectangles (one per line) of [start, end), in frame coordinates.</summary>
    public IEnumerable<RectD> SelectionRects(int start, int end)
    {
        (start, end) = (Math.Min(start, end), Math.Max(start, end));
        if (start == end)
        {
            yield break;
        }

        for (var i = 0; i < Lines.Count; i++)
        {
            var line = Lines[i];
            var nextStart = i + 1 < Lines.Count ? Lines[i + 1].Start : Text.Length + 1;
            if (end <= line.Start || start >= nextStart)
            {
                continue;
            }

            var x0 = XOnLine(line, Math.Max(start, line.Start));
            var x1 = XOnLine(line, Math.Min(end, line.End));
            if (end > line.End)
            {
                x1 += line.Height / LineHeightFactor * 0.25; // the selected line break
            }

            if (x1 > x0)
            {
                yield return new RectD(x0, line.Top, x1 - x0, line.Height);
            }
        }
    }

    private double XOnLine(TextBoxLine line, int index)
    {
        var x = line.X;
        for (var i = line.Start; i < index; i++)
        {
            x += _advances[i];
        }

        return x;
    }

    /// <summary>Every visible character with its position (glyph origin x, baseline) in frame coordinates and its style.</summary>
    public IEnumerable<(char Char, double X, double Baseline, TextStyle Style)> Glyphs()
    {
        foreach (var line in Lines)
        {
            var x = line.X;
            for (var i = line.Start; i < line.End; i++)
            {
                var c = Text[i];
                if (c != ' ' && c != ' ' && StandardFontMetrics.IsSupported(c))
                {
                    yield return (c, x, line.Baseline, _styles[i]);
                }

                x += _advances[i];
            }
        }
    }

    /// <summary>Start and end of the word around an index (double click).</summary>
    public (int Start, int End) WordAt(int index)
    {
        index = Math.Clamp(index, 0, Text.Length);
        static bool IsWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';
        var start = index;
        while (start > 0 && IsWord(Text[start - 1]))
        {
            start--;
        }

        var end = index;
        while (end < Text.Length && IsWord(Text[end]))
        {
            end++;
        }

        return (start, end);
    }
}
