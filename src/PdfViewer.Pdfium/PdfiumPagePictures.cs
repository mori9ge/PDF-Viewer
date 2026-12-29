using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PDFiumCore;
using PdfViewer.Core;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.Pdfium;

/// <summary>Draws the pages of a finished file into a PDF/A of pictures (decision 191). In the worker.</summary>
internal static class PdfiumPagePictures
{
    /// <exception cref="PdfAssemblyException">PDFium could not draw a page.</exception>
    public static void Write(byte[] document, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var archive = new PageImageArchive();
        var pinned = GCHandle.Alloc(document, GCHandleType.Pinned);
        try
        {
            FpdfDocumentT? opened;
            int pages;
            lock (PdfiumLibrary.Sync)
            {
                opened = PdfiumPasswords.LoadMemDocument(pinned.AddrOfPinnedObject(), document.Length, Array.Empty<byte[]>());
                if (opened is null || opened.__Instance == IntPtr.Zero)
                {
                    throw new PdfAssemblyException(WorkerError.SourceUnreadable, "Das Dokument konnte nicht gezeichnet werden.");
                }

                pages = fpdfview.FPDF_GetPageCount(opened);
            }

            try
            {
                for (var i = 0; i < pages; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var (size, width, height, pixels) = Draw(opened, i);
                    archive.Add(size, pixels, width, height);
                    progress?.Report((i + 1.0) / pages);
                }
            }
            finally
            {
                lock (PdfiumLibrary.Sync)
                {
                    fpdfview.FPDF_CloseDocument(opened);
                }
            }
        }
        finally
        {
            pinned.Free();
        }

        archive.Write(target, document, DateTimeOffset.UtcNow, RandomNumberGenerator.GetBytes(16), cancellationToken);
    }

    private static (SizeD Size, int Width, int Height, byte[] Pixels) Draw(FpdfDocumentT document, int index)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = fpdfview.FPDF_LoadPage(document, index);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                throw new PdfAssemblyException(WorkerError.PageUnreadable, $"Seite {index + 1} konnte nicht geladen werden.");
            }

            try
            {
                var size = new SizeD(fpdfview.FPDF_GetPageWidthF(page), fpdfview.FPDF_GetPageHeightF(page));
                var (width, height) = PageImageArchive.PixelsFor(size);
                return (size, width, height, PdfiumArchiveHelper.Draw(page, width, height, (_, _) => { }));
            }
            finally
            {
                fpdfview.FPDF_ClosePage(page);
            }
        }
    }
}
