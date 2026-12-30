using PdfViewer.Core.Limits;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Watches the assembled file while it arrives from a writing worker (decision 171). The worker counts as taken over: it must send
/// something that begins and ends like a PDF, and not more than the sources can explain, so it cannot fill the disk. What the file
/// contains is judged afterwards by opening it in another worker, never here.
/// </summary>
public sealed class OutputGuard(long limit)
{
    private const int TailLength = 32;

    private readonly List<byte> _head = new(5);
    private byte[] _tail = Array.Empty<byte>();

    /// <summary>
    /// Most bytes a file put together from sources of this size may have. PDFium writes objects without the compression of object
    /// streams, so small files may grow many times over.
    /// </summary>
    public static long LimitFor(long sourceBytes) =>
        Math.Min(2 * ResourceLimits.MaxFileBytes, (512L << 20) + (20 * Math.Clamp(sourceBytes, 0, ResourceLimits.MaxFileBytes)));

    /// <summary>Most bytes of a file whose pages are pictures (decision 191): stored without loss, a page can be larger than all sources.</summary>
    public static long LimitForPictures(long sourceBytes, int pages) =>
        Math.Min(2 * ResourceLimits.MaxFileBytes, LimitFor(sourceBytes) + (pages * ((3 * Archive.PageImageArchive.MaxPixels) + (1L << 20))));

    /// <summary>Bytes so far.</summary>
    public long Length { get; private set; }

    /// <summary>The next part, before it is written.</summary>
    /// <exception cref="WireFormatException">It is no PDF, or too much.</exception>
    public void Add(ReadOnlySpan<byte> part)
    {
        if (part.IsEmpty || part.Length > limit - Length)
        {
            throw new WireFormatException(part.IsEmpty ? "empty output" : "output too large");
        }

        Length += part.Length;
        for (var i = 0; i < part.Length && _head.Count < 5; i++)
        {
            _head.Add(part[i]);
            if (_head[^1] != "%PDF-"u8[_head.Count - 1])
            {
                throw new WireFormatException("output is no PDF");
            }
        }

        _tail = part.Length >= TailLength ? part[^TailLength..].ToArray() : _tail.Concat(part.ToArray()).TakeLast(TailLength).ToArray();
    }

    /// <summary>The worker says there is no file.</summary>
    /// <exception cref="WireFormatException">It sent a part of one.</exception>
    public void FinishEmpty()
    {
        if (Length > 0)
        {
            throw new WireFormatException("unexpected output");
        }
    }

    /// <summary>The worker says the file is complete.</summary>
    /// <exception cref="WireFormatException">Its end is missing.</exception>
    public void Finish()
    {
        if (_head.Count < 5 || _tail.AsSpan().IndexOf("%%EOF"u8) < 0)
        {
            throw new WireFormatException("output is incomplete");
        }
    }
}
