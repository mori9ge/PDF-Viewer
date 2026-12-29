using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Archive;

/// <summary>A Type 1 font (Adobe Type 1 Font Format, 1990): encoding, glyph names and widths.</summary>
internal sealed class Type1Font : FontProgram
{
    private readonly List<double?> _widths = new();
    private readonly Dictionary<string, int> _glyphs = new(StringComparer.Ordinal);

    /// <exception cref="InvalidDataException">The font is damaged.</exception>
    public Type1Font(byte[] file)
    {
        file = WithoutSegments(file);
        var marker = file.AsSpan().IndexOf("eexec"u8);
        if (marker < 0 || !file.AsSpan(0, Math.Min(file.Length, 64)).StartsWith("%!"u8))
        {
            throw new InvalidDataException();
        }

        var clear = Encoding.Latin1.GetString(file, 0, marker);
        BuiltInEncoding = ReadEncoding(clear);
        var scale = ReadScale(clear);
        ReadGlyphs(Decrypt(Encrypted(file, marker + 5), 55665, 4), scale);
        if (_glyphs.Count == 0)
        {
            throw new InvalidDataException();
        }
    }

    public override int GlyphCount => _widths.Count;

    public override string?[]? BuiltInEncoding { get; }

    public override double? Width(int glyph) => glyph >= 0 && glyph < _widths.Count ? _widths[glyph] : null;

    public override int Glyph(string name) => _glyphs.GetValueOrDefault(name, -1);

    /// <summary>The headers of a PFB file are not part of the font.</summary>
    private static byte[] WithoutSegments(byte[] file)
    {
        if (file.Length < 6 || file[0] != 0x80)
        {
            return file;
        }

        using var result = new MemoryStream();
        for (var at = 0; at + 6 <= file.Length && file[at] == 0x80 && file[at + 1] is 1 or 2;)
        {
            var length = BitConverter.ToInt32(file, at + 2);
            if (length < 0 || length > file.Length - at - 6)
            {
                break;
            }

            result.Write(file, at + 6, length);
            at += 6 + length;
        }

        return result.ToArray();
    }

    private static byte[] Encrypted(byte[] file, int at)
    {
        while (at < file.Length && file[at] is 32 or 9 or 10 or 13)
        {
            at++;
        }

        var data = file.AsSpan(at);
        if (data.Length < 4)
        {
            throw new InvalidDataException();
        }

        var isHex = true;
        foreach (var b in data[..4])
        {
            isHex &= char.IsAsciiHexDigit((char)b);
        }

        if (!isHex)
        {
            return data.ToArray();
        }

        var digits = Encoding.Latin1.GetString(data).Where(char.IsAsciiHexDigit).ToArray();
        return Convert.FromHexString(digits.AsSpan(0, digits.Length / 2 * 2));
    }

    private static byte[] Decrypt(ReadOnlySpan<byte> data, int key, int skip)
    {
        var result = new byte[data.Length];
        for (var i = 0; i < data.Length; i++)
        {
            result[i] = (byte)(data[i] ^ (key >> 8));
            key = (((data[i] + key) * 52845) + 22719) & 0xFFFF;
        }

        return skip <= result.Length ? result[skip..] : Array.Empty<byte>();
    }

    private static double ReadScale(string clear)
    {
        var at = clear.IndexOf("/FontMatrix", StringComparison.Ordinal);
        var open = at < 0 ? -1 : clear.AsSpan(at).IndexOfAny('[', '{') is >= 0 and var i ? at + i : -1;
        if (open < 0)
        {
            return 1;
        }

        var first = clear[(open + 1)..Math.Min(clear.Length, open + 40)].Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0 ? value * 1000 : 1;
    }

    private static string?[]? ReadEncoding(string clear)
    {
        var at = clear.IndexOf("/Encoding", StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var tokens = new ContentTokenizer(Encoding.Latin1.GetBytes(clear[(at + 9)..]));
        var token = tokens.Next();
        if (token.Text == "StandardEncoding")
        {
            return GlyphNames.StandardEncoding;
        }

        var result = new string?[256];
        for (var previous = token; token.Kind != ContentTokenKind.End && token.Text is not ("def" or "readonly"); previous = token, token = tokens.Next())
        {
            if (token.Kind == ContentTokenKind.Name && previous is { Kind: ContentTokenKind.Number, Number: >= 0 and < 256 })
            {
                result[(int)previous.Number] = PdfGraph.Decode(token.Text);
            }
        }

        return result;
    }

    /// <summary>"/name length RD bytes ND" for every glyph after /CharStrings.</summary>
    private void ReadGlyphs(byte[] data, double scale)
    {
        var skip = 4;
        var lenIv = data.AsSpan().IndexOf("/lenIV"u8);
        if (lenIv >= 0)
        {
            var value = new ContentTokenizer(data) { Position = lenIv + 6 }.Next();
            skip = value.Kind == ContentTokenKind.Number && value.Number is >= 0 and < 100 ? (int)value.Number : 4;
        }

        var start = data.AsSpan().IndexOf("/CharStrings"u8);
        if (start < 0)
        {
            throw new InvalidDataException();
        }

        var tokens = new ContentTokenizer(data) { Position = start + 12 };
        while (true)
        {
            var token = tokens.Next();
            if (token.Kind == ContentTokenKind.End || (token.Text == "end" && _glyphs.Count > 0))
            {
                return;
            }

            if (token.Kind != ContentTokenKind.Name)
            {
                continue;
            }

            var length = tokens.Next();
            if (length.Kind != ContentTokenKind.Number || tokens.Next().Kind != ContentTokenKind.Word)
            {
                continue;
            }

            var from = tokens.Position + 1; // exactly one space
            if (length.Number < 0 || from + length.Number > data.Length)
            {
                return;
            }

            var code = Decrypt(data.AsSpan(from, (int)length.Number), 4330, skip);
            if (_glyphs.TryAdd(PdfGraph.Decode(token.Text), _widths.Count))
            {
                _widths.Add(ReadWidth(code) * scale);
            }

            tokens.Position = from + (int)length.Number;
        }
    }

    /// <summary>The operands of hsbw or sbw, the first command of every glyph.</summary>
    private static double? ReadWidth(byte[] code)
    {
        var stack = new List<double>();
        for (var at = 0; at < code.Length;)
        {
            int b = code[at++];
            switch (b)
            {
                case 13:
                    return stack.Count >= 2 ? stack[1] : null;
                case 12 when at < code.Length && code[at] == 7:
                    return stack.Count >= 4 ? stack[2] : null;
                case 12 when at < code.Length && code[at] == 12 && stack.Count >= 2 && stack[^1] != 0:
                    at++;
                    stack[^2] /= stack[^1];
                    stack.RemoveAt(stack.Count - 1);
                    break;
                case >= 32 and <= 246:
                    stack.Add(b - 139);
                    break;
                case >= 247 and <= 250 when at < code.Length:
                    stack.Add(((b - 247) * 256) + code[at++] + 108);
                    break;
                case >= 251 and <= 254 when at < code.Length:
                    stack.Add((-(b - 251) * 256) - code[at++] - 108);
                    break;
                case 255 when at + 4 <= code.Length:
                    stack.Add(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(code.AsSpan(at)));
                    at += 4;
                    break;
                default:
                    return null;
            }
        }

        return null;
    }
}
