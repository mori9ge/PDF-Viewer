namespace PdfViewer.Core.Rendering;

/// <summary>
/// A rendered bitmap in BGRA (32 bit, little endian: B, G, R, A per pixel). Opaque for PDF pages.
/// <para>
/// The pixels may come from a pool or lie in memory shared with the PDF worker (decision 165); they can then be longer than
/// <see cref="Stride"/> × <see cref="Height"/>. Tiles are rendered continuously; pooling keeps these large arrays off the Large
/// Object Heap, whose allocations otherwise trigger frequent blocking full garbage collections. Call <see cref="Dispose"/> as
/// soon as the pixels were copied (e.g. into a frozen bitmap); afterwards they must not be used any more. Buffers without a
/// release callback simply become garbage.
/// </para>
/// </summary>
public sealed class PixelBuffer : IDisposable
{
    private readonly Memory<byte> _memory;
    private byte[]? _array;
    private Action? _release;

    public PixelBuffer(int width, int height, int stride, byte[] pixels, Action<byte[]>? release = null)
        : this(width, height, stride, pixels.AsMemory(), release is null ? null : () => release(pixels)) => _array = pixels;

    /// <summary>Pixels in memory that is no array (shared memory); <paramref name="release"/> gives it back.</summary>
    public PixelBuffer(int width, int height, int stride, Memory<byte> pixels, Action? release)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, width * 4);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, stride * height);
        Width = width;
        Height = height;
        Stride = stride;
        _memory = pixels;
        _release = release;
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }

    /// <summary>The pixels where they are: read and changed in place.</summary>
    public Span<byte> Span => _memory.Span;

    /// <summary>The pixels as an array; for shared memory a copy, made once. The render path uses <see cref="Span"/>.</summary>
    public byte[] Pixels => _array ??= _memory.Span[..(Stride * Height)].ToArray();

    /// <summary>Bytes of the image (not of a possibly larger pooled array).</summary>
    public long ByteSize => (long)Stride * Height;

    /// <summary>Gives pooled or shared memory back (once). No-op for other buffers.</summary>
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
}
