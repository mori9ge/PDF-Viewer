using System.Runtime.InteropServices;
using PDFiumCore;
using PdfViewer.Core.Archive;

namespace PdfViewer.Pdfium;

/// <summary>
/// What the conversion to PDF/A needs PDFium for (decision 190): the fonts it draws text with that is not embedded, and pictures of small
/// documents the conversion makes itself. In the worker, like the conversion.
/// </summary>
internal sealed class PdfiumArchiveHelper : IArchiveHelper
{
    private const int TextObject = 1; // FPDF_PAGEOBJ_TEXT
    private const int Bgra = 4;

    public unsafe byte[]? FindFont(byte[] document) => WithPage(document, page =>
    {
        for (var i = 0; i < fpdf_edit.FPDFPageCountObjects(page); i++)
        {
            var item = fpdf_edit.FPDFPageGetObject(page, i);
            if (fpdf_edit.FPDFPageObjGetType(item) != TextObject || fpdf_edit.FPDFTextObjGetFont(item) is not { } font || font.__Instance == IntPtr.Zero)
            {
                continue;
            }

            ulong length = 0;
            if (fpdf_edit.FPDFFontGetFontData(font, null, 0, ref length) == 0 || length is 0 or > int.MaxValue)
            {
                return null;
            }

            var data = new byte[length];
            fixed (byte* p = data)
            {
                return fpdf_edit.FPDFFontGetFontData(font, p, length, ref length) != 0 ? data : null;
            }
        }

        return null;
    });

    public byte[]? Draw(byte[] document, int width, int height) => WithPage(document, page => Draw(page, width, height, (_, _) => { }));

    /// <summary>The page on white paper, four bytes for each pixel. Caller holds the lock.</summary>
    internal static byte[] Draw(FpdfPageT page, int width, int height, Action<FpdfBitmapT, FpdfPageT> more)
    {
        var pixels = new byte[checked(width * height * 4)];
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var bitmap = fpdfview.FPDFBitmapCreateEx(width, height, Bgra, pinned.AddrOfPinnedObject(), width * 4);
            if (bitmap is null || bitmap.__Instance == IntPtr.Zero)
            {
                throw new PdfAssemblyException(Core.Sandbox.WorkerError.PagesNotCopied, "Seite konnte nicht gezeichnet werden.");
            }

            try
            {
                fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, width, height, 0xFFFFFFFF);
                fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, 0, 0x01 /* FPDF_ANNOT */);
                more(bitmap, page);
            }
            finally
            {
                fpdfview.FPDFBitmapDestroy(bitmap);
            }
        }
        finally
        {
            pinned.Free();
        }

        return pixels;
    }

    private static byte[]? WithPage(byte[] document, Func<FpdfPageT, byte[]?> use)
    {
        var pinned = GCHandle.Alloc(document, GCHandleType.Pinned);
        try
        {
            lock (PdfiumLibrary.Sync)
            {
                var opened = PdfiumPasswords.LoadMemDocument(pinned.AddrOfPinnedObject(), document.Length, Array.Empty<byte[]>());
                if (opened is null || opened.__Instance == IntPtr.Zero)
                {
                    return null;
                }

                try
                {
                    var page = fpdfview.FPDF_LoadPage(opened, 0);
                    if (page is null || page.__Instance == IntPtr.Zero)
                    {
                        return null;
                    }

                    try
                    {
                        return use(page);
                    }
                    finally
                    {
                        fpdfview.FPDF_ClosePage(page);
                    }
                }
                finally
                {
                    fpdfview.FPDF_CloseDocument(opened);
                }
            }
        }
        finally
        {
            pinned.Free();
        }
    }
}
