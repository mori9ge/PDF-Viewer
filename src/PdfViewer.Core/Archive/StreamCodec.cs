using System.IO.Compression;
using PdfViewer.Core.Security;

namespace PdfViewer.Core.Archive;

/// <summary>
/// Decodes the filters of streams that are read for the conversion to PDF/A: page content, fonts, character maps, color profiles. Filters
/// of pictures are not decoded; <see cref="Decode"/> then returns null.
/// </summary>
internal static class StreamCodec
{
    /// <summary>Most bytes a single stream may unpack to. Real page content and fonts stay far below.</summary>
    public const int MaxDecoded = 512 * 1024 * 1024;

    /// <summary>The names of the filters, in the order they are applied when decoding.</summary>
    public static List<string> Filters(PdfGraph graph, PdfDict stream) => graph.Resolve(stream["/Filter"]) switch
    {
        PdfName n => new List<string> { n.Text },
        PdfArray a => a.Items.ConvertAll(v => graph.Name(v) ?? string.Empty),
        _ => new List<string>(),
    };

    /// <summary>The decoded data, or null if a filter is unknown (or of a picture) or the data is damaged beyond use.</summary>
    public static byte[]? Decode(PdfGraph graph, PdfObject stream)
    {
        var dictionary = (PdfDict)stream.Value;
        var data = stream.Stream!;
        var filters = Filters(graph, dictionary);
        for (var i = 0; i < filters.Count; i++)
        {
            var parameters = graph.Resolve(dictionary["/DecodeParms"]) switch
            {
                PdfDict d => i == 0 ? d : null,
                PdfArray a when i < a.Items.Count => graph.Dict(a.Items[i]),
                _ => null,
            };
            var decoded = filters[i] switch
            {
                "/FlateDecode" => Predict(graph, Inflate(data), parameters),
                "/LZWDecode" => Predict(graph, Lzw(data, graph.Integer(parameters?["/EarlyChange"]) ?? 1), parameters),
                "/ASCIIHexDecode" => AsciiHex(data),
                "/ASCII85Decode" => Ascii85(data),
                "/RunLengthDecode" => RunLength(data),
                "/Crypt" when graph.Name(parameters?["/Name"]) is null or "/Identity" => data,
                _ => null,
            };
            if (decoded is null)
            {
                return null;
            }

            data = decoded;
        }

        return data;
    }

    public static byte[] Deflate(ReadOnlySpan<byte> data)
    {
        using var target = new MemoryStream();
        using (var zlib = new ZLibStream(target, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return target.ToArray();
    }

    /// <summary>What can be unpacked: a damaged end loses only what comes after it, as in every viewer.</summary>
    private static byte[] Inflate(byte[] data)
    {
        using var target = new MemoryStream();
        using var zlib = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        var buffer = new byte[64 * 1024];
        try
        {
            for (int read; (read = zlib.Read(buffer)) > 0;)
            {
                Reserve(target.Length, read);
                target.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException)
        {
            // keeps what came before
        }

        return target.ToArray();
    }

    private static void Reserve(long length, int more)
    {
        if (length + more > MaxDecoded)
        {
            throw new PdfSyntaxException("Ein Stream ist entpackt zu groß.");
        }
    }

    /// <summary>LZW (ISO 32000-1, 7.4.4) without the predictor, which stays with the data when it is packed again.</summary>
    public static byte[] Lzw(ReadOnlySpan<byte> data, int earlyChange)
    {
        using var target = new MemoryStream();
        var prefix = new int[4096];
        var suffix = new byte[4096];
        var length = new int[4096];
        for (var i = 0; i < 256; i++)
        {
            suffix[i] = (byte)i;
            length[i] = 1;
        }

        var (next, width, previous) = (258, 9, -1);
        var (bits, count, position) = (0, 0, 0);
        var scratch = new byte[4097];
        while (true)
        {
            while (count < width && position < data.Length)
            {
                bits = (bits << 8) | data[position++];
                count += 8;
            }

            if (count < width)
            {
                break;
            }

            var code = (bits >> (count - width)) & ((1 << width) - 1);
            count -= width;
            bits &= (1 << count) - 1;
            if (code == 257)
            {
                break;
            }

            if (code == 256)
            {
                (next, width, previous) = (258, 9, -1);
                continue;
            }

            if (code > next || (code == next && previous < 0) || code is 256 or 257 || (previous < 0 && code > 255))
            {
                break; // damaged: keeps what came before
            }

            var known = code < next ? code : previous;
            var size = length[known];
            for (int i = size - 1, c = known; i >= 0; i--)
            {
                scratch[i] = suffix[c];
                c = prefix[c];
            }

            if (code == next)
            {
                scratch[size++] = scratch[0];
            }

            Reserve(target.Length, size);
            target.Write(scratch, 0, size);
            if (previous >= 0 && next < 4096)
            {
                prefix[next] = previous;
                suffix[next] = scratch[0];
                length[next] = Math.Min(4096, length[previous] + 1);
                next++;
            }

            previous = code;
            width = (next + earlyChange) switch
            {
                >= 2048 => 12,
                >= 1024 => 11,
                >= 512 => 10,
                _ => 9,
            };
        }

        return target.ToArray();
    }

    private static byte[] AsciiHex(byte[] data)
    {
        var result = new List<byte>(data.Length / 2);
        var high = -1;
        foreach (var b in data)
        {
            if (b == '>')
            {
                break;
            }

            var digit = b switch
            {
                >= (byte)'0' and <= (byte)'9' => b - '0',
                >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
                >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
                _ => -1,
            };
            if (digit < 0)
            {
                continue;
            }

            if (high < 0)
            {
                high = digit;
            }
            else
            {
                result.Add((byte)((high << 4) | digit));
                high = -1;
            }
        }

        if (high >= 0)
        {
            result.Add((byte)(high << 4));
        }

        return result.ToArray();
    }

    private static byte[] Ascii85(byte[] data)
    {
        var result = new List<byte>(data.Length);
        long value = 0;
        var count = 0;
        foreach (var b in data)
        {
            if (b == '~')
            {
                break;
            }

            if (b == 'z' && count == 0)
            {
                result.AddRange(new byte[4]);
                continue;
            }

            if (b is < (byte)'!' or > (byte)'u')
            {
                continue;
            }

            value = (value * 85) + (b - '!');
            if (++count == 5)
            {
                Append(result, value, 4);
                (value, count) = (0, 0);
            }
        }

        if (count > 1)
        {
            for (var i = count; i < 5; i++)
            {
                value = (value * 85) + 84;
            }

            Append(result, value, count - 1);
        }

        return result.ToArray();
    }

    private static void Append(List<byte> result, long value, int bytes)
    {
        for (var i = 0; i < bytes; i++)
        {
            result.Add((byte)(value >> (24 - (8 * i))));
        }
    }

    private static byte[] RunLength(byte[] data)
    {
        using var target = new MemoryStream();
        for (var i = 0; i < data.Length && data[i] != 128;)
        {
            var length = data[i++];
            if (length < 128)
            {
                var count = Math.Min(length + 1, data.Length - i);
                target.Write(data, i, count);
                i += count;
            }
            else if (i < data.Length)
            {
                Reserve(target.Length, 257 - length);
                for (var k = 0; k < 257 - length; k++)
                {
                    target.WriteByte(data[i]);
                }

                i++;
            }
        }

        return target.ToArray();
    }

    /// <summary>Undoes the predictor of Flate and LZW data (ISO 32000-1, 7.4.4.4).</summary>
    private static byte[]? Predict(PdfGraph graph, byte[] data, PdfDict? parameters)
    {
        var predictor = graph.Integer(parameters?["/Predictor"]) ?? 1;
        if (predictor <= 1 || parameters is null)
        {
            return data;
        }

        var colors = graph.Integer(parameters["/Colors"]) ?? 1;
        var bits = graph.Integer(parameters["/BitsPerComponent"]) ?? 8;
        var columns = graph.Integer(parameters["/Columns"]) ?? 1;
        if (colors is < 1 or > 32 || bits is < 1 or > 16 || columns is < 1 or > 10_000_000)
        {
            return null;
        }

        var pixel = Math.Max(1, colors * bits / 8);
        var row = (int)((((long)colors * bits * columns) + 7) / 8);
        if (predictor == 2)
        {
            if (bits != 8)
            {
                return null;
            }

            for (var start = 0; start < data.Length; start += row)
            {
                for (var i = start + pixel; i < Math.Min(start + row, data.Length); i++)
                {
                    data[i] += data[i - pixel];
                }
            }

            return data;
        }

        var rows = (data.Length + row) / (row + 1);
        var result = new byte[(long)rows * row];
        for (var y = 0; y < rows; y++)
        {
            var source = y * (row + 1);
            var target = y * row;
            var type = data[source++];
            for (var x = 0; x < row && source + x < data.Length; x++)
            {
                var left = x >= pixel ? result[target + x - pixel] : 0;
                var up = y > 0 ? result[target + x - row] : 0;
                var corner = x >= pixel && y > 0 ? result[target + x - row - pixel] : 0;
                result[target + x] = (byte)(data[source + x] + type switch
                {
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, corner),
                    _ => 0,
                });
            }
        }

        return result;
    }

    private static int Paeth(int left, int up, int corner)
    {
        var estimate = left + up - corner;
        var (a, b, c) = (Math.Abs(estimate - left), Math.Abs(estimate - up), Math.Abs(estimate - corner));
        return a <= b && a <= c ? left : b <= c ? up : corner;
    }
}
