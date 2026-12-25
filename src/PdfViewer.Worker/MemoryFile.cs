namespace PdfViewer.Worker;

/// <summary>
/// The assembled print file in the memory of this process (decision 175), in blocks: it grows without being copied and needs no
/// connected piece of memory, however large it is. Written once from start to end, then only read.
/// </summary>
internal sealed class MemoryFile : Stream
{
    private const int BlockSize = 1 << 20;

    private readonly List<byte[]> _blocks = new();
    private long _length;

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _length;

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            var offset = (int)(_length % BlockSize);
            if (offset == 0)
            {
                _blocks.Add(GC.AllocateUninitializedArray<byte>(BlockSize));
            }

            var count = Math.Min(buffer.Length, BlockSize - offset);
            buffer[..count].CopyTo(_blocks[^1].AsSpan(offset));
            _length += count;
            buffer = buffer[count..];
        }
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <summary>Fills <paramref name="target"/> from <paramref name="position"/>; false if the file does not reach that far.</summary>
    public bool TryRead(long position, Span<byte> target)
    {
        if (position < 0 || position + target.Length > _length)
        {
            return false;
        }

        while (!target.IsEmpty)
        {
            var block = _blocks[(int)(position / BlockSize)].AsSpan((int)(position % BlockSize));
            var count = Math.Min(block.Length, target.Length);
            block[..count].CopyTo(target);
            target = target[count..];
            position += count;
        }

        return true;
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
