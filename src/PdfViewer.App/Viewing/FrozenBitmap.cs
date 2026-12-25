using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.Core.Rendering;

namespace PdfViewer.App.Viewing;

/// <summary>Worker thread: a rendered page area as a frozen WPF bitmap, which the UI thread only draws.</summary>
internal static class FrozenBitmap
{
    /// <summary>
    /// Copies the pixels once, straight from where they are (an array, or the memory shared with the PDF worker, decision 165). The
    /// worker could still change that memory; that changes colors at most, never anything the app computes with.
    /// </summary>
    public static unsafe BitmapSource From(PixelBuffer buffer)
    {
        BitmapSource bitmap;
        fixed (byte* pixels = buffer.Span)
        {
            bitmap = BitmapSource.Create(buffer.Width, buffer.Height, 96, 96, PixelFormats.Bgr32, null, (IntPtr)pixels, buffer.Stride * buffer.Height, buffer.Stride);
        }

        bitmap.Freeze();
        return bitmap;
    }
}
