using System.Text;

namespace PdfViewer.Core.Annotations;

/// <summary>Character formats of a comment (decision 185): what the buttons of the card offer.</summary>
[Flags]
public enum CommentStyle : byte
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
}

/// <summary>Consecutive characters with the same formats.</summary>
public readonly record struct CommentRun(int Length, CommentStyle Style);

/// <summary>
/// The text of a comment with its character formats, immutable and compared by value. There is one form for each look: runs cover the
/// text exactly, neighbors differ, line breaks have no format, and text without any format has no runs.
/// </summary>
public sealed class CommentContent : IEquatable<CommentContent>
{
    public const CommentStyle AllStyles = CommentStyle.Bold | CommentStyle.Italic | CommentStyle.Underline;

    public static readonly CommentContent Empty = new(string.Empty, Array.Empty<CommentRun>());

    private readonly CommentRun[] _runs;

    private CommentContent(string text, CommentRun[] runs)
    {
        Text = text;
        _runs = runs;
    }

    public string Text { get; }

    /// <summary>Empty if nothing is formatted.</summary>
    public IReadOnlyList<CommentRun> Runs => _runs;

    public bool IsFormatted => _runs.Length > 0;

    /// <summary>The text as it is, without formats.</summary>
    public static CommentContent Plain(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? Empty : new CommentContent(text, Array.Empty<CommentRun>());
    }

    /// <summary>
    /// Text as it was typed, with its formats: the same corrections as <see cref="CommentText.Normalize"/>, at most
    /// <see cref="CommentText.MaxLength"/> characters. Characters beyond the last run have no format.
    /// </summary>
    public static CommentContent Create(string text, IEnumerable<CommentRun> runs)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(runs);
        var typed = new CommentStyle[text.Length];
        var position = 0;
        foreach (var run in runs)
        {
            var end = (int)Math.Clamp((long)position + run.Length, position, typed.Length);
            Array.Fill(typed, run.Style & AllStyles, position, end - position);
            position = end;
        }

        var kept = new StringBuilder(text.Length);
        var styles = new List<CommentStyle>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    continue; // the "\n" follows
                }

                c = '\n';
            }

            if (c is '\n' or '\t' || !char.IsControl(c))
            {
                kept.Append(c);
                styles.Add(c == '\n' ? CommentStyle.None : typed[i]);
            }
        }

        if (kept.Length > CommentText.MaxLength)
        {
            kept.Length = char.IsHighSurrogate(kept[CommentText.MaxLength - 1]) ? CommentText.MaxLength - 1 : CommentText.MaxLength;
        }

        return FromStyles(kept.ToString(), styles);
    }

    /// <summary>One style per character of a text that is already normalized; more styles than characters are ignored.</summary>
    internal static CommentContent FromStyles(string text, IReadOnlyList<CommentStyle> styles)
    {
        var runs = new List<CommentRun>();
        for (var i = 0; i < text.Length; i++)
        {
            var style = text[i] == '\n' ? CommentStyle.None : styles[i];
            if (runs.Count > 0 && runs[^1].Style == style)
            {
                runs[^1] = new CommentRun(runs[^1].Length + 1, style);
            }
            else
            {
                runs.Add(new CommentRun(1, style));
            }
        }

        return runs.TrueForAll(r => r.Style == CommentStyle.None) ? Plain(text) : new CommentContent(text, runs.ToArray());
    }

    /// <summary>The pieces of the text with their formats, in order.</summary>
    public IEnumerable<(string Text, CommentStyle Style)> Pieces()
    {
        if (!IsFormatted)
        {
            return Text.Length == 0 ? Array.Empty<(string, CommentStyle)>() : new[] { (Text, CommentStyle.None) };
        }

        return Split();

        IEnumerable<(string, CommentStyle)> Split()
        {
            var position = 0;
            foreach (var run in _runs)
            {
                yield return (Text.Substring(position, run.Length), run.Style);
                position += run.Length;
            }
        }
    }

    public bool Equals(CommentContent? other) =>
        other is not null && string.Equals(Text, other.Text, StringComparison.Ordinal) && _runs.AsSpan().SequenceEqual(other._runs);

    public override bool Equals(object? obj) => Equals(obj as CommentContent);

    public override int GetHashCode() => HashCode.Combine(Text.GetHashCode(StringComparison.Ordinal), _runs.Length);

    /// <summary>Never the text: it must not reach the log by accident.</summary>
    public override string ToString() => nameof(CommentContent);
}
