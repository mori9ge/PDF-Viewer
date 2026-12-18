using System.IO;
using System.Runtime.InteropServices;
using PdfViewer.Core;
using PdfViewer.Core.Rendering;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Creates new PDF documents with PDFium: pages, text objects (standard fonts) and images. Used to turn images into
/// one-page PDFs and to generate test documents. Coordinates are PDF user space: points, origin bottom-left.
/// All PDFium calls run under <see cref="PdfiumLibrary.Sync"/>; page and document handles are closed in Dispose.
/// </summary>
public sealed class PdfiumPdfBuilder : IDisposable
{
    private const int FpdfBitmapBgra = 4;

    private readonly FpdfDocumentT _document;
    private readonly List<FpdfPageT> _pages = new();
    private readonly Dictionary<string, FpdfFontT> _fonts = new(StringComparer.Ordinal);
    private bool _disposed;

    public PdfiumPdfBuilder()
    {
        PdfiumLibrary.EnsureInitialized();
        lock (PdfiumLibrary.Sync)
        {
            _document = fpdf_edit.FPDF_CreateNewDocument();
            if (_document is null || _document.__Instance == IntPtr.Zero)
            {
                throw new InvalidOperationException("PDFium konnte kein neues Dokument anlegen.");
            }
        }
    }

    public int PageCount => _pages.Count;

    /// <summary>Appends a page and returns its index.</summary>
    public int AddPage(double width, double height)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            var page = fpdf_edit.FPDFPageNew(_document, _pages.Count, width, height);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                throw new InvalidOperationException("PDFium konnte keine Seite anlegen.");
            }

            _pages.Add(page);
            return _pages.Count - 1;
        }
    }

    /// <summary>Sets /Rotate of a page (0, 90, 180, 270).</summary>
    public void SetRotation(int page, int degrees)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            fpdf_edit.FPDFPageSetRotation(_pages[page], ((degrees / 90) % 4 + 4) % 4);
        }
    }

    /// <summary>Adds a sticky note (/Subtype /Text) at a position in PDF user space (tests: other annotation types are kept).</summary>
    public void AddNoteAnnotation(int page, double x, double y, string contents)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            var annot = fpdf_annot.FPDFPageCreateAnnot(_pages[page], 1 /* FPDF_ANNOT_TEXT */);
            try
            {
                using var rect = new FS_RECTF_ { Left = (float)x, Bottom = (float)y, Right = (float)x + 20, Top = (float)y + 20 };
                fpdf_annot.FPDFAnnotSetRect(annot, rect);
                var text = (contents + "\0").Select(c => (ushort)c).ToArray();
                fpdf_annot.FPDFAnnotSetStringValue(annot, "Contents", ref text[0]);
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }
    }

    /// <summary>Sets /CropBox of a page in PDF user space (points, origin bottom-left).</summary>
    public void SetCropBox(int page, double left, double bottom, double right, double top)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            fpdf_transformpage.FPDFPageSetCropBox(_pages[page], (float)left, (float)bottom, (float)right, (float)top);
        }
    }

    /// <summary>
    /// Adds a text object. <paramref name="angle"/> rotates counter-clockwise around the baseline start (x, y).
    /// <paramref name="gray"/> 0 = black, 255 = white; <paramref name="alpha"/> 255 = opaque.
    /// </summary>
    public void AddText(int page, string text, double fontSize, double x, double y, double angle = 0, byte gray = 0, byte alpha = 255, string font = "Helvetica")
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            if (!_fonts.TryGetValue(font, out var handle))
            {
                handle = fpdf_edit.FPDFTextLoadStandardFont(_document, font);
                if (handle is null || handle.__Instance == IntPtr.Zero)
                {
                    throw new ArgumentException($"Unbekannte Standardschrift: {font}", nameof(font));
                }

                _fonts[font] = handle;
            }

            var obj = fpdf_edit.FPDFPageObjCreateTextObj(_document, handle, (float)fontSize);
            var utf16 = (text + "\0").Select(c => (ushort)c).ToArray();
            fpdf_edit.FPDFTextSetText(obj, ref utf16[0]);
            fpdf_edit.FPDFPageObjSetFillColor(obj, gray, gray, gray, alpha);
            var rad = angle * Math.PI / 180;
            fpdf_edit.FPDFPageObjTransform(obj, Math.Cos(rad), Math.Sin(rad), -Math.Sin(rad), Math.Cos(rad), x, y);
            fpdf_edit.FPDFPageInsertObject(_pages[page], obj);
        }
    }

    /// <summary>Adds an opaque BGRA bitmap scaled into <paramref name="target"/> (PDF user space). PDFium compresses it on save.</summary>
    public void AddImage(int page, PixelBuffer bgra, RectD target)
    {
        var handle = GCHandle.Alloc(bgra.Pixels, GCHandleType.Pinned);
        try
        {
            lock (PdfiumLibrary.Sync)
            {
                ThrowIfDisposed();
                var bitmap = fpdfview.FPDFBitmapCreateEx(bgra.Width, bgra.Height, FpdfBitmapBgra, handle.AddrOfPinnedObject(), bgra.Stride);
                if (bitmap is null || bitmap.__Instance == IntPtr.Zero)
                {
                    throw new InvalidOperationException("PDFium konnte die Bitmap nicht anlegen.");
                }

                try
                {
                    var obj = fpdf_edit.FPDFPageObjNewImageObj(_document);
                    if (fpdf_edit.FPDFImageObjSetBitmap(null, 0, obj, bitmap) == 0)
                    {
                        fpdf_edit.FPDFPageObjDestroy(obj);
                        throw new InvalidOperationException("PDFium konnte das Bild nicht Ã¼bernehmen.");
                    }

                    PlaceImage(page, obj, target);
                }
                finally
                {
                    fpdfview.FPDFBitmapDestroy(bitmap);
                }
            }
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>Embeds JPEG data unchanged (DCT pass-through, no re-encoding) scaled into <paramref name="target"/>.</summary>
    public unsafe void AddJpeg(int page, byte[] jpeg, RectD target)
    {
        var handle = GCHandle.Alloc(jpeg, GCHandleType.Pinned);
        PDFiumCore.Delegates.Func_int___IntPtr_ulong_bytePtr_ulong getBlock = (_, position, buffer, size) =>
        {
            if (position + size > (ulong)jpeg.Length)
            {
                return 0;
            }

            Marshal.Copy(jpeg, (int)position, (IntPtr)buffer, (int)size);
            return 1;
        };

        try
        {
            lock (PdfiumLibrary.Sync)
            {
                ThrowIfDisposed();
                using var access = new FPDF_FILEACCESS { MFileLen = (ulong)jpeg.Length, MGetBlock = getBlock, MParam = IntPtr.Zero };
                var obj = fpdf_edit.FPDFPageObjNewImageObj(_document);
                if (fpdf_edit.FPDFImageObjLoadJpegFileInline(null, 0, obj, access) == 0)
                {
                    fpdf_edit.FPDFPageObjDestroy(obj);
                    throw new InvalidDataException("Die JPEG-Daten konnten nicht eingebettet werden.");
                }

                PlaceImage(page, obj, target);
            }
        }
        finally
        {
            GC.KeepAlive(getBlock);
            handle.Free();
        }
    }

    /// <summary>Writes the document (all pages with generated content) to <paramref name="target"/>.</summary>
    public void Save(Stream target, CancellationToken cancellationToken = default)
    {
        lock (PdfiumLibrary.Sync)
        {
            ThrowIfDisposed();
            foreach (var page in _pages)
            {
                if (fpdf_edit.FPDFPageGenerateContent(page) == 0)
                {
                    throw new InvalidOperationException("PDFium konnte den Seiteninhalt nicht erzeugen.");
                }
            }

            PdfiumStreamWriter.Save(_document, target, cancellationToken);
        }
    }

    /// <summary>Convenience: saves into a byte array.</summary>
    public byte[] ToArray()
    {
        using var ms = new MemoryStream();
        Save(ms);
        return ms.ToArray();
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
            foreach (var page in _pages)
            {
                fpdfview.FPDF_ClosePage(page);
            }

            _pages.Clear();
            fpdfview.FPDF_CloseDocument(_document);
        }
    }

    private void PlaceImage(int page, FpdfPageobjectT obj, RectD target)
    {
        // An image object is a unit square; the matrix scales and positions it.
        fpdf_edit.FPDFImageObjSetMatrix(obj, target.Width, 0, 0, target.Height, target.X, target.Y);
        fpdf_edit.FPDFPageInsertObject(_pages[page], obj);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
