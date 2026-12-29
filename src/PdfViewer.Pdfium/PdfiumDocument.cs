using System.Buffers;
using System.IO;
using System.Runtime.InteropServices;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Limits;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Text;
using PDFiumCore;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium;

/// <summary>
/// PDFium-backed document: page geometry, tile rendering and text extraction.
/// Every PDFium call runs under <see cref="PdfiumLibrary.Sync"/> (see there for the reasoning).
/// Native handles: FPDF_PAGE handles are kept in a small LRU (loading a page parses its content,
/// so rendering 20 tiles must not parse it 20 times) and are closed on eviction and on Dispose;
/// FPDF_TEXTPAGE and FPDF_BITMAP handles are always closed in finally blocks.
/// </summary>
public sealed partial class PdfiumDocument : IPdfDocument, ISourceDocument
{
    private const int FpdfBitmapBgra = 4;
    private const int FpdfAnnot = 0x01;
    private const int FpdfPageObjText = 1;
    private const int FpdfPageObjImage = 3;
    private const int FpdfPageObjForm = 5;

    // Use PDFium's own (FreeType) glyph rasterizer instead of Windows GDI text: GDI rasterizes glyphs that
    // are cut by the bitmap edge differently, which shows up as glyph differences along tile seams.
    private const int FpdfNoNativeText = 0x04;

    // Render as for printing: annotations and fields by their print flag (print preview, decision 53).
    private const int FpdfPrinting = 0x800;
    private const int MaxOpenPages = 8;
    private const int RenderMargin = 64;

    // Scale used to derive the page->display matrix from integer FPDF_PageToDevice results precisely.
    private const int MatrixProbeScale = 64;

    // Largest device coordinate handed to PDFium (int parameters): 2^30, so a sum or difference of two still fits.
    private const double MaxDevicePixels = 1 << 30;

    // Light blue (0xBBGGRR) and alpha of the field highlight, as in Chromium's PDF viewer.
    private const ulong FieldHighlightColor = 0xFFE4DD;
    private const byte FieldHighlightAlpha = 100;

    private readonly FpdfDocumentT _document;
    private readonly IntPtr _fileBuffer;
    private readonly long _fileLength;
    private readonly string? _password;
    private readonly Action? _releaseBuffer;
    private readonly SizeD[] _pageSizes;
    private readonly int?[] _rotations;
    private readonly PageAnnotations?[] _annotations;
    private readonly LinkedList<(int Index, FpdfPageT Page)> _openPages = new();
    private readonly FPDF_FORMFILLINFO? _formInfo;
    private readonly FpdfFormHandleT? _form;
    private bool _disposed;

    private static int _liveCount;
    private static int _nativeCount;

    /// <param name="releaseBuffer">Called when the document is closed, for a buffer owned by someone else (shared memory); null: the
    /// buffer comes from <see cref="NativeMemory.Alloc(nuint)"/> and is freed.</param>
    private PdfiumDocument(FpdfDocumentT document, IntPtr fileBuffer, long fileLength, string? password, SizeD[] pageSizes, Action? releaseBuffer = null)
    {
        _releaseBuffer = releaseBuffer;
        _document = document;
        _fileBuffer = fileBuffer;
        _fileLength = fileLength;
        _password = password;
        _pageSizes = pageSizes;
        _rotations = new int?[pageSizes.Length];
        _annotations = new PageAnnotations?[pageSizes.Length];

        // Forms: a headless form-fill environment (decision 42). It draws the widgets (FPDF_FFLDraw) and later takes the
        // edited values; nothing is forwarded from the UI. Caller holds the PDFium lock.
        FormKind = PdfiumForms.KindOf(document);
        if (FormKind != FormKind.None)
        {
            _formInfo = new FPDF_FORMFILLINFO { Version = 1 };
            var form = fpdf_formfill.FPDFDOC_InitFormFillEnvironment(document, _formInfo);
            if (form is not null && form.__Instance != IntPtr.Zero)
            {
                _form = form;
                fpdf_formfill.FPDF_SetFormFieldHighlightColor(form, 0, FieldHighlightColor);
            }
            else
            {
                _formInfo.Dispose();
                _formInfo = null;
            }
        }

        Interlocked.Increment(ref _liveCount);
    }

    public int PageCount => _pageSizes.Length;

    /// <summary>The kind of form of the file (none, AcroForm, XFA).</summary>
    public FormKind FormKind { get; }

    /// <summary>The document has a form environment (an /AcroForm, possibly with XFA): widgets are drawn.</summary>
    public bool HasForm => _form is not null;

    /// <summary>A second, independent document on the same file data (<see cref="IAssemblySource.OpenWorkingCopy"/>); this one stays open meanwhile.</summary>
    internal WorkingCopy OpenWorkingCopy()
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            return WorkingCopy.Of(PdfiumPasswords.LoadMemDocument(_fileBuffer, _fileLength, _password));
        }
    }

    /// <summary>Annotations are missing in this copy because the viewer draws them (<see cref="ImportAnnotations"/>).</summary>
    internal bool HasTakenOverAnnotations => _annotations.Any(a => a is { File.IsEmpty: false });

    /// <summary>A document of its own on the same data, as the file is; this one stays open meanwhile.</summary>
    internal PdfiumDocument OpenAgain()
    {
        var passwords = string.IsNullOrEmpty(_password) ? Array.Empty<byte[]>() : Core.Security.PasswordRules.OpenEncodings(_password);
        try
        {
            ThrowIfDisposed();
            return (Opening.Load(_fileBuffer, _fileLength, passwords, out _) ?? throw new PdfAssemblyException(Core.Sandbox.WorkerError.SourceUnreadable, "Die Datei konnte nicht erneut geöffnet werden.")).Finish();
        }
        finally
        {
            PdfiumPasswords.Clear(passwords);
        }
    }

    IReadOnlyList<FormWidgetData>? ISourceDocument.FormWidgets => Volatile.Read(ref _widgets);

    private IReadOnlyList<FormWidgetData>? _widgets;

    /// <summary>A copy: the worker only gets shared memory.</summary>
    unsafe Sandbox.SharedMemory ISourceDocument.ShareFile()
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            var file = Sandbox.SharedMemory.Create(_fileLength);
            Buffer.MemoryCopy((void*)_fileBuffer, (void*)file.Address, _fileLength, _fileLength);
            return file;
        }
    }

    /// <summary>Open documents in the process (native handles not yet closed); diagnostics for leak checks.</summary>
    public static int LiveCount => Volatile.Read(ref _liveCount);

    /// <summary>
    /// Native documents opened by <see cref="TryOpen(string, string?, ResourceConsent?)"/> and not yet closed, including
    /// those of an opening that is still checking or was refused (tests: every handle is closed again, decision 110).
    /// </summary>
    internal static int NativeDocumentCount => Volatile.Read(ref _nativeCount);

    /// <summary>
    /// Opens a PDF. The file is read once into unmanaged memory that lives as long as the document (decision 110): no
    /// managed copy, PDFium's ANSI path handling is avoided, and the file stays unlocked on disk.
    /// </summary>
    /// <param name="consent">Checks the resource limits (see <see cref="TryOpen(string, string?, ResourceConsent?)"/>); null checks nothing.</param>
    /// <exception cref="PdfOpenException">The file is unreadable, damaged, needs a (different) password, is beyond the
    /// limits or the user said no.</exception>
    public static PdfiumDocument Open(string path, string? password = null, ResourceConsent? consent = null) => TryOpen(path, password, consent).GetDocument();

    /// <summary>Opens a PDF from memory (the data is copied; the array may be reused afterwards).</summary>
    /// <exception cref="PdfOpenException">The data is damaged or needs a (different) password.</exception>
    public static PdfiumDocument Open(byte[] bytes, string? password = null) => TryOpen(bytes, password).GetDocument();

    /// <summary>
    /// Like <see cref="Open(string, string?, ResourceConsent?)"/>, but the expected failures (unreadable, damaged,
    /// password needed or wrong, beyond the limits, declined) come back as <see cref="PdfOpenResult.Error"/> instead of
    /// being thrown (decision 96): asking for a password is the normal way of opening a protected file, not an error, and
    /// an exception thrown in a worker task stops the Visual Studio debugger as "user-unhandled" although the caller
    /// handles it.
    /// <para>
    /// With <paramref name="consent"/>, every file a user opens is checked against <see cref="ResourceLimits"/>
    /// (decision 110): the file size before it is read, the page count before the page sizes are read, the page sizes
    /// before the document is built. A question goes to the consent, never under the PDFium lock. On "no" or a rejection
    /// every handle is closed and the memory freed. Without a consent (a file this app has just written, the reopening
    /// after a save) nothing is checked.
    /// </para>
    /// </summary>
    public static PdfOpenResult TryOpen(string path, string? password = null, ResourceConsent? consent = null)
    {
        IntPtr buffer;
        long length;
        try
        {
            // Shared for reading, writing and deleting: the file is not locked while it is read (or while the user is
            // asked about its size), and it is closed again before PDFium sees the data.
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan);
            length = RandomAccess.GetLength(file);
            if (Refuse(consent, ResourceLimits.CheckFileSize(length)) is { } refused)
            {
                return refused;
            }

            if (length == 0)
            {
                return new PdfOpenResult(null, new PdfOpenException(PdfOpenError.InvalidFormat, "Die Datei ist leer."));
            }

            buffer = ReadIntoNativeMemory(file, length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return new PdfOpenResult(null, new PdfOpenException(PdfOpenError.Unreadable, $"Die Datei kann nicht gelesen werden: {ex.Message}", ex));
        }
        catch (OutOfMemoryException ex)
        {
            // One large allocation failed (nothing else is affected): too large for the memory that is free.
            return new PdfOpenResult(null, new PdfOpenException(PdfOpenError.TooLarge, "Für die Datei ist nicht genug Arbeitsspeicher frei.", ex));
        }

        return OpenBuffer(buffer, length, password, consent);
    }

    /// <summary>Like <see cref="Open(byte[], string?)"/>, failures as <see cref="PdfOpenResult.Error"/> (see <see cref="TryOpen(string, string?, ResourceConsent?)"/>).</summary>
    public static unsafe PdfOpenResult TryOpen(byte[] bytes, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length == 0)
        {
            return new PdfOpenResult(null, new PdfOpenException(PdfOpenError.InvalidFormat, "Die Datei ist leer."));
        }

        var buffer = (IntPtr)NativeMemory.Alloc((nuint)bytes.Length);
        bytes.CopyTo(new Span<byte>((void*)buffer, bytes.Length));
        return OpenBuffer(buffer, bytes.Length, password, null);
    }

    /// <summary>
    /// Reads <paramref name="length"/> bytes of the file into one buffer from <see cref="NativeMemory.Alloc(nuint)"/>,
    /// in chunks of at most 1 GB (no managed copy, files over 2 GB work). The caller owns the buffer.
    /// </summary>
    /// <exception cref="IOException">The file became shorter while it was read.</exception>
    /// <exception cref="OutOfMemoryException">The buffer could not be allocated.</exception>
    private static unsafe IntPtr ReadIntoNativeMemory(Microsoft.Win32.SafeHandles.SafeFileHandle file, long length)
    {
        const int Chunk = 1 << 30;
        var buffer = NativeMemory.Alloc((nuint)length);
        try
        {
            for (long offset = 0; offset < length;)
            {
                var read = RandomAccess.Read(file, new Span<byte>((byte*)buffer + offset, (int)Math.Min(Chunk, length - offset)), offset);
                if (read == 0)
                {
                    throw new IOException("Die Datei wurde beim Lesen kürzer.");
                }

                offset += read;
            }

            return (IntPtr)buffer;
        }
        catch
        {
            NativeMemory.Free(buffer);
            throw;
        }
    }

    /// <summary>
    /// Opens the document in <paramref name="buffer"/> (from <see cref="NativeMemory.Alloc(nuint)"/>), which the document
    /// takes over; on every failure the buffer is freed and an opened PDFium document closed here.
    /// </summary>
    private static unsafe PdfOpenResult OpenBuffer(IntPtr buffer, long length, string? password, ResourceConsent? consent)
    {
        PdfiumLibrary.EnsureInitialized();
        FpdfDocumentT? doc = null;
        var ownsBuffer = true;
        try
        {
            int count;
            lock (PdfiumLibrary.Sync)
            {
                doc = PdfiumPasswords.LoadMemDocument(buffer, length, password);
                if (doc is null || doc.__Instance == IntPtr.Zero)
                {
                    doc = null;
                    return new PdfOpenResult(null, PdfOpenException.FromPdfiumError(fpdfview.FPDF_GetLastError(), passwordGiven: !string.IsNullOrEmpty(password)));
                }

                Interlocked.Increment(ref _nativeCount);
                count = fpdfview.FPDF_GetPageCount(doc);
            }

            // Before the pages are read: a million pages cost 2,3 GB and 15 s there (decision 107).
            if (Refuse(consent, ResourceLimits.CheckPageCount(count)) is { } tooMany)
            {
                return tooMany;
            }

            var sizes = ReadPageSizes(doc, count);
            if (consent is not null && Refuse(consent, ResourceLimits.CheckPageSizes(sizes)) is { } tooLarge)
            {
                return tooLarge;
            }

            lock (PdfiumLibrary.Sync)
            {
                var opened = new PdfiumDocument(doc, buffer, length, password, sizes);
                (doc, ownsBuffer) = (null, false); // closed and freed by the document from now on
                try
                {
                    opened.ReadSecurity();
                }
                catch
                {
                    opened.Dispose();
                    throw;
                }

                return new PdfOpenResult(opened, null);
            }
        }
        finally
        {
            if (doc is not null)
            {
                lock (PdfiumLibrary.Sync)
                {
                    fpdfview.FPDF_CloseDocument(doc);
                    Interlocked.Decrement(ref _nativeCount);
                }
            }

            if (ownsBuffer)
            {
                NativeMemory.Free((void*)buffer);
            }
        }
    }

    /// <summary>
    /// A document the PDF worker opens in two steps (decision 167): the app first gets the page count and may ask the user before
    /// the page sizes are read. The memory belongs to the caller and must outlive the document; the worker maps it once and ends
    /// with it.
    /// </summary>
    internal sealed class Opening
    {
        private readonly FpdfDocumentT _document;
        private readonly IntPtr _buffer;
        private readonly long _length;

        private Opening(FpdfDocumentT document, IntPtr buffer, long length)
        {
            (_document, _buffer, _length) = (document, buffer, length);
            PageCount = Math.Max(0, fpdfview.FPDF_GetPageCount(document));
            FormKind = PdfiumForms.KindOf(document);
            SecurityRevision = fpdfview.FPDF_GetSecurityHandlerRevision(document);
            HasOwnerRights = SecurityRevision < 0 || AllPermissions(fpdfview.FPDF_GetDocPermissions(document));
        }

        public int PageCount { get; }

        public FormKind FormKind { get; }

        public int SecurityRevision { get; }

        public bool HasOwnerRights { get; }

        /// <summary>The opened document, or null and PDFium's error code.</summary>
        /// <param name="passwordForms">See <see cref="PdfiumPasswords.LoadMemDocument(IntPtr, long, IReadOnlyList{byte[]})"/>.</param>
        public static Opening? Load(IntPtr buffer, long length, IReadOnlyList<byte[]> passwordForms, out ulong error)
        {
            PdfiumLibrary.EnsureInitialized();
            lock (PdfiumLibrary.Sync)
            {
                error = 0;
                var document = PdfiumPasswords.LoadMemDocument(buffer, length, passwordForms);
                if (document is null || document.__Instance == IntPtr.Zero)
                {
                    error = fpdfview.FPDF_GetLastError();
                    return null;
                }

                Interlocked.Increment(ref _nativeCount);
                return new Opening(document, buffer, length);
            }
        }

        /// <summary>Reads the page sizes and builds the document (without a password: the worker never keeps it).</summary>
        public PdfiumDocument Finish()
        {
            var sizes = ReadPageSizes(_document, PageCount);
            lock (PdfiumLibrary.Sync)
            {
                var opened = new PdfiumDocument(_document, _buffer, _length, null, sizes, static () => { });
                opened.ReadSecurity();
                return opened;
            }
        }
    }

    /// <summary>
    /// The display size of every page (/Rotate and CropBox applied; does not parse the pages). Invalid sizes become US
    /// Letter as before. Takes the PDFium lock in blocks of 4096 pages, so other documents keep rendering while a very
    /// long one is opened.
    /// </summary>
    private static SizeD[] ReadPageSizes(FpdfDocumentT doc, int count)
    {
        const int Block = 4096;
        var sizes = new SizeD[Math.Max(0, count)];
        using var size = new FS_SIZEF_();
        for (var start = 0; start < sizes.Length; start += Block)
        {
            lock (PdfiumLibrary.Sync)
            {
                for (var i = start; i < Math.Min(sizes.Length, start + Block); i++)
                {
                    sizes[i] = fpdfview.FPDF_GetPageSizeByIndexF(doc, i, size) != 0 && size.Width > 0 && size.Height > 0
                            && float.IsFinite(size.Width) && float.IsFinite(size.Height)
                        ? new SizeD(size.Width, size.Height)
                        : new SizeD(612, 792);
                }
            }
        }

        return sizes;
    }

    /// <summary>The error for a verdict that does not let the file open, or null to go on (always without a consent).</summary>
    private static PdfOpenResult? Refuse(ResourceConsent? consent, ResourceVerdict verdict) => consent?.Decide(verdict) switch
    {
        null or ResourceDecision.Proceed => null,
        ResourceDecision.Declined => new PdfOpenResult(null, new PdfOpenException(PdfOpenError.Declined, "Das Öffnen wurde abgebrochen.")),
        _ => new PdfOpenResult(null, new PdfOpenException(PdfOpenError.TooLarge, verdict.Reason)),
    };

    /// <summary>The display sizes of all pages.</summary>
    internal IReadOnlyList<SizeD> PageSizes => _pageSizes;

    public SizeD GetPageSize(int pageIndex) => _pageSizes[pageIndex];

    /// <summary>Display size including an additional clockwise rotation (0, 90, 180, 270).</summary>
    public SizeD GetPageSize(int pageIndex, int rotation) => rotation is 90 or 270 ? new SizeD(_pageSizes[pageIndex].Height, _pageSizes[pageIndex].Width) : _pageSizes[pageIndex];

    /// <summary>The native document handle for page import (assembler). Use only under <see cref="PdfiumLibrary.Sync"/>.</summary>
    internal FpdfDocumentT Handle
    {
        get
        {
            ThrowIfDisposed();
            return _document;
        }
    }

    public int GetPageRotation(int pageIndex)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            return _rotations[pageIndex] ??= fpdf_edit.FPDFPageGetRotation(GetPage(pageIndex)) * 90;
        }
    }

    /// <summary>Renders a region of the page as displayed (rotation 0).</summary>
    public PixelBuffer RenderTile(int pageIndex, RectD sourceRect, int targetWidth, int targetHeight, CancellationToken cancellationToken) =>
        RenderTile(pageIndex, 0, sourceRect, targetWidth, targetHeight, cancellationToken);

    /// <summary>
    /// Renders <paramref name="sourceRect"/> (points, in the display orientation after an additional clockwise
    /// <paramref name="rotation"/>) into a pooled BGRA buffer of the target size. PDFium applies the rotation itself
    /// (rotate parameter of FPDF_RenderPageBitmap), so rotated pages are vector-sharp.
    /// </summary>
    public PixelBuffer RenderTile(int pageIndex, int rotation, RectD sourceRect, int targetWidth, int targetHeight, CancellationToken cancellationToken) =>
        RenderTile(pageIndex, rotation, sourceRect, targetWidth, targetHeight, null, cancellationToken);

    /// <summary>
    /// Like <see cref="RenderTile(int, int, RectD, int, int, CancellationToken)"/>; form fields are drawn with
    /// FPDF_FFLDraw on top of the page (same position, size and rotation, so tiles with an offset work). With
    /// <paramref name="forms"/>, the document first takes the given form values (under the same lock, so the tile shows
    /// exactly that state) and the field highlight is switched as requested.
    /// </summary>
    public PixelBuffer RenderTile(int pageIndex, int rotation, RectD sourceRect, int targetWidth, int targetHeight, FormRenderState? forms, CancellationToken cancellationToken) =>
        RenderTile(pageIndex, rotation, sourceRect, targetWidth, targetHeight, forms, TileRenderMode.Display, cancellationToken);

    /// <summary>
    /// Like <see cref="RenderTile(int, int, RectD, int, int, FormRenderState?, CancellationToken)"/>, for the print preview
    /// (decision 53): <see cref="TileRenderMode.Print"/> renders like the printer does (<c>FPDF_PRINTING</c>: annotations
    /// by their print flag); <see cref="TileRenderMode.PrintWithoutAnnotations"/> leaves out every annotation and form field.
    /// </summary>
    public PixelBuffer RenderTile(int pageIndex, int rotation, RectD sourceRect, int targetWidth, int targetHeight, FormRenderState? forms, TileRenderMode mode, CancellationToken cancellationToken)
    {
        var tile = TilePlacement.Of(GetPageSize(pageIndex, rotation), sourceRect, targetWidth, targetHeight);

        // Pooled: tiles are rendered continuously and these arrays would otherwise land on the Large Object Heap.
        // The whole bitmap is filled below, so stale pool contents never show.
        var padded = RenderPadded(pageIndex, rotation, tile, forms, mode, cancellationToken);
        if (!tile.HasMargin)
        {
            return new PixelBuffer(targetWidth, targetHeight, tile.PaddedStride, padded, ReturnToPool);
        }

        var stride = targetWidth * 4;
        var pixels = ArrayPool<byte>.Shared.Rent(stride * targetHeight);
        tile.CopyWithoutMargin(padded, pixels, stride);
        ArrayPool<byte>.Shared.Return(padded);
        return new PixelBuffer(targetWidth, targetHeight, stride, pixels, ReturnToPool);
    }

    /// <summary>
    /// Like <see cref="RenderTile(int, int, RectD, int, int, FormRenderState?, TileRenderMode, CancellationToken)"/>, into
    /// memory of the caller (the PDF worker: shared memory, decision 165), with the margin of <paramref name="tile"/> still
    /// around it. Cutting it off here would keep the only PDFium thread busy with copying; the app reads around it.
    /// </summary>
    internal void RenderTileInto(IntPtr target, int pageIndex, int rotation, TilePlacement tile, FormRenderState? forms, TileRenderMode mode, CancellationToken cancellationToken) =>
        RenderCore(target, pageIndex, rotation, tile, forms, mode, cancellationToken);

    /// <summary>Renders the tile with its margin into a pooled array, which the caller returns.</summary>
    private byte[] RenderPadded(int pageIndex, int rotation, TilePlacement tile, FormRenderState? forms, TileRenderMode mode, CancellationToken cancellationToken)
    {
        var padded = ArrayPool<byte>.Shared.Rent(tile.PaddedStride * tile.PaddedHeight);
        var handle = GCHandle.Alloc(padded, GCHandleType.Pinned);
        var rendered = false;
        try
        {
            RenderCore(handle.AddrOfPinnedObject(), pageIndex, rotation, tile, forms, mode, cancellationToken);
            rendered = true;
            return padded;
        }
        finally
        {
            handle.Free();
            if (!rendered)
            {
                ArrayPool<byte>.Shared.Return(padded);
            }
        }
    }

    /// <summary>
    /// Where a tile lies on the virtual page at its scale, with the margin it is rendered with. Glyphs whose origin lies left of
    /// or above the bitmap are positioned with a 1 px rounding difference (negative device coordinates), which breaks glyphs
    /// across tile seams. Rendering with an extra margin on the left and top keeps those origins inside the bitmap; it is cut
    /// off afterwards. Every device coordinate PDFium gets is an int; they are computed checked (decision 110), so a huge page
    /// fails this tile instead of handing PDFium an overflowed size (before: (int)Math.Round(…) turned 5,3·10⁹ into
    /// int.MinValue, the tile stayed empty).
    /// </summary>
    internal readonly record struct TilePlacement(int Left, int Top, int SizeX, int SizeY, int Margin, int MarginTop, int Width, int Height)
    {
        public bool HasMargin => Margin != 0 || MarginTop != 0;

        public int PaddedWidth => Width + Margin;

        public int PaddedHeight => Height + MarginTop;

        public int PaddedStride => PaddedWidth * 4;

        /// <summary>Bytes of the bitmap with its margin, plus one margin: from <see cref="Start"/> on there are then <see cref="Height"/> full rows.</summary>
        public long BufferBytes => ((long)PaddedStride * PaddedHeight) + (Math.Abs(Margin) * 4L);

        /// <summary>Where the tile itself begins in the bitmap.</summary>
        public int Start => (MarginTop * PaddedStride) + (Margin * 4);

        public static TilePlacement Of(SizeD pageSize, RectD sourceRect, int targetWidth, int targetHeight)
        {
            var scale = targetWidth / sourceRect.Width;
            var left = ToDevicePixels(sourceRect.X * scale);
            var top = ToDevicePixels(sourceRect.Y * scale);
            return new TilePlacement(left, top, ToDevicePixels(pageSize.Width * scale), ToDevicePixels(pageSize.Height * scale),
                Math.Min(RenderMargin, left), Math.Min(RenderMargin, top), targetWidth, targetHeight);
        }

        public void CopyWithoutMargin(byte[] padded, Span<byte> target, int stride)
        {
            for (var y = 0; y < Height; y++)
            {
                padded.AsSpan(Start + (y * PaddedStride), Width * 4).CopyTo(target[(y * stride)..]);
            }
        }
    }

    /// <summary>The native part: fills the padded bitmap at <paramref name="memory"/> under the PDFium lock.</summary>
    private void RenderCore(IntPtr memory, int pageIndex, int rotation, TilePlacement tile, FormRenderState? forms, TileRenderMode mode, CancellationToken cancellationToken)
    {
        var withAnnotations = mode != TileRenderMode.PrintWithoutAnnotations;
        var flags = (withAnnotations ? FpdfAnnot : 0) | FpdfNoNativeText | (mode == TileRenderMode.Display ? 0 : FpdfPrinting);

        lock (PdfiumLibrary.Sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            if (forms is not null)
            {
                ApplyFormValuesCore(forms.Values, forms.SourceId);
            }

            var page = GetPage(pageIndex);
            var bitmap = fpdfview.FPDFBitmapCreateEx(tile.PaddedWidth, tile.PaddedHeight, FpdfBitmapBgra, memory, tile.PaddedStride);
            if (bitmap is null || bitmap.__Instance == IntPtr.Zero)
            {
                throw new InvalidOperationException("PDFium could not create a bitmap.");
            }

            try
            {
                fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, tile.PaddedWidth, tile.PaddedHeight, 0xFFFFFFFF);

                // Render the whole page virtually at the tile's scale, shifted so that only the
                // tile's region lands in the bitmap. PDFium clips to the bitmap, so cost is per tile.
                var startX = tile.Margin - tile.Left;
                var startY = tile.MarginTop - tile.Top;
                fpdfview.FPDF_RenderPageBitmap(bitmap, page, startX, startY, tile.SizeX, tile.SizeY, rotation / 90, flags);
                if (_form is not null && withAnnotations)
                {
                    // Widgets are not drawn by FPDF_RenderPageBitmap (decision 42).
                    fpdf_formfill.FPDF_SetFormFieldHighlightAlpha(_form, forms?.HighlightFields == true ? FieldHighlightAlpha : (byte)0);
                    fpdf_formfill.FPDF_FFLDraw(_form, bitmap, page, startX, startY, tile.SizeX, tile.SizeY, rotation / 90, flags);
                }
            }
            finally
            {
                fpdfview.FPDFBitmapDestroy(bitmap);
            }
        }
    }

    private static void ReturnToPool(byte[] array) => ArrayPool<byte>.Shared.Return(array);

    /// <summary>
    /// A device coordinate for PDFium (an int), rounded; beyond ±<see cref="MaxDevicePixels"/> (2³⁰, so sums and
    /// differences of two stay within int) or not a number it throws instead of overflowing (decision 110).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value does not fit.</exception>
    internal static int ToDevicePixels(double value)
    {
        var rounded = Math.Round(value);
        return Math.Abs(rounded) <= MaxDevicePixels
            ? (int)rounded
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The page is too large for this scale (device coordinate beyond 2^30).");
    }

    /// <inheritdoc cref="ISourceDocument.RenderTile"/>
    PixelBuffer ISourceDocument.RenderTile(int pageIndex, int rotation, RectD sourceRect, int targetWidth, int targetHeight, FormRenderState? forms, TileRenderMode mode, WorkPriority priority, CancellationToken cancellationToken) =>
        RenderTile(pageIndex, rotation, sourceRect, targetWidth, targetHeight, forms, mode, cancellationToken);

    /// <inheritdoc cref="ISourceDocument.GetRawPageText"/>
    RawPageText ISourceDocument.GetRawPageText(int pageIndex, int rotation, bool keepPageOpen, WorkPriority priority, CancellationToken cancellationToken) =>
        GetRawPageText(pageIndex, rotation, cancellationToken, keepPageOpen);

    /// <summary>Text of the page as displayed (rotation 0).</summary>
    public PageText GetPageText(int pageIndex, CancellationToken cancellationToken) => GetPageText(pageIndex, 0, cancellationToken);

    /// <summary>
    /// Text with boxes and angles in the display orientation after an additional clockwise <paramref name="rotation"/>.
    /// The native extraction holds the PDFium lock; the layout (<see cref="RawPageText.ToPageText"/>) runs after it is
    /// released (decision 69), so tile rendering is not blocked while the page is laid out.
    /// </summary>
    public PageText GetPageText(int pageIndex, int rotation, CancellationToken cancellationToken)
    {
        var raw = GetRawPageText(pageIndex, rotation, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return raw.ToPageText();
    }

    /// <summary>
    /// The characters of a page with box and metrics, without layout (decision 69); the only part of the text extraction
    /// that needs PDFium. Takes the PDFium lock for its duration. The characters come from one
    /// <c>FPDFText_GetText</c> call for the whole page (PDFium's line-end hyphen marker, U+FFFE there, is mapped to the
    /// U+0002 <c>FPDFText_GetUnicode</c> reports); if that call does not return exactly one UTF-16 unit per character
    /// (characters outside the BMP), they are read one by one as before.
    /// <para>
    /// With <paramref name="keepPageOpen"/> false (the search index walking all pages), a page that is not open for
    /// rendering is loaded only for this call and closed again, so the pages the view renders stay in the small page
    /// cache (<see cref="MaxOpenPages"/>). Such a temporary page is not seen by the form environment and does not take
    /// over the page's annotations; neither changes the extracted text.
    /// </para>
    /// <para>Misread section signs in the text layer of a scan are corrected (<see cref="SectionSignCorrector"/>).</para>
    /// </summary>
    public RawPageText GetRawPageText(int pageIndex, int rotation, CancellationToken cancellationToken, bool keepPageOpen = true)
    {
        // Outside the lock: pure logic on the characters of a scan (decision 159).
        return SectionSignCorrector.Correct(ReadUncorrectedPageText(pageIndex, rotation, keepPageOpen, cancellationToken));
    }

    /// <summary><see cref="GetRawPageText(int, int, CancellationToken, bool)"/> without the correction of section signs (the PDF worker: the app corrects).</summary>
    internal RawPageText ReadUncorrectedPageText(int pageIndex, int rotation, bool keepPageOpen, CancellationToken cancellationToken)
    {
        lock (PdfiumLibrary.Sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            var temporary = !keepPageOpen && !IsPageOpen(pageIndex);
            var page = temporary ? LoadTemporaryPage(pageIndex) : GetPage(pageIndex);
            try
            {
                return ExtractRawText(page, pageIndex, rotation, cancellationToken);
            }
            finally
            {
                if (temporary)
                {
                    fpdfview.FPDF_ClosePage(page);
                }
            }
        }
    }

    private bool IsPageOpen(int pageIndex)
    {
        foreach (var (index, _) in _openPages)
        {
            if (index == pageIndex)
            {
                return true;
            }
        }

        return false;
    }

    private FpdfPageT LoadTemporaryPage(int pageIndex)
    {
        var page = fpdfview.FPDF_LoadPage(_document, pageIndex);
        if (page is null || page.__Instance == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Seite {pageIndex + 1} kann nicht geladen werden.");
        }

        return page;
    }

    /// <summary>The native part of <see cref="GetRawPageText"/>. Caller holds the PDFium lock.</summary>
    private RawPageText ExtractRawText(FpdfPageT page, int pageIndex, int rotation, CancellationToken cancellationToken)
    {
        var displaySize = GetPageSize(pageIndex, rotation);
        var matrix = GetPageToDisplayMatrix(page, displaySize, rotation / 90);
        var textPage = fpdf_text.FPDFTextLoadPage(page);
        if (textPage is null || textPage.__Instance == IntPtr.Zero)
        {
            return RawPageText.Empty(pageIndex);
        }

        try
        {
            var count = fpdf_text.FPDFTextCountChars(textPage);
            if (count <= 0)
            {
                return RawPageText.Empty(pageIndex);
            }

            var codes = ReadCharacters(textPage, count);
            var pageSize = displaySize;
            var visibleArea = new RectD(0, 0, pageSize.Width, pageSize.Height);
            var pageRotation = (_rotations[pageIndex] ??= fpdf_edit.FPDFPageGetRotation(page) * 90) + rotation;
            var chars = new char[count];
            var boxes = new CharBox[count];
            var metrics = new CharMetrics[count];
            var kept = 0;
            var lastPositionedVisible = true;
            using var rect = new FS_RECTF_();
            for (var i = 0; i < count; i++)
            {
                if ((i & 255) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var c = codes[i];

                // Generated characters (spaces and line breaks PDFium inserts) have no real geometry.
                // They belong to the preceding character and are dropped together with hidden text.
                if (fpdf_text.FPDFTextIsGenerated(textPage, i) == 1 || c is '\r' or '\n')
                {
                    if (lastPositionedVisible)
                    {
                        chars[kept] = c;
                        boxes[kept] = CharBox.None;
                        metrics[kept] = CharMetrics.Generated;
                        kept++;
                    }

                    continue;
                }

                var box = GetDisplayBox(textPage, i, rect, matrix);

                // PDFium also extracts text outside the CropBox. It is invisible, so it must not be
                // selectable or copied.
                if (box.HasBox && !box.ToRect().Inflate(0.01, 0.01).IntersectsWith(visibleArea))
                {
                    lastPositionedVisible = false;
                    continue;
                }

                lastPositionedVisible = true;
                chars[kept] = c;
                boxes[kept] = box;
                metrics[kept] = GetMetrics(textPage, i, pageRotation);
                kept++;
            }

            return new RawPageText(pageIndex, new string(chars, 0, kept), boxes[..kept], metrics[..kept], IsScanWithTextLayer(page));
        }
        finally
        {
            fpdf_text.FPDFTextClosePage(textPage);
        }
    }

    /// <summary>
    /// The characters of a text page as <c>FPDFText_GetUnicode</c> reports them (0 and characters outside the BMP as
    /// U+FFFD), read with one call where possible. Caller holds the PDFium lock.
    /// </summary>
    private static char[] ReadCharacters(FpdfTextpageT textPage, int count)
    {
        var buffer = new ushort[count + 1];
        var written = fpdf_text.FPDFTextGetText(textPage, 0, count, ref buffer[0]);
        var codes = new char[count];
        if (written - 1 == count)
        {
            var ok = true;
            for (var i = 0; i < count && ok; i++)
            {
                var unit = buffer[i];
                ok = !char.IsSurrogate((char)unit);
                codes[i] = unit switch
                {
                    0 => '\uFFFD',
                    0xFFFE => '\u0002', // the line-end hyphen marker
                    _ => (char)unit,
                };
            }

            if (ok)
            {
                return codes;
            }
        }

        for (var i = 0; i < count; i++)
        {
            var code = fpdf_text.FPDFTextGetUnicode(textPage, i);
            codes[i] = code is 0 or > 0xFFFF ? '\uFFFD' : (char)code;
        }

        return codes;
    }

    public void Dispose()
    {
        lock (PdfiumLibrary.Sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var (_, page) in _openPages)
            {
                ClosePageHandle(page);
            }

            _openPages.Clear();
            if (_form is not null)
            {
                fpdf_formfill.FPDFDOC_ExitFormFillEnvironment(_form);
            }

            fpdfview.FPDF_CloseDocument(_document);
            Interlocked.Decrement(ref _nativeCount);
            if (_releaseBuffer is not null)
            {
                _releaseBuffer();
            }
            else
            {
                unsafe
                {
                    NativeMemory.Free((void*)_fileBuffer); // the one copy of the file (decision 110)
                }
            }

            _formInfo?.Dispose();
            Interlocked.Decrement(ref _liveCount); // after the handles and the buffer are gone

        }
    }

    /// <summary>
    /// Closes the pages kept open for rendering (up to <see cref="MaxOpenPages"/>); they are opened again on demand.
    /// The document's tab was left: its parsed pages (content streams, images) need not stay in memory meanwhile.
    /// Takes the PDFium lock: call off the UI thread.
    /// </summary>
    public void ReleaseOpenPages()
    {
        lock (PdfiumLibrary.Sync)
        {
            if (_disposed)
            {
                return;
            }

            foreach (var (_, page) in _openPages)
            {
                ClosePageHandle(page);
            }

            _openPages.Clear();
        }
    }

    /// <summary>Closes a page of the LRU; the form environment lets go of its page view first.</summary>
    private void ClosePageHandle(FpdfPageT page)
    {
        if (_form is not null)
        {
            fpdf_formfill.FORM_OnBeforeClosePage(page, _form);
        }

        fpdfview.FPDF_ClosePage(page);
    }

    /// <summary>
    /// True for a scanned page with an OCR text layer: (nearly) all text objects use the invisible render mode and an
    /// image covers at least half of the page. Walks the page objects (including form XObjects) once; cheap compared
    /// to the text extraction. Caller holds <see cref="PdfiumLibrary.Sync"/>.
    /// </summary>
    private static bool IsScanWithTextLayer(FpdfPageT page)
    {
        var pageArea = (double)fpdfview.FPDF_GetPageWidthF(page) * fpdfview.FPDF_GetPageHeightF(page);
        int textObjects = 0, invisible = 0;
        var largeImage = false;

        void Visit(Func<int, FpdfPageobjectT> get, int count, int depth)
        {
            for (var i = 0; i < count; i++)
            {
                var obj = get(i);
                if (obj is null || obj.__Instance == IntPtr.Zero)
                {
                    continue;
                }

                switch (fpdf_edit.FPDFPageObjGetType(obj))
                {
                    case FpdfPageObjText:
                        textObjects++;
                        if (fpdf_edit.FPDFTextObjGetTextRenderMode(obj) == FPDF_TEXT_RENDERMODE.FPDF_TEXTRENDERMODE_INVISIBLE)
                        {
                            invisible++;
                        }

                        break;
                    case FpdfPageObjImage:
                        float l = 0, b = 0, r = 0, t = 0;
                        if (fpdf_edit.FPDFPageObjGetBounds(obj, ref l, ref b, ref r, ref t) != 0 && (double)(r - l) * (t - b) >= 0.5 * pageArea)
                        {
                            largeImage = true;
                        }

                        break;
                    case FpdfPageObjForm when depth < 4:
                        Visit(k => fpdf_edit.FPDFFormObjGetObject(obj, (uint)k), fpdf_edit.FPDFFormObjCountObjects(obj), depth + 1);
                        break;
                }
            }
        }

        Visit(i => fpdf_edit.FPDFPageGetObject(page, i), fpdf_edit.FPDFPageCountObjects(page), 0);
        return largeImage && textObjects > 0 && invisible >= 0.9 * textObjects;
    }

    /// <summary>
    /// Angle and font size of a character. FPDFText_GetCharAngle measures clockwise in page space
    /// (a baseline rotated 45° counter-clockwise in PDF user space reports 315°), which is the display sense
    /// (Y down); the page rotation (/Rotate, clockwise) is added to get the angle on the displayed page.
    /// </summary>
    private static CharMetrics GetMetrics(FpdfTextpageT textPage, int index, int pageRotation)
    {
        var radians = fpdf_text.FPDFTextGetCharAngle(textPage, index);
        var angle = radians < 0 ? float.NaN : CharMetrics.NormalizeAngle((radians * 180 / Math.PI) + pageRotation);
        var fontSize = fpdf_text.FPDFTextGetFontSize(textPage, index);
        return new CharMetrics(angle, fontSize > 0 ? (float)fontSize : 0, false);
    }

    /// <summary>
    /// Character box in display points. Loose boxes use font ascent/descent: uniform line height, which is
    /// what selection highlights and line detection need. Falls back to the tight glyph box.
    /// </summary>
    private static CharBox GetDisplayBox(FpdfTextpageT textPage, int index, FS_RECTF_ rect, Affine matrix)
    {
        double l, t, r, b;
        if (fpdf_text.FPDFTextGetLooseCharBox(textPage, index, rect) != 0)
        {
            (l, t, r, b) = (rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
        else
        {
            double left = 0, right = 0, bottom = 0, top = 0;
            if (fpdf_text.FPDFTextGetCharBox(textPage, index, ref left, ref right, ref bottom, ref top) == 0)
            {
                return CharBox.None;
            }

            (l, t, r, b) = (left, top, right, bottom);
        }

        var display = matrix.TransformRect(l, t, r, b);
        return display.Width > 0 || display.Height > 0 ? CharBox.FromRect(display) : CharBox.None;
    }

    /// <summary>
    /// Coordinate transformation, PDF user space -> display points (origin top-left, Y down, /Rotate and
    /// CropBox applied). PDFium only offers FPDF_PageToDevice with integer output, so the affine matrix is
    /// derived from three probe points at 64x scale; the result is exact to ~0.01 pt and consistent with
    /// FPDF_RenderPageBitmap, which uses the same display matrix. Pages so large that 64x would leave the int range
    /// (from 1,7·10⁷ pt; only files opened without the limits) are probed at a smaller scale (decision 110): less
    /// precise, but no overflow (before: int.MinValue as page size, wrong character positions).
    /// </summary>
    internal static Affine GetPageToDisplayMatrix(FpdfPageT page, SizeD displaySize, int quarterTurns)
    {
        var probe = Math.Min(MatrixProbeScale, MaxDevicePixels / Math.Max(1, Math.Max(displaySize.Width, displaySize.Height)));
        var sx = ToDevicePixels(displaySize.Width * probe);
        var sy = ToDevicePixels(displaySize.Height * probe);
        (double X, double Y) Probe(double px, double py)
        {
            int dx = 0, dy = 0;
            fpdfview.FPDF_PageToDevice(page, 0, 0, sx, sy, quarterTurns, px, py, ref dx, ref dy);
            return (dx / probe, dy / probe);
        }

        const double d = 1000;
        var o = Probe(0, 0);
        var ex = Probe(d, 0);
        var ey = Probe(0, d);
        return new Affine((ex.X - o.X) / d, (ex.Y - o.Y) / d, (ey.X - o.X) / d, (ey.Y - o.Y) / d, o.X, o.Y);
    }

    private FpdfPageT GetPage(int index)
    {
        for (var node = _openPages.First; node is not null; node = node.Next)
        {
            if (node.Value.Index == index)
            {
                _openPages.Remove(node);
                _openPages.AddFirst(node);
                return node.Value.Page;
            }
        }

        var page = fpdfview.FPDF_LoadPage(_document, index);
        if (page is null || page.__Instance == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Seite {index + 1} kann nicht geladen werden.");
        }

        _openPages.AddFirst((index, page));
        ImportAnnotations(index, page);

        // After the import (which removes annotations): the page view of the form environment lists the page's widgets.
        if (_form is not null)
        {
            fpdf_formfill.FORM_OnAfterLoadPage(page, _form);
        }

        if (_openPages.Count > MaxOpenPages)
        {
            ClosePageHandle(_openPages.Last!.Value.Page);
            _openPages.RemoveLast();
        }

        return page;
    }

    // ---------------------------------------------------------------- outline (L5)

    /// <summary>
    /// The bookmarks of the file as a tree (L5), read once under the PDFium lock with the limits of
    /// <see cref="Core.Links.OutlineBuilder"/>. Worker threads only.
    /// </summary>
    public Core.Links.DocumentOutline ReadOutline(int sourceId, CancellationToken cancellationToken)
    {
        lock (PdfiumLibrary.Sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            return Core.Links.OutlineBuilder.Build(sourceId, new PdfiumOutline(_document), cancellationToken);
        }
    }

    // ---------------------------------------------------------------- security (L4)

    /// <summary>
    /// Revision of the standard security handler (2–4: RC4/AES-128, 5–6: AES-256), or -1 for an unencrypted file.
    /// </summary>
    public int SecurityRevision { get; private set; } = -1;

    /// <summary>The file is encrypted (it was opened with a password or with the empty user password).</summary>
    public bool IsEncrypted => SecurityRevision >= 0;

    /// <summary>
    /// The document was unlocked with owner rights: by the owner password, or it has no permissions restricted at all
    /// (PDFium then reports all permissions for both). Removing the protection without this needs the owner password.
    /// </summary>
    public bool HasOwnerRights { get; private set; } = true;

    /// <summary>
    /// Opened with a non-empty password that can protect a copy of the document again (decision 114): one that is longer
    /// than 127 bytes opened the file (readers cut it, decision 131) but is never used to encrypt, see
    /// <see cref="OpenPasswordTooLong"/>.
    /// </summary>
    public bool HasOpenPassword => !string.IsNullOrEmpty(_password) && !OpenPasswordTooLong;

    /// <summary>Opened with a password longer than 127 bytes: saving protected asks for a new one (decision 131).</summary>
    public bool OpenPasswordTooLong => Core.Security.PasswordRules.Check(_password) == Core.Security.PasswordProblem.TooLong;

    /// <summary>
    /// The password the document was opened with, to encrypt what is saved from it again (decision 114). Only in memory,
    /// as long as the document: never log, store or show it.
    /// </summary>
    internal string? OpenPassword => _password;

    string? ISourceDocument.OpenPassword => _password;

    /// <summary>Reads the security state; caller holds the PDFium lock.</summary>
    private void ReadSecurity()
    {
        SecurityRevision = fpdfview.FPDF_GetSecurityHandlerRevision(_document);
        HasOwnerRights = !IsEncrypted || AllPermissions(fpdfview.FPDF_GetDocPermissions(_document));
    }

    /// <summary>
    /// Every permission bit set. PDFium reports this after unlocking with the owner password (measured: /P with all
    /// permission bits, e.g. 0xFFFFFFFC, not the documented 0xFFFFFFFF; it tries the owner password first). A file that
    /// grants the user everything anyway looks the same. PDFiumCore returns C's 32-bit unsigned long as ulong.
    /// </summary>
    private static bool AllPermissions(ulong permissions) => ((uint)permissions | 3u) == 0xFFFFFFFF;

    /// <summary>
    /// True if <paramref name="ownerPassword"/> opens the same file with owner rights. Opens a second, temporary PDFium
    /// document on the file data (the password is neither stored nor logged). Any thread; takes the PDFium lock.
    /// </summary>
    public bool VerifyOwnerPassword(string ownerPassword)
    {
        ArgumentNullException.ThrowIfNull(ownerPassword);
        if (ownerPassword.Length == 0)
        {
            return !IsEncrypted || HasOwnerRights;
        }

        var forms = Core.Security.PasswordRules.OpenEncodings(ownerPassword);
        try
        {
            return VerifyOwnerPassword(forms);
        }
        finally
        {
            PdfiumPasswords.Clear(forms);
        }
    }

    /// <summary>Like <see cref="VerifyOwnerPassword(string)"/> with the byte forms of the password; the caller overwrites them.</summary>
    internal bool VerifyOwnerPassword(IReadOnlyList<byte[]> passwordForms)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            var copy = PdfiumPasswords.LoadMemDocument(_fileBuffer, _fileLength, passwordForms);
            if (copy is null || copy.__Instance == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                return AllPermissions(fpdfview.FPDF_GetDocPermissions(copy));
            }
            finally
            {
                fpdfview.FPDF_CloseDocument(copy);
            }
        }
    }

    // ---------------------------------------------------------------- links (J4.1)

    /// <summary>
    /// The links of a page in page coordinates (rotation 0: the page's own /Rotate and CropBox applied), see
    /// <see cref="PdfiumLinks"/>. Loads the page through the page cache, under the PDFium lock. Worker threads only.
    /// </summary>
    public IReadOnlyList<Core.Links.PageLink> GetPageLinks(int pageIndex, CancellationToken cancellationToken)
    {
        lock (PdfiumLibrary.Sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            var page = GetPage(pageIndex);
            var size = _pageSizes[pageIndex];
            return PdfiumLinks.Read(_document, page, GetPageToDisplayMatrix(page, size, 0), new RectD(0, 0, size.Width, size.Height), cancellationToken);
        }
    }

    /// <summary>
    /// Converts the target of an internal link (PDF user space of the target page) into page coordinates of that page;
    /// null if the page does not exist. Loads the target page under the PDFium lock. Worker threads only.
    /// </summary>
    public Core.Links.LinkJump? ResolveDestination(Core.Links.LinkDestination destination, CancellationToken cancellationToken)
    {
        if (destination.PageIndex < 0 || destination.PageIndex >= PageCount)
        {
            return null;
        }

        if (destination.UserX is null && destination.UserY is null)
        {
            return new Core.Links.LinkJump(destination.PageIndex, null, null);
        }

        lock (PdfiumLibrary.Sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ThrowIfDisposed();
            var page = GetPage(destination.PageIndex);
            var size = _pageSizes[destination.PageIndex];
            var matrix = GetPageToDisplayMatrix(page, size, 0);

            // A missing coordinate keeps the current position; the other one is taken from the page's lower left corner,
            // which only matters for rotated pages, where user x and y swap roles.
            var bottomLeft = matrix.Invert().Transform(0, size.Height);
            var (x, y) = matrix.Transform(destination.UserX ?? bottomLeft.X, destination.UserY ?? bottomLeft.Y);
            var hasLeft = destination.UserX is not null;
            var hasTop = destination.UserY is not null;
            if (Math.Abs(matrix.B) > Math.Abs(matrix.A))
            {
                // /Rotate 90 or 270: user x runs vertically on the page, user y horizontally.
                (hasLeft, hasTop) = (destination.UserY is not null, destination.UserX is not null);
            }

            return new Core.Links.LinkJump(
                destination.PageIndex,
                hasLeft ? Math.Clamp(x, 0, size.Width) : null,
                hasTop ? Math.Clamp(y, 0, size.Height) : null);
        }
    }

    // ---------------------------------------------------------------- forms

    /// <summary>
    /// Reads the form fields of all pages (in the background after opening), one page per lock, so rendering continues
    /// in between. Pages are loaded through the page cache: the form environment needs its page view for some values
    /// (export values of checkboxes and radio buttons), and the page's annotations are taken over on the way. Returns an
    /// empty model for documents without a form.
    /// </summary>
    public FormModel ReadFormModel(int sourceId, CancellationToken cancellationToken)
    {
        if (_form is null)
        {
            return FormModel.Empty(sourceId, FormKind);
        }

        var widgets = new List<FormWidgetData>();
        for (var i = 0; i < PageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            widgets.AddRange(ReadFormWidgets(i));
        }

        Volatile.Write(ref _widgets, widgets);
        var model = FormModelBuilder.Build(sourceId, FormKind, widgets);
        UseFormModel(model);
        return model;
    }

    /// <summary>The form widgets of one page (empty without a form); takes the PDFium lock.</summary>
    internal IReadOnlyList<FormWidgetData> ReadFormWidgets(int pageIndex)
    {
        var widgets = new List<FormWidgetData>();
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            if (_form is not null)
            {
                var page = GetPage(pageIndex);
                PdfiumForms.ReadPage(_form, page, pageIndex, GetPageToDisplayMatrix(page, _pageSizes[pageIndex], 0), widgets);
            }
        }

        return widgets;
    }

    /// <summary>Takes a form model read elsewhere (the PDF worker, decision 167): needed before form values can be applied.</summary>
    internal void UseFormModel(FormModel model) => Volatile.Write(ref _formModel, model);

    /// <summary>The model read by <see cref="ReadFormModel"/>, or null while it is not read yet.</summary>
    public FormModel? FormModel => Volatile.Read(ref _formModel);

    private FormModel? _formModel;

    /// <summary>Values the PDFium document holds now, for the fields that were changed since opening.</summary>
    private readonly Dictionary<string, FormValue> _appliedValues = new(StringComparer.Ordinal);
    private FormFieldValueStore? _lastAppliedStore;
    private int _lastAppliedSource;

    /// <summary>
    /// Makes the document hold the given form values (the store snapshot of a render request or of saving): fields
    /// whose value differs from what PDFium holds now are set through the form environment, which regenerates their
    /// appearance. Undo works the same way (the old snapshot is applied). Cheap when nothing changed. Any thread.
    /// </summary>
    public void ApplyFormValues(FormFieldValueStore values, int sourceId)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            ApplyFormValuesCore(values, sourceId);
        }
    }

    /// <summary>Caller holds the PDFium lock.</summary>
    private void ApplyFormValuesCore(FormFieldValueStore values, int sourceId)
    {
        if (_form is null || _formModel is not { IsEditable: true } model || (ReferenceEquals(values, _lastAppliedStore) && sourceId == _lastAppliedSource))
        {
            return;
        }

        var names = values.EditedOf(sourceId).Select(e => e.Name).Union(_appliedValues.Keys, StringComparer.Ordinal).ToList();
        foreach (var name in names)
        {
            if (model.Find(name) is not { IsEditable: true } field)
            {
                continue;
            }

            var wanted = values.ValueOf(sourceId, field);
            var current = _appliedValues.TryGetValue(name, out var applied) ? applied : field.FileValue;
            if (!wanted.Equals(current))
            {
                PdfiumForms.SetValue(_form, GetPage, field, wanted);
                _appliedValues[name] = wanted;
            }
        }

        _lastAppliedStore = values;
        _lastAppliedSource = sourceId;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    // ---------------------------------------------------------------- annotations

    /// <summary>
    /// Raised (on the thread that loaded the page, while holding <see cref="PdfiumLibrary.Sync"/>) when Highlight or
    /// Ink annotations of a page were read. Handlers must only post work elsewhere, never call back into PDFium.
    /// </summary>
    public event Action<int>? AnnotationsImported;

    /// <summary>
    /// Raised like <see cref="AnnotationsImported"/> for every page loaded for the first time, also without annotations (the PDF
    /// worker reports each page to the app, decision 167).
    /// </summary>
    internal event Action<int, PageAnnotations>? PageRead;

    /// <summary>
    /// Highlight and Ink annotations of the page as read from the file, or null if the page was not loaded yet. Reading
    /// happens once, when a page is first loaded (for rendering, text or <see cref="GetImportedAnnotations"/>): the
    /// annotations are then removed from this in-memory copy, so PDFium does not draw them and page import does not
    /// copy them. The viewer draws and writes them itself (<see cref="PdfiumAnnotations"/>). Any thread.
    /// </summary>
    public PageAnnotations? TryGetImportedAnnotations(int pageIndex) => Volatile.Read(ref _annotations[pageIndex]);

    /// <summary>Like <see cref="TryGetImportedAnnotations"/>, but loads the page if necessary (PDFium lock).</summary>
    public PageAnnotations GetImportedAnnotations(int pageIndex) => GetImportedAnnotations(pageIndex, keepPageOpen: true);

    public PageAnnotations ReadAnnotations(int pageIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return GetImportedAnnotations(pageIndex, keepPageOpen: false);
    }

    /// <param name="keepPageOpen">False: a page that is not open is closed again, so the pages of the view stay in the small page cache.</param>
    internal PageAnnotations GetImportedAnnotations(int pageIndex, bool keepPageOpen)
    {
        if (TryGetImportedAnnotations(pageIndex) is { } imported)
        {
            return imported;
        }

        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            if (keepPageOpen || IsPageOpen(pageIndex))
            {
                GetPage(pageIndex);
            }
            else
            {
                var page = LoadTemporaryPage(pageIndex);
                try
                {
                    ImportAnnotations(pageIndex, page);
                }
                finally
                {
                    fpdfview.FPDF_ClosePage(page);
                }
            }
        }

        return TryGetImportedAnnotations(pageIndex) ?? PageAnnotations.Empty;
    }

    /// <summary>
    /// Diagnostics and tests: subtype (PDFium FPDF_ANNOT_* value) and normal appearance stream of every annotation the
    /// page dictionary holds right now. Loads a separate page handle, so nothing is imported; after the page was
    /// imported, its Highlight and Ink annotations are no longer listed.
    /// </summary>
    public IReadOnlyList<(int Subtype, string Appearance)> InspectFileAnnotations(int pageIndex)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            var page = fpdfview.FPDF_LoadPage(_document, pageIndex);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                return Array.Empty<(int, string)>();
            }

            try
            {
                var result = new List<(int, string)>();
                var count = fpdf_annot.FPDFPageGetAnnotCount(page);
                for (var i = 0; i < count; i++)
                {
                    var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
                    int subtype;
                    try
                    {
                        subtype = fpdf_annot.FPDFAnnotGetSubtype(annot);
                    }
                    finally
                    {
                        fpdf_annot.FPDFPageCloseAnnot(annot);
                    }

                    result.Add((subtype, PdfiumAnnotations.GetAppearance(page, i)));
                }

                return result;
            }
            finally
            {
                fpdfview.FPDF_ClosePage(page);
            }
        }
    }

    /// <summary>Reads (and removes) the page's Highlight and Ink annotations once. Caller holds the PDFium lock.</summary>
    private void ImportAnnotations(int index, FpdfPageT page)
    {
        if (_annotations[index] is not null)
        {
            return;
        }

        List<Annotation> read;
        try
        {
            var rotation = _rotations[index] ??= fpdf_edit.FPDFPageGetRotation(page) * 90;
            read = PdfiumAnnotations.ReadAndRemove(page, GetPageToDisplayMatrix(page, _pageSizes[index], 0), rotation);
        }
        catch (InvalidOperationException ex)
        {
            AppLog.Warning(LogCategory.Exception, $"annotations of page {index + 1} could not be read: {ex.Message}");
            read = new List<Annotation>();
        }

        var taken = PageAnnotations.Create(read);
        Volatile.Write(ref _annotations[index], taken);
        PageRead?.Invoke(index, taken);
        if (read.Count > 0)
        {
            AppLog.Info(LogCategory.General, $"annotations: page {index + 1}: {read.Count} highlight/ink annotation(s) taken over from the file");
            AnnotationsImported?.Invoke(index);
        }
    }
}
