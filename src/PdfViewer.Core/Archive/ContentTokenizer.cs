using System.Globalization;
using System.Text;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

internal enum ContentTokenKind
{
    End,
    Number,
    Name,
    Text,
    ArrayStart,
    ArrayEnd,
    DictStart,
    DictEnd,

    /// <summary>Operators, and true, false, null.</summary>
    Word,

    /// <summary>Something that cannot stand here.</summary>
    Invalid,
}

/// <summary>One token of a content stream. <paramref name="Bytes"/> only for strings, <paramref name="Text"/> for names (one spelling) and words.</summary>
/// <param name="IsOddHex">A hexadecimal string with an odd number of digits or other characters in it.</param>
internal readonly record struct ContentToken(ContentTokenKind Kind, double Number = 0, string Text = "", byte[]? Bytes = null, bool IsOddHex = false);

/// <summary>
/// Reads the tokens of a content stream or a character map (ISO 32000-1, 7.8.2), much faster than <see cref="PdfParser"/>, which
/// also looks for references: there are none here, but millions of numbers.
/// </summary>
internal sealed class ContentTokenizer(byte[] data)
{
    /// <summary>Operators and names repeat all the time.</summary>
    private readonly Dictionary<int, List<string>> _words = new();

    public int Position { get; set; }

    public byte[] Data => data;

    public ContentToken Next()
    {
        SkipWhite();
        if (Position >= data.Length)
        {
            return new ContentToken(ContentTokenKind.End);
        }

        var b = data[Position];
        switch (b)
        {
            case (byte)'/':
                var name = Position++;
                SkipRegular();
                return new ContentToken(ContentTokenKind.Name, Text: PdfGraph.Normalize(Word(name)));
            case (byte)'(':
                return ReadLiteral();
            case (byte)'<' when Position + 1 < data.Length && data[Position + 1] == '<':
                Position += 2;
                return new ContentToken(ContentTokenKind.DictStart);
            case (byte)'<':
                return ReadHex();
            case (byte)'>' when Position + 1 < data.Length && data[Position + 1] == '>':
                Position += 2;
                return new ContentToken(ContentTokenKind.DictEnd);
            case (byte)'[':
                Position++;
                return new ContentToken(ContentTokenKind.ArrayStart);
            case (byte)']':
                Position++;
                return new ContentToken(ContentTokenKind.ArrayEnd);
            case (byte)'{' or (byte)'}' or (byte)')' or (byte)'>':
                Position++;
                return new ContentToken(ContentTokenKind.Invalid);
        }

        var start = Position;
        SkipRegular();
        if (b is >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'+' or (byte)'.' && TryNumber(data.AsSpan(start, Position - start), out var number))
        {
            return new ContentToken(ContentTokenKind.Number, number);
        }

        return new ContentToken(ContentTokenKind.Word, Text: Word(start));
    }

    public void SkipWhite()
    {
        while (Position < data.Length)
        {
            if (PdfParser.IsWhite(data[Position]))
            {
                Position++;
            }
            else if (data[Position] == '%')
            {
                while (Position < data.Length && data[Position] is not (10 or 13))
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

    private void SkipRegular()
    {
        while (Position < data.Length && !PdfParser.IsWhite(data[Position]) && !PdfParser.IsDelimiter(data[Position]))
        {
            Position++;
        }
    }

    private static bool TryNumber(ReadOnlySpan<byte> text, out double value) =>
        double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);

    /// <summary>The characters from <paramref name="start"/> to here, the same string for the same characters.</summary>
    private string Word(int start)
    {
        var text = data.AsSpan(start, Position - start);
        var hash = text.Length;
        foreach (var b in text)
        {
            hash = unchecked((hash * 31) + b);
        }

        if (!_words.TryGetValue(hash, out var known))
        {
            _words.Add(hash, known = new List<string>(1));
        }

        foreach (var word in known)
        {
            if (Equal(word, text))
            {
                return word;
            }
        }

        var created = Encoding.Latin1.GetString(text);
        if (known.Count < 16)
        {
            known.Add(created);
        }

        return created;
    }

    private static bool Equal(string word, ReadOnlySpan<byte> text)
    {
        if (word.Length != text.Length)
        {
            return false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (word[i] != text[i])
            {
                return false;
            }
        }

        return true;
    }

    private ContentToken ReadLiteral()
    {
        try
        {
            var parser = new PdfParser(data, Position);
            var value = (PdfString)parser.ReadValue();
            Position = parser.Position;
            return new ContentToken(ContentTokenKind.Text, Bytes: value.Bytes);
        }
        catch (PdfSyntaxException)
        {
            Position = data.Length;
            return new ContentToken(ContentTokenKind.Invalid);
        }
    }

    private ContentToken ReadHex()
    {
        Position++;
        var bytes = new List<byte>();
        var (high, wrong) = (-1, false);
        while (Position < data.Length && data[Position] != '>')
        {
            var b = data[Position++];
            if (PdfParser.IsWhite(b))
            {
                continue;
            }

            if (!char.IsAsciiHexDigit((char)b))
            {
                wrong = true;
                continue;
            }

            var digit = b <= (byte)'9' ? b - '0' : (b | 0x20) - 'a' + 10;
            if (high < 0)
            {
                high = digit;
            }
            else
            {
                bytes.Add((byte)((high << 4) | digit));
                high = -1;
            }
        }

        Position++;
        if (high >= 0)
        {
            bytes.Add((byte)(high << 4));
            wrong = true;
        }

        return new ContentToken(ContentTokenKind.Text, Bytes: bytes.ToArray(), IsOddHex: wrong);
    }
}
