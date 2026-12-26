using System.Buffers;
using PdfViewer.Core;
using PdfViewer.Core.Rendering;
using PdfViewer.Pdfium;

namespace PdfViewer.IntegrationTests;

/// <summary>What a rendering draws besides the page content.</summary>
[Flags]
internal enum DirectPrintOptions
{
    None = 0,
    Annotations = 1,
    Grayscale = 2,
}

/// <summary>
/// The way of printing before decision 174, kept as the reference for the new one: PDFium opens the assembled pages in this process and
/// draws directly on the device context of the printer, or renders bands. The app has nothing like it any more.
/// </summary>
internal sealed unsafe class DirectPrintDocument : IDisposable
{
    private const int FpdfAnnot = 0x01;
    private const int FpdfGrayscale = 0x08;
    private const int FpdfPrinting = 0x800;
    private const int FpdfBitmapBgra = 4;

    private readonly MemoryHandle _data;
    private readonly IntPtr _document;

    private DirectPrintDocument(MemoryHandle data, IntPtr document) => (_data, _document) = (data, document);

    public int PageCount
    {
        get
        {
            lock (PdfiumLibrary.Sync)
            {
                return NativeMethods.FPDFGetPageCount(_document);
            }
        }
    }

    public static DirectPrintDocument Open(byte[] file)
    {
        PdfiumLibrary.EnsureInitialized();
        var data = file.AsMemory().Pin();
        lock (PdfiumLibrary.Sync)
        {
            var document = NativeMethods.FPDFLoadMemDocument64((IntPtr)data.Pointer, (nuint)file.Length, IntPtr.Zero);
            Assert.NotEqual(IntPtr.Zero, document);
            return new DirectPrintDocument(data, document);
        }
    }

    public Page LoadPage(int index)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = NativeMethods.FPDFLoadPage(_document, index);
            Assert.NotEqual(IntPtr.Zero, page);
            return new Page(page);
        }
    }

    public void Dispose()
    {
        lock (PdfiumLibrary.Sync)
        {
            NativeMethods.FPDFCloseDocument(_document);
        }

        _data.Dispose();
    }

    /// <summary>A loaded page; dispose it before the document.</summary>
    internal sealed class Page(IntPtr page) : IDisposable
    {
        public void RenderToDevice(IntPtr hdc, int x, int y, int width, int height, int quarterTurns, DirectPrintOptions options)
        {
            lock (PdfiumLibrary.Sync)
            {
                _ = NativeMethods.FPDFSetPrintMode(0);
                Assert.NotEqual(0, NativeMethods.FPDFRenderPage(hdc, page, x, y, width, height, quarterTurns, Flags(options)));
            }
        }

        public PixelBuffer RenderBand(int pageWidth, int pageHeight, int quarterTurns, int bandTop, int bandHeight, DirectPrintOptions options)
        {
            var stride = pageWidth * 4;
            var pixels = new byte[stride * bandHeight];
            fixed (byte* data = pixels)
            {
                lock (PdfiumLibrary.Sync)
                {
                    var bitmap = NativeMethods.FPDFBitmapCreateEx(pageWidth, bandHeight, FpdfBitmapBgra, (IntPtr)data, stride);
                    _ = NativeMethods.FPDFBitmapFillRect(bitmap, 0, 0, pageWidth, bandHeight, 0xFFFFFFFF);
                    NativeMethods.FPDFRenderPageBitmap(bitmap, page, 0, -bandTop, pageWidth, pageHeight, quarterTurns, Flags(options));
                    NativeMethods.FPDFBitmapDestroy(bitmap);
                }
            }

            return new PixelBuffer(pageWidth, bandHeight, stride, pixels);
        }

        private static int Flags(DirectPrintOptions options) => FpdfPrinting
            | ((options & DirectPrintOptions.Annotations) != 0 ? FpdfAnnot : 0)
            | ((options & DirectPrintOptions.Grayscale) != 0 ? FpdfGrayscale : 0);

        public void Dispose()
        {
            lock (PdfiumLibrary.Sync)
            {
                NativeMethods.FPDFClosePage(page);
            }
        }
    }
}
