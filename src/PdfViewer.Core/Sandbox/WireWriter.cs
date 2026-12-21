using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Builds one message: the header (payload length, kind, request id; <see cref="WireFrame.HeaderSize"/> bytes) and the payload
/// in little endian. Only plain values, no type names, no object graphs (decision 165). A <c>sensitive</c> writer holds passwords:
/// every buffer it used is overwritten when it grows and by <see cref="Dispose"/>.
/// </summary>
public sealed class WireWriter : IDisposable
{
    private readonly bool _sensitive;
    private byte[] _buffer;
    private int _length;

    public WireWriter(WorkerMessage kind, int requestId, bool sensitive = false, int capacity = 256)
    {
        _sensitive = sensitive;
        _buffer = new byte[Math.Max(capacity, 0) + WireFrame.HeaderSize];
        _length = WireFrame.HeaderSize;
        _buffer[4] = (byte)kind;
        BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(5), requestId);
    }

    /// <summary>Bytes of the payload written so far.</summary>
    public int PayloadLength => _length - WireFrame.HeaderSize;

    /// <summary>The complete message, valid until the next write or <see cref="Dispose"/>.</summary>
    public ReadOnlySpan<byte> Finish()
    {
        BinaryPrimitives.WriteInt32LittleEndian(_buffer, PayloadLength);
        return _buffer.AsSpan(0, _length);
    }

    public WireWriter Small(byte value)
    {
        Grow(1)[0] = value;
        return this;
    }

    public WireWriter Flag(bool value) => Small(value ? (byte)1 : (byte)0);

    public WireWriter Number(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Grow(4), value);
        return this;
    }

    public WireWriter LongNumber(long value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(Grow(8), value);
        return this;
    }

    /// <summary>A double exactly as it is (values the reader checks itself).</summary>
    public WireWriter Real(double value)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(Grow(8), value);
        return this;
    }

    /// <summary>A coordinate: finite and within ±<see cref="WireLimits.MaxCoordinate"/> (what a damaged file gives beyond that becomes 0 or the limit).</summary>
    public WireWriter Coordinate(double value) =>
        Real(double.IsFinite(value) ? Math.Clamp(value, -WireLimits.MaxCoordinate, WireLimits.MaxCoordinate) : 0);

    public WireWriter OptionalCoordinate(double? value) => value is { } v ? Flag(true).Coordinate(v) : Flag(false);

    public WireWriter Rect(RectD value) => Coordinate(value.X).Coordinate(value.Y).Coordinate(Math.Max(0, value.Width)).Coordinate(Math.Max(0, value.Height));

    public WireWriter Point(PointD value) => Coordinate(value.X).Coordinate(value.Y);

    /// <summary>UTF-16 as it is (also unpaired surrogates), with its length.</summary>
    public WireWriter Text(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Number(value.Length);
        MemoryMarshal.AsBytes(value.AsSpan()).CopyTo(Grow(checked(value.Length * 2)));
        return this;
    }

    public WireWriter Bytes(ReadOnlySpan<byte> value)
    {
        Number(value.Length);
        value.CopyTo(Grow(value.Length));
        return this;
    }

    /// <summary>Makes room for a payload of known size, so it does not grow step by step.</summary>
    public void Reserve(int count)
    {
        var length = _length;
        Grow(count);
        _length = length;
    }

    /// <summary>Space for <paramref name="count"/> more bytes at the end.</summary>
    public Span<byte> Grow(int count)
    {
        var needed = checked(_length + count);
        if (needed > _buffer.Length)
        {
            var larger = new byte[(int)Math.Min(Array.MaxLength, Math.Max(needed, (long)_buffer.Length * 2))];
            _buffer.AsSpan(0, _length).CopyTo(larger);
            Wipe();
            _buffer = larger;
        }

        var span = _buffer.AsSpan(_length, count);
        _length = needed;
        return span;
    }

    public void Dispose()
    {
        Wipe();
        _length = WireFrame.HeaderSize;
    }

    private void Wipe()
    {
        if (_sensitive)
        {
            CryptographicOperations.ZeroMemory(_buffer);
        }
    }
}
