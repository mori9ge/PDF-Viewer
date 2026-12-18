using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PdfViewer.Core;
using PdfViewer.Core.Rendering;

namespace PdfViewer.Pdfium;

/// <summary>What a print rendering draws besides the page content.</summary>
[Flags]
public enum PrintRenderOptions
{
    None = 0,

    /// <summary>Annotations with the print flag (highlights, ink, text boxes, flattened fields, stamps).</summary>
    Annotations = 1,

    /// <summary>Raster only: PDFium renders in gray levels.</summary>
    Grayscale = 2,
}

/// <summary>
/// The temporary print PDF (decision 52), opened fresh with PDFium and rendered for the printer (decision 51):
/// <list type="bullet">
/// <item>The file is read block by block through <c>FPDF_LoadCustomDocument</c>; it is never loaded into memory as a
/// whole, so a print of 500 pages costs no more memory than one of 5.</item>
/// <item><see cref="PrintPage.RenderToDevice"/>: vector output into a printer (or EMF) device context with
/// <c>FPDF_RenderPage</c> in EMF print mode and <c>FPDF_PRINTING</c>.</item>
/// <item><see cref="PrintPage.RenderBand"/>: raster output in horizontal bands ("Als Bild drucken"), each band into a
/// pooled buffer that the caller sends and releases before the next one.</item>
/// </list>
/// Every PDFium call runs under <see cref="PdfiumLibrary.Sync"/>; the lock is held per page or per band, never while the
/// printer driver processes a page. Pages are loaded one at a time and closed by <see cref="PrintPage.Dispose"/>
/// (at the latest by <see cref="Dispose"/>, pages before the document).
/// </summary>
public sealed unsafe class PdfiumPrintDocument : IDisposable
{
    /// <summary>FPDF_ANNOT.</summary>
    private const int FpdfAnnot = 0x01;

    /// <summary>FPDF_GRAYSCALE (bitmaps only).</summary>
    private const int FpdfGrayscale = 0x08;

    /// <summary>FPDF_PRINTING: annotations by their print flag, print quality for images.</summary>
    private const int FpdfPrinting = 0x800;
    private const int FpdfBitmapBgra = 4;
    private const int PrintModeEmf = 0;

    private static int _liveCount;

    private readonly SafeFileHandle _file;
    private readonly IntPtr _access;
    private readonly GCHandle _self;
    private readonly IntPtr _document;
    private readonly SizeD[] _pageSizes;
    private readonly HashSet<PrintPage> _openPages = new();
    private bool _disposed;

    private PdfiumPrintDocument(string path, SafeFileHandle file, IntPtr access, GCHandle self, IntPtr document, SizeD[] pageSizes)
    {
        Path = path;
        _file = file;
        _access = access;
        _self = self;
        _document = document;
        _pageSizes = pageSizes;
        Interlocked.Increment(ref _liveCount);
    }

    /// <summary>Open print documents (leak checks in tests).</summary>
    public static int LiveCount => Volatile.Read(ref _liveCount);

    public string Path { get; }

    public int PageCount => _pageSizes.Length;

    /// <summary>Page size in points as displayed (own /Rotate and CropBox applied).</summary>
    public SizeD GetPageSize(int pageIndex) => _pageSizes[pageIndex];

    /// <summary>Opens a PDF for printing; the file stays open (shared read and delete) until <see cref="Dispose"/>.</summary>
    /// <param name="path">The print PDF.</param>
    /// <param name="password">
    /// The one-time password of an encrypted print PDF (protected sources, decision 115); used for loading only, never kept.
    /// </param>
    /// <exception cref="IOException">The file cannot be read or is no PDF.</exception>
    public static PdfiumPrintDocument Open(string path, string? password = null)
    {
        PdfiumLibrary.EnsureInitialized();
        var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var length = RandomAccess.GetLength(file);
        if (length is <= 0 or > uint.MaxValue)
        {
            file.Dispose();
            throw new IOException(length <= 0 ? "Die Druckdatei ist leer." : "Die Druckdatei ist größer als 4 GB.");
        }

        var access = Marshal.AllocHGlobal(sizeof(NativeMethods.FileAccess));
        var self = GCHandle.Alloc(file);
        try
        {
            *(NativeMethods.FileAccess*)access = new NativeMethods.FileAccess
            {
                FileLength = (uint)length,
                GetBlock = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, int>)&GetBlock,
                Param = GCHandle.ToIntPtr(self),
            };

            lock (PdfiumLibrary.Sync)
            {
                var secret = password is null ? IntPtr.Zero : Marshal.StringToCoTaskMemUTF8(password);
                IntPtr document;
                try
                {
                    document = NativeMethods.FPDFLoadCustomDocument(access, secret);
                }
                finally
                {
                    if (secret != IntPtr.Zero)
                    {
                        Marshal.ZeroFreeCoTaskMemUTF8(secret);
                    }
                }

                if (document == IntPtr.Zero)
                {
                    throw new IOException($"Die Druckdatei konnte nicht geöffnet werden (PDFium-Fehler {NativeMethods.FPDFGetLastError()}).");
                }

                var count = NativeMethods.FPDFGetPageCount(document);
                var sizes = new SizeD[Math.Max(0, count)];
                var size = stackalloc float[2];
                for (var i = 0; i < sizes.Length; i++)
                {
                    sizes[i] = NativeMethods.FPDFGetPageSizeByIndexF(document, i, size) != 0 && size[0] > 0 && size[1] > 0
                        ? new SizeD(size[0], size[1])
                        : new SizeD(612, 792);
                }

                return new PdfiumPrintDocument(path, file, access, self, document, sizes);
            }
        }
        catch
        {
            self.Free();
            Marshal.FreeHGlobal(access);
            file.Dispose();
            throw;
        }
    }

    /// <summary>Loads a page for rendering (one parse per page, however many bands are rendered).</summary>
    public PrintPage LoadPage(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        lock (PdfiumLibrary.Sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var page = NativeMethods.FPDFLoadPage(_document, pageIndex);
            if (page == IntPtr.Zero)
            {
                throw new IOException($"Seite {pageIndex + 1} der Druckdatei konnte nicht geladen werden.");
            }

            var result = new PrintPage(this, page, _pageSizes[pageIndex]);
            _openPages.Add(result);
            return result;
        }
    }

    public void Dispose()
    {
        lock (PdfiumLibrary.Sync)
        {
            if (_disposed)
            {
                return;
            }

            foreach (var page in _openPages.ToList())
            {
                page.Dispose(); // pages before the document (the lock is re-entrant)
            }

            _disposed = true;
            NativeMethods.FPDFCloseDocument(_document);
        }

        _self.Free();
        Marshal.FreeHGlobal(_access);
        _file.Dispose();
        Interlocked.Decrement(ref _liveCount);
    }

    /// <summary>PDFium's block reader (called under the PDFium lock, synchronously within a PDFium call).</summary>
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int GetBlock(IntPtr param, uint position, byte* buffer, uint size)
    {
        try
        {
            var file = (SafeFileHandle)GCHandle.FromIntPtr(param).Target!;
            var span = new Span<byte>(buffer, checked((int)size));
            var offset = (long)position;
            while (span.Length > 0)
            {
                var read = RandomAccess.Read(file, span, offset);
                if (read <= 0)
                {
                    return 0;
                }

                span = span[read..];
                offset += read;
            }

            return 1;
        }
#pragma warning disable CA1031 // An exception must never cross into native code; PDFium treats 0 as a read error.
        catch (Exception)
#pragma warning restore CA1031
        {
            return 0;
        }
    }

    /// <summary>One loaded page of the print document. Close it (Dispose) before loading the next.</summary>
    public sealed class PrintPage : IDisposable
    {
        private readonly PdfiumPrintDocument _owner;
        private readonly IntPtr _page;
        private bool _closed;

        internal PrintPage(PdfiumPrintDocument owner, IntPtr page, SizeD size)
        {
            _owner = owner;
            _page = page;
            Size = size;
        }

        /// <summary>Size in points as displayed (own /Rotate applied).</summary>
        public SizeD Size { get; }

        /// <summary>
        /// Vector output into a device context: the page (as displayed, turned clockwise by <paramref name="quarterTurns"/>)
        /// fills the rectangle at (<paramref name="x"/>, <paramref name="y"/>) with the given size in device pixels.
        /// The caller owns the DC; offsets may be negative (printer margins).
        /// </summary>
        public void RenderToDevice(IntPtr hdc, int x, int y, int width, int height, int quarterTurns, PrintRenderOptions options)
        {
            var native = FpdfPrinting | ((options & PrintRenderOptions.Annotations) != 0 ? FpdfAnnot : 0);
            lock (PdfiumLibrary.Sync)
            {
                ThrowIfClosed();
                _ = NativeMethods.FPDFSetPrintMode(PrintModeEmf);
                NativeMethods.FPDFRenderPage(hdc, _page, x, y, Math.Max(1, width), Math.Max(1, height), Normalize(quarterTurns), native);
            }
        }

        /// <summary>
        /// Raster output: rows <paramref name="bandTop"/> .. +<paramref name="bandHeight"/> of the page rendered at
        /// <paramref name="pageWidth"/> x <paramref name="pageHeight"/> pixels (after the rotation), as a pooled BGRA buffer
        /// (white background). The caller disposes it after sending it to the printer.
        /// </summary>
        public PixelBuffer RenderBand(int pageWidth, int pageHeight, int quarterTurns, int bandTop, int bandHeight, PrintRenderOptions options, CancellationToken cancellationToken)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageWidth);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageHeight);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bandHeight);
            var native = FpdfPrinting
                | ((options & PrintRenderOptions.Annotations) != 0 ? FpdfAnnot : 0)
                | ((options & PrintRenderOptions.Grayscale) != 0 ? FpdfGrayscale : 0);
            var stride = pageWidth * 4;
            var pixels = ArrayPool<byte>.Shared.Rent(checked(stride * bandHeight));
            var ok = false;
            try
            {
                fixed (byte* data = pixels)
                {
                    lock (PdfiumLibrary.Sync)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        ThrowIfClosed();
                        var bitmap = NativeMethods.FPDFBitmapCreateEx(pageWidth, bandHeight, FpdfBitmapBgra, (IntPtr)data, stride);
                        if (bitmap == IntPtr.Zero)
                        {
                            throw new InsufficientMemoryException("PDFium konnte kein Druckband anlegen.");
                        }

                        try
                        {
                            _ = NativeMethods.FPDFBitmapFillRect(bitmap, 0, 0, pageWidth, bandHeight, 0xFFFFFFFF);
                            NativeMethods.FPDFRenderPageBitmap(bitmap, _page, 0, -bandTop, pageWidth, pageHeight, Normalize(quarterTurns), native);
                        }
                        finally
                        {
                            NativeMethods.FPDFBitmapDestroy(bitmap);
                        }
                    }
                }

                ok = true;
                return new PixelBuffer(pageWidth, bandHeight, stride, pixels, static a => ArrayPool<byte>.Shared.Return(a));
            }
            finally
            {
                if (!ok)
                {
                    ArrayPool<byte>.Shared.Return(pixels);
                }
            }
        }

        public void Dispose()
        {
            lock (PdfiumLibrary.Sync)
            {
                if (_closed)
                {
                    return;
                }

                _closed = true;
                _owner._openPages.Remove(this);
                NativeMethods.FPDFClosePage(_page);
            }
        }

        private static int Normalize(int quarterTurns) => ((quarterTurns % 4) + 4) % 4;

        private void ThrowIfClosed()
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            ObjectDisposedException.ThrowIf(_owner._disposed, _owner);
        }
    }
}
