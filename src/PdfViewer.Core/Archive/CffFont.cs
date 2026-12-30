using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Archive;

/// <summary>A font in the Compact Font Format (Adobe Technical Notes 5176 and 5177): names, encoding, character identifiers and widths.</summary>
internal sealed class CffFont : FontProgram
{
    private readonly List<FontData> _glyphs;
    private readonly List<FontData> _globalSubroutines;
    private readonly List<FontData> _strings;
    private readonly Private[] _privates;
    private readonly Func<int, int> _privateOf;
    private readonly int[] _charset;
    private readonly Dictionary<int, int> _glyphOfSid = new();
    private readonly double _scale;

    private sealed record Private(double DefaultWidth, double NominalWidth, List<FontData> Subroutines);

    /// <exception cref="InvalidDataException">The font is damaged or uses something that is not read here.</exception>
    public CffFont(byte[] file)
    {
        var data = new FontData(file);
        var at = (int)data.U8(2);
        ReadIndex(data, ref at);
        var top = ReadDict(ReadIndex(data, ref at) is { Count: > 0 } tops ? tops[0] : throw new InvalidDataException());
        _strings = ReadIndex(data, ref at);
        _globalSubroutines = ReadIndex(data, ref at);
        _glyphs = IndexAt(data, top.GetValueOrDefault(17));
        if (_glyphs.Count == 0)
        {
            throw new InvalidDataException();
        }

        _scale = top.TryGetValue(1207, out var matrix) && matrix.Length == 6 && matrix[0] > 0 ? matrix[0] * 1000 : 1;
        IsCid = top.ContainsKey(1230);
        if (IsCid)
        {
            var fonts = IndexAt(data, top.GetValueOrDefault(1236)).ConvertAll(ReadDict);
            _privates = fonts.Select(f => ReadPrivate(data, f)).ToArray();
            var select = ReadSelect(data, top.GetValueOrDefault(1237));
            _privateOf = glyph => select[glyph];
        }
        else
        {
            _privates = new[] { ReadPrivate(data, top) };
            _privateOf = _ => 0;
        }

        _charset = ReadCharset(data, top.TryGetValue(15, out var charset) ? (int)charset[0] : 0);
        for (var glyph = 0; glyph < _charset.Length; glyph++)
        {
            _glyphOfSid.TryAdd(_charset[glyph], glyph);
        }

        if (!IsCid)
        {
            BuiltInEncoding = ReadEncoding(data, top.TryGetValue(16, out var encoding) ? (int)encoding[0] : 0);
        }
    }

    public bool IsCid { get; }

    public override int GlyphCount => _glyphs.Count;

    public override string?[]? BuiltInEncoding { get; }

    public override int Glyph(string name)
    {
        for (var glyph = 0; glyph < (IsCid ? 0 : _charset.Length); glyph++)
        {
            if (String(_charset[glyph]) == name)
            {
                return glyph;
            }
        }

        return -1;
    }

    public override int GlyphOfCid(int cid) => IsCid ? _glyphOfSid.GetValueOrDefault(cid, -1) : base.GlyphOfCid(cid);

    public string? Name(int glyph) => glyph >= 0 && glyph < _charset.Length && !IsCid ? String(_charset[glyph]) : null;

    private string? String(int sid) =>
        sid < GlyphNames.Standard.Length ? GlyphNames.Standard[sid]
        : sid - GlyphNames.Standard.Length < _strings.Count ? Encoding.Latin1.GetString(_strings[sid - GlyphNames.Standard.Length].Span) : null;

    // ---------------------------------------------------------------- structure

    private static List<FontData> IndexAt(FontData data, double[]? offset)
    {
        var at = offset is { Length: > 0 } && offset[0] > 0 ? (int)offset[0] : throw new InvalidDataException();
        return ReadIndex(data, ref at);
    }

    private static List<FontData> ReadIndex(FontData data, ref int at)
    {
        var count = data.U16(at);
        at += 2;
        if (count == 0)
        {
            return new List<FontData>();
        }

        var size = data.U8(at++);
        if (size is < 1 or > 4)
        {
            throw new InvalidDataException();
        }

        var offsets = at;
        var first = at + ((count + 1) * size) - 1;
        long Offset(int i)
        {
            long value = 0;
            for (var k = 0; k < size; k++)
            {
                value = (value << 8) | data.U8(offsets + (i * size) + k);
            }

            return value;
        }

        var result = new List<FontData>(count);
        for (var i = 0; i < count; i++)
        {
            var (from, to) = (Offset(i), Offset(i + 1));
            result.Add(data.Slice(first + from, to - from));
        }

        at = checked((int)(first + Offset(count)));
        return result;
    }

    /// <summary>Operators (two-byte ones as 1200 + n) and their operands.</summary>
    private static Dictionary<int, double[]> ReadDict(FontData data)
    {
        var result = new Dictionary<int, double[]>();
        var operands = new List<double>();
        for (var at = 0; at < data.Length;)
        {
            int b = data.U8(at++);
            switch (b)
            {
                case <= 21:
                    result[b == 12 ? 1200 + data.U8(at++) : b] = operands.ToArray();
                    operands.Clear();
                    break;
                case 28:
                    operands.Add(data.S16(at));
                    at += 2;
                    break;
                case 29:
                    operands.Add((int)data.U32(at));
                    at += 4;
                    break;
                case 30:
                    operands.Add(ReadReal(data, ref at));
                    break;
                case >= 32 and <= 246:
                    operands.Add(b - 139);
                    break;
                case >= 247 and <= 250:
                    operands.Add(((b - 247) * 256) + data.U8(at++) + 108);
                    break;
                case >= 251 and <= 254:
                    operands.Add((-(b - 251) * 256) - data.U8(at++) - 108);
                    break;
                default:
                    throw new InvalidDataException();
            }
        }

        return result;
    }

    private static double ReadReal(FontData data, ref int at)
    {
        var text = new StringBuilder();
        while (true)
        {
            var b = data.U8(at++);
            foreach (var nibble in new[] { b >> 4, b & 15 })
            {
                switch (nibble)
                {
                    case <= 9: text.Append(nibble); break;
                    case 10: text.Append('.'); break;
                    case 11: text.Append('E'); break;
                    case 12: text.Append("E-"); break;
                    case 14: text.Append('-'); break;
                    default:
                        return double.TryParse(text.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : throw new InvalidDataException();
                }
            }
        }
    }

    private static Private ReadPrivate(FontData data, Dictionary<int, double[]> font)
    {
        if (!font.TryGetValue(18, out var place) || place.Length != 2)
        {
            return new Private(0, 0, new List<FontData>());
        }

        var dict = ReadDict(data.Slice((long)place[1], (long)place[0]));
        var subroutines = new List<FontData>();
        if (dict.TryGetValue(19, out var offset) && offset.Length == 1)
        {
            var at = (int)(place[1] + offset[0]);
            subroutines = ReadIndex(data, ref at);
        }

        return new Private(dict.GetValueOrDefault(20) is [var width] ? width : 0, dict.GetValueOrDefault(21) is [var nominal] ? nominal : 0, subroutines);
    }

    private int[] ReadSelect(FontData data, double[]? offset)
    {
        var at = offset is { Length: 1 } ? (int)offset[0] : throw new InvalidDataException();
        var result = new int[_glyphs.Count];
        switch (data.U8(at))
        {
            case 0:
                for (var glyph = 0; glyph < result.Length; glyph++)
                {
                    result[glyph] = data.U8(at + 1 + glyph);
                }

                break;
            case 3:
                for (int i = 0, ranges = data.U16(at + 1); i < ranges; i++)
                {
                    var entry = at + 3 + (3 * i);
                    for (var glyph = data.U16(entry); glyph < Math.Min(data.U16(entry + 3), result.Length); glyph++)
                    {
                        result[glyph] = data.U8(entry + 2);
                    }
                }

                break;
            default:
                throw new InvalidDataException();
        }

        return result;
    }

    private int[] ReadCharset(FontData data, int at)
    {
        var result = new int[_glyphs.Count];
        if (at <= 2)
        {
            if (at != 0 || IsCid)
            {
                throw new InvalidDataException(); // the predefined ones of expert fonts
            }

            return Enumerable.Range(0, Math.Min(229, result.Length)).ToArray();
        }

        var format = data.U8(at++);
        for (var glyph = 1; glyph < result.Length;)
        {
            var first = data.U16(at);
            at += 2;
            var more = 0;
            if (format is 1 or 2)
            {
                more = format == 1 ? data.U8(at) : data.U16(at);
                at += format;
            }
            else if (format != 0)
            {
                throw new InvalidDataException();
            }

            for (var i = 0; i <= more && glyph < result.Length; i++)
            {
                result[glyph++] = first + i;
            }
        }

        return result;
    }

    private string?[]? ReadEncoding(FontData data, int at)
    {
        if (at <= 1)
        {
            return at == 0 ? GlyphNames.StandardEncoding : null;
        }

        var result = new string?[256];
        var format = data.U8(at++);
        int glyph = 1, count = data.U8(at++);
        for (var i = 0; i < count; i++)
        {
            var code = data.U8(at++);
            var more = (format & 0x7F) == 1 ? data.U8(at++) : 0;
            for (var k = 0; k <= more && code + k < 256; k++)
            {
                result[code + k] = Name(glyph++);
            }
        }

        if ((format & 0x80) != 0)
        {
            for (int i = 0, supplements = data.U8(at++); i < supplements; i++, at += 3)
            {
                result[data.U8(at)] = String(data.U16(at + 1));
            }
        }

        return result;
    }

    // ---------------------------------------------------------------- widths

    public override double? Width(int glyph)
    {
        if (glyph < 0 || glyph >= _glyphs.Count || _privateOf(glyph) >= _privates.Length)
        {
            return null;
        }

        var font = _privates[_privateOf(glyph)];
        var steps = 0;
        try
        {
            return FirstOperator(_glyphs[glyph], font, new List<double>(), 0, ref steps) is { } extra ? ((double.IsNaN(extra) ? font.DefaultWidth : font.NominalWidth + extra) * _scale) : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The width stands before the operands of the first operator that empties the stack (Technical Note 5177, 3.1): the operand too many,
    /// NaN if there is none, null if the glyph is not understood or goes on in the calling routine.
    /// </summary>
    private double? FirstOperator(FontData code, Private font, List<double> stack, int depth, ref int steps)
    {
        for (var at = 0; at < code.Length;)
        {
            if (++steps > 10_000 || stack.Count > 512)
            {
                return null;
            }

            int b = code.U8(at++);
            switch (b)
            {
                case 28:
                    stack.Add(code.S16(at));
                    at += 2;
                    break;
                case >= 32 and <= 246:
                    stack.Add(b - 139);
                    break;
                case >= 247 and <= 250:
                    stack.Add(((b - 247) * 256) + code.U8(at++) + 108);
                    break;
                case >= 251 and <= 254:
                    stack.Add((-(b - 251) * 256) - code.U8(at++) - 108);
                    break;
                case 255:
                    stack.Add((int)code.U32(at) / 65536.0);
                    at += 4;
                    break;
                case 10 or 29:
                    var routines = b == 10 ? font.Subroutines : _globalSubroutines;
                    if (stack.Count == 0 || depth > 10)
                    {
                        return null;
                    }

                    var index = (int)stack[^1] + (routines.Count < 1240 ? 107 : routines.Count < 33900 ? 1131 : 32768);
                    stack.RemoveAt(stack.Count - 1);
                    if (index < 0 || index >= routines.Count)
                    {
                        return null;
                    }

                    if (FirstOperator(routines[index], font, stack, depth + 1, ref steps) is { } found)
                    {
                        return found;
                    }

                    break;
                case 11:
                    return null; // back to the caller, which goes on
                case 1 or 3 or 18 or 23 or 19 or 20: // stems and masks: pairs
                    return stack.Count % 2 == 1 ? stack[0] : double.NaN;
                case 21: // rmoveto
                    return stack.Count > 2 ? stack[0] : double.NaN;
                case 4 or 22: // vmoveto, hmoveto
                    return stack.Count > 1 ? stack[0] : double.NaN;
                case 14: // endchar, with four operands an accented letter
                    return stack.Count is 1 or 5 ? stack[0] : double.NaN;
                default:
                    return null;
            }
        }

        return null;
    }
}
