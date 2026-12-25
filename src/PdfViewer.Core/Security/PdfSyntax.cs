using System.Globalization;
using System.Text;

namespace PdfViewer.Core.Security;

/// <summary>A PDF object value (ISO 32000, 7.3) as far as rewriting a file needs it.</summary>
public abstract record PdfValue;

/// <summary>Number, boolean, null or another keyword, kept as written.</summary>
public sealed record PdfRaw(string Text) : PdfValue;

/// <summary>A name, kept as written (with "/" and #-escapes).</summary>
public sealed record PdfName(string Text) : PdfValue;

/// <summary>A string (literal or hexadecimal), as its bytes.</summary>
public sealed record PdfString(byte[] Bytes) : PdfValue;

/// <summary>An indirect reference "n g R".</summary>
public sealed record PdfRef(int Number, int Generation) : PdfValue;

public sealed record PdfArray(List<PdfValue> Items) : PdfValue;

/// <summary>A dictionary; keys in file order (names as written, with "/").</summary>
public sealed record PdfDict(List<KeyValuePair<string, PdfValue>> Entries) : PdfValue
{
    public PdfValue? this[string key] => Entries.FirstOrDefault(e => e.Key == key).Value;

    public void Set(string key, PdfValue value)
    {
        var i = Entries.FindIndex(e => e.Key == key);
        if (i >= 0)
        {
            Entries[i] = new(key, value);
        }
        else
        {
            Entries.Add(new(key, value));
        }
    }

    public bool Remove(string key) => Entries.RemoveAll(e => e.Key == key) > 0;
}

/// <summary>The file is not in the form this code rewrites (L4c: then nothing is written, decision 94).</summary>
public sealed class PdfSyntaxException : Exception
{
    public PdfSyntaxException()
    {
    }

    public PdfSyntaxException(string message)
        : base(message)
    {
    }

    public PdfSyntaxException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Reads and writes PDF object syntax (ISO 32000-1, 7.2/7.3): white space, comments, numbers, names, literal and hex
/// strings (escapes, nested parentheses), arrays, dictionaries, references. Used to rewrite files written by PDFium (L4c);
/// stream data is handled by the caller (it knows the length).
/// </summary>
public sealed class PdfParser
{
    private readonly byte[] _data;

    public PdfParser(byte[] data, int position)
    {
        _data = data;
        Position = position;
    }

    public int Position { get; set; }

    public static bool IsWhite(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;

    public static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

    /// <summary>Skips white space and comments.</summary>
    public void SkipWhite()
    {
        while (Position < _data.Length)
        {
            var b = _data[Position];
            if (IsWhite(b))
            {
                Position++;
            }
            else if (b == '%')
            {
                while (Position < _data.Length && _data[Position] is not (10 or 13))
                {
                    Position++;
                }
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>The next regular token (keyword or number) without consuming it, or null at a delimiter.</summary>
    public string? PeekWord()
    {
        var saved = Position;
        SkipWhite();
        var word = ReadWord();
        Position = saved;
        return word.Length == 0 ? null : word;
    }

    /// <summary>Reads a keyword or number (regular characters up to white space or a delimiter).</summary>
    public string ReadWord()
    {
        SkipWhite();
        var start = Position;
        while (Position < _data.Length && !IsWhite(_data[Position]) && !IsDelimiter(_data[Position]))
        {
            Position++;
        }

        return Encoding.Latin1.GetString(_data, start, Position - start);
    }

    public void Expect(string keyword)
    {
        var word = ReadWord();
        if (word != keyword)
        {
            throw new PdfSyntaxException($"„{keyword}“ erwartet, „{word}“ gefunden (Position {Position}).");
        }
    }

    public int ReadInt()
    {
        var word = ReadWord();
        return int.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new PdfSyntaxException($"Zahl erwartet, „{word}“ gefunden (Position {Position}).");
    }

    /// <summary>Reads one value; "n g R" becomes a <see cref="PdfRef"/>.</summary>
    public PdfValue ReadValue(int depth = 0)
    {
        if (depth > 256)
        {
            throw new PdfSyntaxException("Zu tief verschachtelte Objekte.");
        }

        SkipWhite();
        if (Position >= _data.Length)
        {
            throw new PdfSyntaxException("Unerwartetes Dateiende.");
        }

        var b = _data[Position];
        switch (b)
        {
            case (byte)'/':
                return new PdfName(ReadName());
            case (byte)'(':
                return new PdfString(ReadLiteralString());
            case (byte)'<' when Position + 1 < _data.Length && _data[Position + 1] == '<':
                return ReadDict(depth);
            case (byte)'<':
                return new PdfString(ReadHexString());
            case (byte)'[':
                Position++;
                var items = new List<PdfValue>();
                while (true)
                {
                    SkipWhite();
                    if (Position < _data.Length && _data[Position] == ']')
                    {
                        Position++;
                        return new PdfArray(items);
                    }

                    items.Add(ReadValue(depth + 1));
                }

            default:
                var word = ReadWord();
                if (word.Length == 0)
                {
                    throw new PdfSyntaxException($"Unerwartetes Zeichen „{(char)b}“ (Position {Position}).");
                }

                // A reference: two non-negative integers followed by R.
                if (IsUnsignedInt(word))
                {
                    var saved = Position;
                    var second = ReadWord();
                    if (IsUnsignedInt(second) && ReadWord() == "R")
                    {
                        return int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && int.TryParse(second, NumberStyles.None, CultureInfo.InvariantCulture, out var generation)
                            ? new PdfRef(number, generation)
                            : throw new PdfSyntaxException($"Ungültiger Verweis (Position {Position}).");
                    }

                    Position = saved;
                }

                return new PdfRaw(word);
        }
    }

    private PdfDict ReadDict(int depth)
    {
        Position += 2;
        var entries = new List<KeyValuePair<string, PdfValue>>();
        while (true)
        {
            SkipWhite();
            if (Position + 1 < _data.Length && _data[Position] == '>' && _data[Position + 1] == '>')
            {
                Position += 2;
                return new PdfDict(entries);
            }

            if (Position >= _data.Length || _data[Position] != '/')
            {
                throw new PdfSyntaxException($"Name als Schlüssel erwartet (Position {Position}).");
            }

            var key = ReadName();
            entries.Add(new(key, ReadValue(depth + 1)));
        }
    }

    private string ReadName()
    {
        var start = Position;
        Position++; // '/'
        while (Position < _data.Length && !IsWhite(_data[Position]) && !IsDelimiter(_data[Position]))
        {
            Position++;
        }

        return Encoding.Latin1.GetString(_data, start, Position - start);
    }

    private byte[] ReadLiteralString()
    {
        Position++; // '('
        var result = new List<byte>();
        var nesting = 0;
        while (true)
        {
            if (Position >= _data.Length)
            {
                throw new PdfSyntaxException("Nicht abgeschlossene Zeichenkette.");
            }

            var b = _data[Position++];
            switch (b)
            {
                case (byte)'(':
                    nesting++;
                    result.Add(b);
                    break;
                case (byte)')' when nesting == 0:
                    return result.ToArray();
                case (byte)')':
                    nesting--;
                    result.Add(b);
                    break;
                case (byte)'\\':
                    ReadEscape(result);
                    break;
                case 13:
                    // An end of line in a string is a line feed (CR LF and CR alike).
                    if (Position < _data.Length && _data[Position] == 10)
                    {
                        Position++;
                    }

                    result.Add(10);
                    break;
                default:
                    result.Add(b);
                    break;
            }
        }
    }

    private void ReadEscape(List<byte> result)
    {
        if (Position >= _data.Length)
        {
            return;
        }

        var e = _data[Position++];
        switch (e)
        {
            case (byte)'n': result.Add(10); break;
            case (byte)'r': result.Add(13); break;
            case (byte)'t': result.Add(9); break;
            case (byte)'b': result.Add(8); break;
            case (byte)'f': result.Add(12); break;
            case 13:
                if (Position < _data.Length && _data[Position] == 10)
                {
                    Position++;
                }

                break; // line continuation
            case 10:
                break;
            case >= (byte)'0' and <= (byte)'7':
                var value = e - '0';
                for (var k = 0; k < 2 && Position < _data.Length && _data[Position] is >= (byte)'0' and <= (byte)'7'; k++)
                {
                    value = (value * 8) + (_data[Position++] - '0');
                }

                result.Add((byte)value);
                break;
            default:
                result.Add(e); // \( \) \\ and unknown escapes: the character itself
                break;
        }
    }

    private byte[] ReadHexString()
    {
        Position++; // '<'
        var digits = new List<int>();
        while (true)
        {
            if (Position >= _data.Length)
            {
                throw new PdfSyntaxException("Nicht abgeschlossene Hex-Zeichenkette.");
            }

            var b = _data[Position++];
            if (b == '>')
            {
                break;
            }

            if (IsWhite(b))
            {
                continue;
            }

            var d = HexValue(b);
            if (d < 0)
            {
                throw new PdfSyntaxException($"Ungültiges Zeichen in Hex-Zeichenkette (Position {Position}).");
            }

            digits.Add(d);
        }

        if (digits.Count % 2 == 1)
        {
            digits.Add(0);
        }

        var bytes = new byte[digits.Count / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((digits[2 * i] << 4) | digits[(2 * i) + 1]);
        }

        return bytes;
    }

    private static int HexValue(byte b) => b switch
    {
        >= (byte)'0' and <= (byte)'9' => b - '0',
        >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
        >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
        _ => -1,
    };

    private static bool IsUnsignedInt(string word) => word.Length > 0 && word.All(char.IsAsciiDigit);
}

/// <summary>Writes <see cref="PdfValue"/>s; strings as hex, everything else as read.</summary>
public static class PdfWriter
{
    public static void Write(StringBuilder sb, PdfValue value)
    {
        ArgumentNullException.ThrowIfNull(sb);
        switch (value)
        {
            case PdfRaw raw:
                sb.Append(raw.Text);
                break;
            case PdfName name:
                sb.Append(name.Text);
                break;
            case PdfRef r:
                sb.Append(CultureInfo.InvariantCulture, $"{r.Number} {r.Generation} R");
                break;
            case PdfString s:
                sb.Append('<').Append(Convert.ToHexString(s.Bytes)).Append('>');
                break;
            case PdfArray a:
                sb.Append('[');
                for (var i = 0; i < a.Items.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(' ');
                    }

                    Write(sb, a.Items[i]);
                }

                sb.Append(']');
                break;
            case PdfDict d:
                sb.Append("<<");
                foreach (var (key, v) in d.Entries)
                {
                    sb.Append(key).Append(' ');
                    Write(sb, v);
                    sb.Append(' ');
                }

                sb.Append(">>");
                break;
            default:
                throw new ArgumentException("Unbekannter Wert.", nameof(value));
        }
    }

    public static string ToText(PdfValue value)
    {
        var sb = new StringBuilder();
        Write(sb, value);
        return sb.ToString();
    }
}
