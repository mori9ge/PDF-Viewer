using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Reads the payload of one message. Every read checks what is left; every count is checked against its limit and against the
/// bytes that are really there before anything is allocated (decision 165). Whatever does not fit throws
/// <see cref="WireFormatException"/>.
/// </summary>
public ref struct WireReader
{
    private ReadOnlySpan<byte> _rest;

    public WireReader(ReadOnlySpan<byte> payload) => _rest = payload;

    public readonly int Remaining => _rest.Length;

    /// <summary>The message must end here: bytes that nobody reads are a violation too.</summary>
    public readonly void End()
    {
        if (_rest.Length != 0)
        {
            throw new WireFormatException("unexpected data at the end");
        }
    }

    public ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > _rest.Length)
        {
            throw new WireFormatException("message too short");
        }

        var span = _rest[..count];
        _rest = _rest[count..];
        return span;
    }

    public byte Small() => Take(1)[0];

    public bool Flag() => Small() switch
    {
        0 => false,
        1 => true,
        _ => throw new WireFormatException("invalid flag"),
    };

    /// <summary>A small number from 0 to <paramref name="max"/> (enumerations).</summary>
    public int Choice(int max, string field)
    {
        var value = Small();
        return value <= max ? value : throw new WireFormatException($"invalid {field}");
    }

    public int Number() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

    public int Number(int min, int max, string field)
    {
        var value = Number();
        return value >= min && value <= max ? value : throw new WireFormatException($"{field} out of range");
    }

    public long LongNumber() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));

    /// <summary>
    /// The number of elements that follow: at most <paramref name="max"/>, and with <paramref name="elementBytes"/> (the least an
    /// element takes) not more than the message can hold, so a wrong count never allocates memory.
    /// </summary>
    public int Count(int max, int elementBytes, string field)
    {
        var count = Number();
        if (count < 0 || count > max || (long)count * elementBytes > _rest.Length)
        {
            throw new WireFormatException($"{field} count out of range");
        }

        return count;
    }

    public double Real() => BinaryPrimitives.ReadDoubleLittleEndian(Take(8));

    /// <summary>A finite coordinate within ±<see cref="WireLimits.MaxCoordinate"/>.</summary>
    public double Coordinate(string field)
    {
        var value = Real();
        return Math.Abs(value) <= WireLimits.MaxCoordinate ? value : throw new WireFormatException($"{field} is no valid coordinate");
    }

    public double? OptionalCoordinate(string field) => Flag() ? Coordinate(field) : null;

    public PointD Point(string field) => new(Coordinate(field), Coordinate(field));

    public RectD Rect(string field)
    {
        var rect = new RectD(Coordinate(field), Coordinate(field), Coordinate(field), Coordinate(field));
        return rect.Width >= 0 && rect.Height >= 0 ? rect : throw new WireFormatException($"{field} has a negative size");
    }

    public string Text(int maxLength, string field)
    {
        var length = Count(maxLength, 2, field);
        return length == 0 ? string.Empty : new string(MemoryMarshal.Cast<byte, char>(Take(length * 2)));
    }

    public byte[] Bytes(int maxLength, string field) => Take(Count(maxLength, 1, field)).ToArray();

    /// <summary>0, 90, 180 or 270.</summary>
    public int Rotation() => Number() switch
    {
        var r and (0 or 90 or 180 or 270) => r,
        _ => throw new WireFormatException("invalid rotation"),
    };
}
