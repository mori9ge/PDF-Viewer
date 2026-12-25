using System.Runtime.InteropServices;

namespace PdfViewer.Pdfium;

/// <summary>
/// Direct calls into the same native <c>pdfium.dll</c> that PDFiumCore loads. Same library, same lock
/// (<see cref="PdfiumLibrary.Sync"/>); no additional dependency.
/// <list type="bullet">
/// <item>Three annotation functions whose PDFiumCore wrappers take a single point object where PDFium expects a point
/// array (FS_POINTF*) or do not accept null. Points are pairs of floats (x, y).</item>
/// <item>The Windows printing functions (decisions 51, 174; only the worker calls them): <c>FPDF_RenderPage</c> renders into a device context (HDC), which
/// PDFiumCore does not wrap because it exists only in Windows builds; <c>FPDF_SetPrintMode</c> selects how PDFium
/// talks to printer DCs; <c>FPDF_LoadCustomDocument</c> reads the pages of a print job block by block from the
/// memory of the print worker (decision 175). A document loaded that way has no PDFiumCore wrapper object, so its few page and bitmap calls are
/// declared here with raw handles as well.</item>
/// </list>
/// </summary>
internal static partial class NativeMethods
{
    private const string Library = "pdfium";

    /// <summary>unsigned long FPDFAnnot_GetInkListPath(FPDF_ANNOTATION, unsigned long path_index, FS_POINTF* buffer, unsigned long length).</summary>
    [LibraryImport(Library, EntryPoint = "FPDFAnnot_GetInkListPath")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static unsafe partial uint FPDFAnnotGetInkListPath(IntPtr annot, uint pathIndex, float* buffer, uint length);

    /// <summary>FPDF_BOOL FPDFAnnot_SetAP(FPDF_ANNOTATION, FPDF_ANNOT_APPEARANCEMODE, FPDF_WIDESTRING value); null removes it.</summary>
    [LibraryImport(Library, EntryPoint = "FPDFAnnot_SetAP")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial int FPDFAnnotSetAP(IntPtr annot, int appearanceMode, IntPtr value);

    /// <summary>int FPDFAnnot_AddInkStroke(FPDF_ANNOTATION, const FS_POINTF* points, size_t point_count).</summary>
    [LibraryImport(Library, EntryPoint = "FPDFAnnot_AddInkStroke")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static unsafe partial int FPDFAnnotAddInkStroke(IntPtr annot, float* points, nuint pointCount);

    // ---------------------------------------------------------------- printing (decision 51)

    /// <summary>
    /// FPDF_BOOL FPDF_RenderPage(HDC dc, FPDF_PAGE page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags).
    /// On a printer or EMF DC PDFium uses its GDI printer driver: paths and glyph outlines stay vectors, only
    /// transparency groups (e.g. multiplied highlights) are composited into bitmaps at device resolution.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "FPDF_RenderPage")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial int FPDFRenderPage(IntPtr dc, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    /// <summary>FPDF_BOOL FPDF_SetPrintMode(int mode): 0 = EMF (works with every GDI driver), 1 = text only, 2/3 = PostScript.</summary>
    [LibraryImport(Library, EntryPoint = "FPDF_SetPrintMode")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial int FPDFSetPrintMode(int mode);

    /// <summary>FPDF_DOCUMENT FPDF_LoadCustomDocument(FPDF_FILEACCESS* access, FPDF_BYTESTRING password).</summary>
    [LibraryImport(Library, EntryPoint = "FPDF_LoadCustomDocument")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial IntPtr FPDFLoadCustomDocument(IntPtr fileAccess, IntPtr password);

    /// <summary>
    /// FPDF_DOCUMENT FPDF_LoadMemDocument64(const void* data_buf, size_t size, FPDF_BYTESTRING password). Declared here so
    /// the password bytes are encoded and overwritten by the caller (decision 131, <see cref="PdfiumPasswords"/>).
    /// </summary>
    [LibraryImport(Library, EntryPoint = "FPDF_LoadMemDocument64")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial IntPtr FPDFLoadMemDocument64(IntPtr data, nuint size, IntPtr password);

    [LibraryImport(Library, EntryPoint = "FPDF_GetPageCount")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial int FPDFGetPageCount(IntPtr document);

    /// <summary>FPDF_BOOL FPDF_GetPageSizeByIndexF(FPDF_DOCUMENT, int, FS_SIZEF* size): /Rotate and CropBox applied, page not parsed.</summary>
    [LibraryImport(Library, EntryPoint = "FPDF_GetPageSizeByIndexF")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static unsafe partial int FPDFGetPageSizeByIndexF(IntPtr document, int index, float* size);

    [LibraryImport(Library, EntryPoint = "FPDF_LoadPage")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial IntPtr FPDFLoadPage(IntPtr document, int index);

    [LibraryImport(Library, EntryPoint = "FPDF_ClosePage")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial void FPDFClosePage(IntPtr page);

    [LibraryImport(Library, EntryPoint = "FPDF_CloseDocument")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial void FPDFCloseDocument(IntPtr document);

    [LibraryImport(Library, EntryPoint = "FPDF_GetLastError")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial uint FPDFGetLastError();

    [LibraryImport(Library, EntryPoint = "FPDFBitmap_CreateEx")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial IntPtr FPDFBitmapCreateEx(int width, int height, int format, IntPtr firstScan, int stride);

    [LibraryImport(Library, EntryPoint = "FPDFBitmap_FillRect")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial int FPDFBitmapFillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

    [LibraryImport(Library, EntryPoint = "FPDFBitmap_Destroy")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial void FPDFBitmapDestroy(IntPtr bitmap);

    [LibraryImport(Library, EntryPoint = "FPDF_RenderPageBitmap")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })]
    internal static partial void FPDFRenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    /// <summary>
    /// FPDF_FILEACCESS: <c>unsigned long m_FileLen</c> (32 bit on Windows), the block reader and its parameter. Must stay
    /// at a fixed address as long as the document is open.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct FileAccess
    {
        public uint FileLength;
        public IntPtr GetBlock;
        public IntPtr Param;
    }
}
