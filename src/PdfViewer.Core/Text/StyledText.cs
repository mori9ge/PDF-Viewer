using System.Globalization;
using System.Text;
using PdfViewer.Core.Annotations;

namespace PdfViewer.Core.Text;

/// <summary>Character format inside a text box: size, Helvetica variant (bold/italic), color.</summary>
public readonly record struct TextStyle(double FontSize, TextBoxFont Font, AnnotationColor Color)
{
    public bool IsBold => StandardFontMetrics.IsBold(Font);

    public bool IsItalic => StandardFontMetrics.IsItalic(Font);

    /// <summary>The same style with bold and/or italic switched (null keeps the current setting).</summary>
    public TextStyle With(double? fontSize = null, AnnotationColor? color = null, bool? bold = null, bool? italic = null) =>
        new(fontSize ?? FontSize, StandardFontMetrics.FontOf(bold ?? IsBold, italic ?? IsItalic), color ?? Color);
}

/// <summary>A run of characters with one style.</summary>
public readonly record struct TextRun(int Length, TextStyle Style);

/// <summary>
/// Text with character formats (rich text of a text box): runs cover the text exactly, adjacent runs with the same style
/// are merged, an empty text keeps one empty run with the style of what will be typed. Immutable, compared by value.
/// Operations work on the plain text indices, so a WPF text box can stay the input engine.
/// </summary>
public sealed class StyledText : IEquatable<StyledText>
{
    private readonly TextRun[] _runs;

    private StyledText(string text, TextRun[] runs)
    {
        Text = text;
        _runs = runs;
    }

    public string Text { get; }

    public IReadOnlyList<TextRun> Runs => _runs;

    public int Length => Text.Length;

    /// <summary>All characters have the same style.</summary>
    public bool IsUniform => _runs.Length <= 1;

    /// <summary>Style of the first character (of the empty text: of what will be typed).</summary>
    public TextStyle FirstStyle => _runs[0].Style;

    public static StyledText Plain(string? text, TextStyle style) => new(text ?? string.Empty, new[] { new TextRun((text ?? string.Empty).Length, style) });

    /// <summary>Text and runs; run lengths that do not add up to the text are fixed (the last run is cut or extended).</summary>
    public static StyledText Create(string? text, IEnumerable<TextRun> runs, TextStyle fallback)
    {
        text ??= string.Empty;
        var styles = new TextStyle[text.Length];
        var pos = 0;
        var last = fallback;
        foreach (var run in runs)
        {
            last = run.Style;
            for (var i = 0; i < run.Length && pos < styles.Length; i++)
            {
                styles[pos++] = run.Style;
            }
        }

        while (pos < styles.Length)
        {
            styles[pos++] = last;
        }

        return FromStyles(text, styles, text.Length == 0 ? last : fallback);
    }

    /// <summary>Style of character <paramref name="index"/> (clamped to the text).</summary>
    public TextStyle StyleAt(int index)
    {
        var pos = 0;
        foreach (var run in _runs)
        {
            if (index < pos + run.Length)
            {
                return run.Style;
            }

            pos += run.Length;
        }

        return _runs[^1].Style;
    }

    /// <summary>The style new text at a caret takes: that of the character before it (at the start: the first one).</summary>
    public TextStyle StyleBefore(int caret) => caret > 0 ? StyleAt(caret - 1) : StyleAt(0);

    /// <summary>Styles of the characters [start, end) (the style before <paramref name="start"/> for an empty range).</summary>
    public IEnumerable<TextStyle> StylesIn(int start, int end)
    {
        (start, end) = Range(start, end);
        if (start == end)
        {
            yield return StyleBefore(start);
            yield break;
        }

        for (var i = start; i < end; i++)
        {
            yield return StyleAt(i);
        }
    }

    /// <summary>Replaces [start, start + removed) with <paramref name="inserted"/> in <paramref name="style"/>.</summary>
    public StyledText Replace(int start, int removed, string inserted, TextStyle style)
    {
        start = Math.Clamp(start, 0, Length);
        removed = Math.Clamp(removed, 0, Length - start);
        var styles = PerChar().ToList();
        styles.RemoveRange(start, removed);
        styles.InsertRange(start, Enumerable.Repeat(style, inserted.Length));
        var text = Text.Remove(start, removed).Insert(start, inserted);
        return FromStyles(text, styles.ToArray(), text.Length == 0 ? style : FirstStyle);
    }

    /// <summary>Changes the style of [start, end); the whole text (and the style of an empty text) if the range covers it.</summary>
    public StyledText ApplyStyle(int start, int end, Func<TextStyle, TextStyle> change)
    {
        (start, end) = Range(start, end);
        if (Length == 0)
        {
            return new StyledText(string.Empty, new[] { new TextRun(0, change(FirstStyle)) });
        }

        var styles = PerChar();
        for (var i = start; i < end; i++)
        {
            styles[i] = change(styles[i]);
        }

        return FromStyles(Text, styles, FirstStyle);
    }

    /// <summary>Changes every character's style.</summary>
    public StyledText MapStyles(Func<TextStyle, TextStyle> change) => ApplyStyle(0, Length, change);

    /// <summary>Line breaks as "\n" (a "\r\n" pair keeps the style of its "\n").</summary>
    public StyledText NormalizeNewlines()
    {
        if (!Text.Contains('\r', StringComparison.Ordinal))
        {
            return this;
        }

        var text = new StringBuilder(Length);
        var styles = new List<TextStyle>(Length);
        var per = PerChar();
        for (var i = 0; i < Length; i++)
        {
            if (Text[i] == '\r')
            {
                if (i + 1 < Length && Text[i + 1] == '\n')
                {
                    continue; // the "\n" follows
                }

                text.Append('\n');
            }
            else
            {
                text.Append(Text[i]);
            }

            styles.Add(per[i]);
        }

        return FromStyles(text.ToString(), styles.ToArray(), FirstStyle);
    }

    /// <summary>Line breaks as "\r\n" (what a WPF text box with AcceptsReturn holds).</summary>
    public StyledText ToCrLf()
    {
        var normalized = NormalizeNewlines();
        if (!normalized.Text.Contains('\n', StringComparison.Ordinal))
        {
            return normalized;
        }

        var text = new StringBuilder(normalized.Length + 8);
        var styles = new List<TextStyle>(normalized.Length + 8);
        var per = normalized.PerChar();
        for (var i = 0; i < normalized.Length; i++)
        {
            if (normalized.Text[i] == '\n')
            {
                text.Append('\r');
                styles.Add(per[i]);
            }

            text.Append(normalized.Text[i]);
            styles.Add(per[i]);
        }

        return FromStyles(text.ToString(), styles.ToArray(), FirstStyle);
    }

    /// <summary>
    /// Compact form of the runs for the PDF (private key of the text box): "length,size,font,RRGGBB" per run, separated by
    /// ";" (font: 0 regular, 1 bold, 2 italic, 3 bold italic). Invariant culture.
    /// </summary>
    public string SerializeRuns() => string.Join(";", _runs.Select(r => string.Create(CultureInfo.InvariantCulture,
        $"{r.Length},{r.Style.FontSize:0.##},{(int)r.Style.Font},{r.Style.Color.ToHex().TrimStart('#')}")));

    /// <summary>Runs read back with <see cref="SerializeRuns"/>; null if the string is broken.</summary>
    public static StyledText? ParseRuns(string text, string serialized, TextStyle fallback)
    {
        var runs = new List<TextRun>();
        foreach (var part in serialized.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split(',');
            if (f.Length != 4
                || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) || length < 0
                || !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var size)
                || !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var font) || font is < 0 or > 3)
            {
                return null;
            }

            var color = AnnotationColor.ParseOrDefault(f[3], fallback.Color);
            runs.Add(new TextRun(length, new TextStyle(TextBoxAnnotation.ClampFontSize(size), (TextBoxFont)font, color)));
        }

        return runs.Count == 0 || runs.Sum(r => r.Length) != text.Length ? null : Create(text, runs, fallback);
    }

    public bool Equals(StyledText? other) =>
        other is not null && string.Equals(Text, other.Text, StringComparison.Ordinal) && _runs.AsSpan().SequenceEqual(other._runs);

    public override bool Equals(object? obj) => Equals(obj as StyledText);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Text, StringComparer.Ordinal);
        foreach (var run in _runs)
        {
            hash.Add(run);
        }

        return hash.ToHashCode();
    }

    public override string ToString() => $"'{Text}' ({_runs.Length} runs)";

    private TextStyle[] PerChar()
    {
        var styles = new TextStyle[Length];
        var pos = 0;
        foreach (var run in _runs)
        {
            for (var i = 0; i < run.Length; i++)
            {
                styles[pos++] = run.Style;
            }
        }

        return styles;
    }

    private (int Start, int End) Range(int start, int end)
    {
        (start, end) = (Math.Min(start, end), Math.Max(start, end));
        return (Math.Clamp(start, 0, Length), Math.Clamp(end, 0, Length));
    }

    private static StyledText FromStyles(string text, TextStyle[] styles, TextStyle emptyStyle)
    {
        if (text.Length == 0)
        {
            return new StyledText(string.Empty, new[] { new TextRun(0, emptyStyle) });
        }

        var runs = new List<TextRun>();
        var start = 0;
        for (var i = 1; i <= styles.Length; i++)
        {
            if (i == styles.Length || styles[i] != styles[start])
            {
                runs.Add(new TextRun(i - start, styles[start]));
                start = i;
            }
        }

        return new StyledText(text, runs.ToArray());
    }
}
