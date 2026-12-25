using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;

namespace PdfViewer.Worker;

/// <summary>
/// The pages of a print job (decision 175): the file <see cref="PageAssembly"/> has written, kept in the memory of this process and
/// read by PDFium block by block. Pages are drawn as vectors into a metafile (<see cref="Record"/>, decision 174) or rendered in bands
/// (<see cref="RenderBand"/>). One page stays loaded, because its bands follow each other.
/// </summary>
internal sealed unsafe partial class PrintDocument
{
    private const int FpdfAnnot = 0x01;
    private const int FpdfGrayscale = 0x08;

    /// <summary>Annotations by their print flag, print quality for images.</summary>
    private const int FpdfPrinting = 0x800;
    private const int FpdfBitmapBgra = 4;
    private const int PrintModeEmf = 0;
    private const int MapAnisotropic = 8;

    private readonly IntPtr _document;
    private int _loaded = -1;
    private IntPtr _page;

    private PrintDocument(IntPtr document, int pageCount) => (_document, PageCount) = (document, pageCount);

    public int PageCount { get; }

    /// <summary>Opens the file. It stays open until this process ends, so nothing is ever closed here.</summary>
    /// <exception cref="PdfAssemblyException">PDFium cannot read what it has written.</exception>
    public static PrintDocument Open(MemoryFile file)
    {
        if (file.Length is <= 0 or > uint.MaxValue)
        {
            throw new PdfAssemblyException(WorkerError.NotWritten, "print file empty or larger than 4 GB");
        }

        var access = (NativeMethods.FileAccess*)NativeMemory.Alloc((nuint)sizeof(NativeMethods.FileAccess));
        *access = new NativeMethods.FileAccess
        {
            FileLength = (uint)file.Length,
            GetBlock = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, uint, byte*, uint, int>)&GetBlock,
            Param = GCHandle.ToIntPtr(GCHandle.Alloc(file)),
        };
        lock (PdfiumLibrary.Sync)
        {
            var document = NativeMethods.FPDFLoadCustomDocument((IntPtr)access, IntPtr.Zero);
            return document != IntPtr.Zero
                ? new PrintDocument(document, NativeMethods.FPDFGetPageCount(document))
                : throw new PdfAssemblyException(WorkerError.NotWritten, "print file not readable");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int GetBlock(IntPtr param, uint position, byte* buffer, uint size) =>
        ((MemoryFile)GCHandle.FromIntPtr(param).Target!).TryRead(position, new Span<byte>(buffer, (int)Math.Min(size, int.MaxValue))) ? 1 : 0;

    /// <summary>
    /// Draws a page into a metafile and returns it. The metafile has no printer to refer to; its reference is the invisible desktop of
    /// this process. That does not matter: one unit is set to one pixel of the printer, PDFium draws in units, and only units are read
    /// again. The size of the desktop only appears in the header.
    /// </summary>
    public byte[] Record(PrintPageRequest request)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = Load(request.Page);
            var target = request.Target;
            var dc = CreateEnhMetaFileW(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (dc == IntPtr.Zero)
            {
                throw new InsufficientMemoryException();
            }

            int drawn;
            IntPtr metafile;
            try
            {
                int* reference = stackalloc int[4];
                _ = GetClipBox(dc, reference); // the whole reference device
                _ = SetMapMode(dc, MapAnisotropic);
                SetWindowExtEx(dc, target.SurfaceWidth, target.SurfaceHeight, IntPtr.Zero);
                SetViewportExtEx(dc, Math.Max(1, reference[2]), Math.Max(1, reference[3]), IntPtr.Zero);
                _ = IntersectClipRect(dc, target.ClipX, target.ClipY, target.ClipX + target.ClipWidth, target.ClipY + target.ClipHeight);
                _ = NativeMethods.FPDFSetPrintMode(PrintModeEmf);
                drawn = NativeMethods.FPDFRenderPage(dc, page, target.X, target.Y, target.Width, target.Height, target.QuarterTurns, FpdfPrinting | (request.Annotations ? FpdfAnnot : 0));
            }
            finally
            {
                metafile = CloseEnhMetaFile(dc);
            }

            if (metafile == IntPtr.Zero)
            {
                throw new InsufficientMemoryException();
            }

            try
            {
                if (drawn == 0)
                {
                    throw new PdfAssemblyException(WorkerError.PageUnreadable, "page not drawn");
                }

                return Bits(metafile, request);
            }
            finally
            {
                DeleteEnhMetaFile(metafile);
            }
        }
    }

    private static byte[] Bits(IntPtr metafile, PrintPageRequest request)
    {
        var size = GetEnhMetaFileBits(metafile, 0, null);
        if (size == 0 || size > request.MaxBytes)
        {
            throw new PdfAssemblyException(WorkerError.TooLarge, "page too large");
        }

        var data = GC.AllocateUninitializedArray<byte>(checked((int)size));
        fixed (byte* bits = data)
        {
            if (GetEnhMetaFileBits(metafile, size, bits) != size)
            {
                throw new InsufficientMemoryException();
            }
        }

        try
        {
            // The app checks it anyway. Refused here, the page is printed as a picture; refused there, the file counts as malicious.
            PageRecording.Read(data, request.Target.SurfaceWidth, request.Target.SurfaceHeight);
            return data;
        }
        catch (WireFormatException ex)
        {
            throw new PdfAssemblyException(WorkerError.NotPrintable, ex.Message);
        }
    }

    /// <summary>Renders rows of a page into <paramref name="memory"/>, which has room for them.</summary>
    public void RenderBand(PrintBandRequest request, IntPtr memory)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = Load(request.Page);
            var bitmap = NativeMethods.FPDFBitmapCreateEx(request.Width, request.Rows, FpdfBitmapBgra, memory, checked(request.Width * 4));
            if (bitmap == IntPtr.Zero)
            {
                throw new InsufficientMemoryException();
            }

            try
            {
                _ = NativeMethods.FPDFBitmapFillRect(bitmap, 0, 0, request.Width, request.Rows, 0xFFFFFFFF);
                NativeMethods.FPDFRenderPageBitmap(
                    bitmap, page, 0, -request.Top, request.Width, request.Height, request.QuarterTurns,
                    FpdfPrinting | (request.Annotations ? FpdfAnnot : 0) | (request.Grayscale ? FpdfGrayscale : 0));
            }
            finally
            {
                NativeMethods.FPDFBitmapDestroy(bitmap);
            }
        }
    }

    private IntPtr Load(int index)
    {
        if (index == _loaded)
        {
            return _page;
        }

        if (_page != IntPtr.Zero)
        {
            NativeMethods.FPDFClosePage(_page);
            (_page, _loaded) = (IntPtr.Zero, -1);
        }

        var page = index < PageCount ? NativeMethods.FPDFLoadPage(_document, index) : IntPtr.Zero;
        if (page == IntPtr.Zero)
        {
            throw new PdfAssemblyException(WorkerError.PageUnreadable, "page not loaded");
        }

        (_page, _loaded) = (page, index);
        return page;
    }

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr CreateEnhMetaFileW(IntPtr reference, IntPtr file, IntPtr frame, IntPtr description);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial IntPtr CloseEnhMetaFile(IntPtr dc);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteEnhMetaFile(IntPtr metafile);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetEnhMetaFileBits(IntPtr metafile, uint size, byte* data);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetClipBox(IntPtr dc, int* rect);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int SetMapMode(IntPtr dc, int mode);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowExtEx(IntPtr dc, int width, int height, IntPtr previous);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetViewportExtEx(IntPtr dc, int width, int height, IntPtr previous);

    [LibraryImport("gdi32")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
}
