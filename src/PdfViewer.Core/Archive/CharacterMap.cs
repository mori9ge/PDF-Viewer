namespace PdfViewer.Core.Archive;

/// <summary>
/// The character map (CMap) of a composite font: how the bytes of a string become character identifiers (ISO 32000-1, 9.7.5). Read are
/// the identity maps and embedded ones; the predefined maps for East Asian text are not part of the program.
/// </summary>
internal sealed class CharacterMap
{
    private readonly record struct Range(int Bytes, long First, long Last, int Cid);

    private readonly List<Range> _spaces = new();
    private readonly List<Range> _ranges = new();
    private readonly CharacterMap? _base;
    private readonly Range[] _sorted = Array.Empty<Range>();
    private readonly bool _isIdentity;

    private CharacterMap(bool isIdentity) => _isIdentity = isIdentity;

    /// <summary>"Identity-H" and "Identity-V": two bytes are the identifier.</summary>
    public static CharacterMap Identity { get; } = new(isIdentity: true);

    /// <summary>The writing direction the map itself states.</summary>
    public int WritingMode { get; private set; }

    /// <summary>The map of a font, or null if it is not known here or damaged.</summary>
    public static CharacterMap? Of(PdfGraph graph, Security.PdfValue? encoding, int depth = 0)
    {
        if (graph.Name(encoding) is { } name)
        {
            return name is "/Identity-H" or "/Identity-V" ? Identity : null;
        }

        if (depth > 4 || graph.Stream(encoding) is not { } stream || StreamCodec.Decode(graph, stream) is not { } data)
        {
            return null;
        }

        var use = ((Security.PdfDict)stream.Value)["/UseCMap"];
        var based = use is null ? null : Of(graph, use, depth + 1);
        return use is not null && based is null ? null : new CharacterMap(data, based);
    }

    private CharacterMap(byte[] data, CharacterMap? based)
    {
        _base = based;
        var tokens = new ContentTokenizer(data);
        var operands = new List<ContentToken>();
        for (var token = tokens.Next(); token.Kind != ContentTokenKind.End; token = tokens.Next())
        {
            if (token.Kind != ContentTokenKind.Word)
            {
                operands.Add(token);
                continue;
            }

            switch (token.Text)
            {
                case "endcodespacerange":
                    for (var i = 0; i + 1 < operands.Count; i += 2)
                    {
                        Add(_spaces, operands[i], operands[i + 1], 0);
                    }

                    break;
                case "endcidrange":
                    for (var i = 0; i + 2 < operands.Count; i += 3)
                    {
                        Add(_ranges, operands[i], operands[i + 1], (int)operands[i + 2].Number);
                    }

                    break;
                case "endcidchar":
                    for (var i = 0; i + 1 < operands.Count; i += 2)
                    {
                        Add(_ranges, operands[i], operands[i], (int)operands[i + 1].Number);
                    }

                    break;
                case "def" when operands.Count >= 2 && operands[^2].Text == "/WMode":
                    WritingMode = (int)operands[^1].Number;
                    break;
            }

            operands.Clear();
        }

        _sorted = _ranges.OrderBy(r => r.Bytes).ThenBy(r => r.First).ToArray();
    }

    /// <summary>The largest identifier (PDF/A allows 65535).</summary>
    public long LargestCid => Math.Max(_base?.LargestCid ?? 0, _ranges.Count == 0 ? 0 : _ranges.Max(r => r.Cid + r.Last - r.First));

    private static void Add(List<Range> target, ContentToken first, ContentToken last, int cid)
    {
        if (first.Bytes is { Length: > 0 and <= 4 } a && last.Bytes is { } b && a.Length == b.Length)
        {
            target.Add(new Range(a.Length, Value(a), Value(b), cid));
        }
    }

    private static long Value(ReadOnlySpan<byte> bytes)
    {
        long value = 0;
        foreach (var b in bytes)
        {
            value = (value << 8) | b;
        }

        return value;
    }

    /// <summary>The identifiers of the characters in a string; -1 for bytes the map does not know.</summary>
    public void Read(ReadOnlySpan<byte> text, HashSet<int> cids)
    {
        for (var at = 0; at < text.Length;)
        {
            var length = _isIdentity ? 2 : CodeLength(text[at..]);
            if (at + length > text.Length)
            {
                cids.Add(-1);
                return;
            }

            cids.Add(Cid(length, Value(text.Slice(at, length))));
            at += length;
        }
    }

    private int CodeLength(ReadOnlySpan<byte> text)
    {
        if (_isIdentity)
        {
            return 2;
        }

        for (var length = 1; length <= Math.Min(4, text.Length); length++)
        {
            foreach (var space in _spaces)
            {
                if (space.Bytes == length && IsInside(space, text[..length]))
                {
                    return length;
                }
            }
        }

        return _base?.CodeLength(text) ?? (_spaces.Count > 0 ? _spaces.Min(s => s.Bytes) : 1);
    }

    /// <summary>Every byte lies between those of the first and the last code.</summary>
    private static bool IsInside(Range space, ReadOnlySpan<byte> code)
    {
        for (var i = 0; i < code.Length; i++)
        {
            var shift = 8 * (code.Length - 1 - i);
            if (code[i] < ((space.First >> shift) & 0xFF) || code[i] > ((space.Last >> shift) & 0xFF))
            {
                return false;
            }
        }

        return true;
    }

    private int Cid(int bytes, long code)
    {
        if (_isIdentity)
        {
            return (int)code;
        }

        var (low, high) = (0, _sorted.Length - 1);
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var range = _sorted[middle];
            if (range.Bytes < bytes || (range.Bytes == bytes && range.Last < code))
            {
                low = middle + 1;
            }
            else if (range.Bytes > bytes || range.First > code)
            {
                high = middle - 1;
            }
            else
            {
                return (int)(range.Cid + code - range.First);
            }
        }

        return _base?.Cid(bytes, code) ?? 0;
    }
}
