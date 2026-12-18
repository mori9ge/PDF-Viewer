namespace PdfViewer.Core.Rendering;

/// <summary>
/// A rendered bitmap in BGRA (32 bit, little endian: B, G, R, A per pixel). Opaque for PDF pages.
/// <para>
/// The pixel array may come from a pool (it can then be longer than <see cref="Stride"/> × <see cref="Height"/>).
/// Tiles are rendered continuously; pooling keeps these large arrays off the Large Object Heap, whose allocations
/// otherwise trigger frequent blocking full garbage collections. Call <see cref="Dispose"/> as soon as the pixels
/// were copied (e.g. into a frozen bitmap); afterwards <see cref="Pixels"/> must not be used any more.
/// Buffers without a release callback simply become garbage.
/// </para>
/// </summary>
public sealed class PixelBuffer : IDisposable
{
    private Action<byte[]>? _release;

    public PixelBuffer(int width, int height, int stride, byte[] pixels, Action<byte[]>? release = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, width * 4);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, stride * height);
        Width = width;
        Height = height;
        Stride = stride;
        Pixels = pixels;
        _release = release;
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public byte[] Pixels { get; }

    /// <summary>Bytes of the image (not of a possibly larger pooled array).</summary>
    public long ByteSize => (long)Stride * Height;

    /// <summary>Returns a pooled array to its pool (once). No-op for unpooled buffers.</summary>
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke(Pixels);
}
