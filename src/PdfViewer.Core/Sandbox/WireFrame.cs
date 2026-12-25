using System.Buffers.Binary;

namespace PdfViewer.Core.Sandbox;

/// <summary>One received message: kind, request it belongs to (0: none) and payload.</summary>
public readonly record struct WireFrame(WorkerMessage Kind, int RequestId, byte[] Payload)
{
    /// <summary>Payload length (4), kind (1), request id (4).</summary>
    public const int HeaderSize = 9;

    /// <summary>Payloads up to this size are allocated at once, larger ones grow with the data that really arrives.</summary>
    private const int FirstBlock = 1 << 20;

    /// <summary>
    /// Reads the next message; null at the clean end of the pipe (the other side is gone). The length is checked against
    /// <paramref name="maxPayload"/> of its kind before anything is allocated (a negative limit means: this kind is not
    /// allowed here). Plain text instead of a message is reported as <see cref="WorkerMessage.CrashText"/> without reading on; as a
    /// length it would lie beyond every limit.
    /// </summary>
    /// <exception cref="WireFormatException">Unknown kind, a length beyond the limit, or an end in the middle of a message.</exception>
    public static WireFrame? Read(Stream source, Func<WorkerMessage, int> maxPayload)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(maxPayload);
        Span<byte> header = stackalloc byte[HeaderSize];
        var read = source.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false);
        if (read == 0)
        {
            return null;
        }

        if (header[..read].IndexOfAnyExceptInRange((byte)' ', (byte)'~') < 0)
        {
            return new WireFrame(WorkerMessage.CrashText, 0, Array.Empty<byte>());
        }

        if (read < HeaderSize)
        {
            throw new WireFormatException("message cut off");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        var kind = (WorkerMessage)header[4];
        var limit = maxPayload(kind);
        if (limit < 0)
        {
            throw new WireFormatException("unexpected message kind");
        }

        if (length < 0 || length > limit)
        {
            throw new WireFormatException("message length out of range");
        }

        return new WireFrame(kind, BinaryPrimitives.ReadInt32LittleEndian(header[5..]), ReadPayload(source, length));
    }

    private static byte[] ReadPayload(Stream source, int length)
    {
        if (length == 0)
        {
            return Array.Empty<byte>();
        }

        var buffer = new byte[Math.Min(length, FirstBlock)];
        var filled = 0;
        while (true)
        {
            var wanted = buffer.Length - filled;
            if (source.ReadAtLeast(buffer.AsSpan(filled), wanted, throwOnEndOfStream: false) < wanted)
            {
                throw new WireFormatException("message cut off");
            }

            filled = buffer.Length;
            if (filled == length)
            {
                return buffer;
            }

            Array.Resize(ref buffer, (int)Math.Min(length, buffer.Length * 2L));
        }
    }
}
