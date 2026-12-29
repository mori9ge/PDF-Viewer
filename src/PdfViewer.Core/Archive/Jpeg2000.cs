using System.Buffers.Binary;

namespace PdfViewer.Core.Archive;

/// <summary>The header of a JPEG 2000 picture (ISO/IEC 15444-1, Annex I) and what PDF/A-2 allows there (ISO 19005-2, 6.2.8.3).</summary>
internal static class Jpeg2000
{
    /// <param name="hasColorSpace">The picture has a color space in the PDF, which replaces those of the file.</param>
    public static bool IsAllowed(ReadOnlySpan<byte> data, bool hasColorSpace)
    {
        // Boxes: length, type, content. The header box ("jp2h") holds the ones that matter.
        if (Find(data, "jp2h"u8) is not { } header || Find(header, "ihdr"u8) is not { Length: >= 14 } picture || Find(header, "bpcc"u8) is not null)
        {
            return false;
        }

        var channels = BinaryPrimitives.ReadUInt16BigEndian(picture.AsSpan(8));
        var opacity = Find(header, "cdef"u8) is { } definitions ? CountOpacity(definitions) : 0;
        if (channels - opacity is not (1 or 3 or 4) || (picture[10] & 0x7F) + 1 > 38)
        {
            return false;
        }

        if (hasColorSpace)
        {
            return true;
        }

        var (count, exact, valid) = (0, 0, true);
        for (ReadOnlySpan<byte> rest = header; Next(ref rest, out var type, out var content);)
        {
            if (!type.SequenceEqual("colr"u8) || content.Length < 3)
            {
                continue;
            }

            count++;
            exact += content[2] == 1 ? 1 : 0;
            valid &= content[0] is 1 or 2 or 3 && (content[0] != 1 || (content.Length >= 7 && BinaryPrimitives.ReadUInt32BigEndian(content[3..]) != 19));
        }

        return valid && (count == 1 || exact == 1);
    }

    private static int CountOpacity(byte[] definitions)
    {
        var count = 0;
        for (var at = 2; at + 6 <= definitions.Length; at += 6)
        {
            count += BinaryPrimitives.ReadUInt16BigEndian(definitions.AsSpan(at + 2)) is 1 or 2 ? 1 : 0;
        }

        return count;
    }

    private static byte[]? Find(ReadOnlySpan<byte> data, ReadOnlySpan<byte> wanted)
    {
        while (Next(ref data, out var type, out var content))
        {
            if (type.SequenceEqual(wanted))
            {
                return content.ToArray();
            }
        }

        return null;
    }

    private static bool Next(ref ReadOnlySpan<byte> data, out ReadOnlySpan<byte> type, out ReadOnlySpan<byte> content)
    {
        type = content = default;
        if (data.Length < 8)
        {
            return false;
        }

        long length = BinaryPrimitives.ReadUInt32BigEndian(data);
        var header = 8;
        if (length == 1 && data.Length >= 16)
        {
            length = BinaryPrimitives.ReadInt64BigEndian(data[8..]);
            header = 16;
        }

        if (length == 0)
        {
            length = data.Length;
        }

        if (length < header || length > data.Length)
        {
            return false;
        }

        type = data.Slice(4, 4);
        content = data[header..(int)length];
        data = data[(int)length..];
        return true;
    }
}
