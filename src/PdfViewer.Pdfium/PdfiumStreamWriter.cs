using System.IO;
using System.Runtime.InteropServices;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>
/// Saves a PDFium document into a .NET stream through <c>FPDF_SaveAsCopy</c> and an <c>FPDF_FILEWRITE</c> callback.
/// The callback delegate is kept alive for the duration of the native call. Must be called under
/// <see cref="PdfiumLibrary.Sync"/>.
/// </summary>
internal static class PdfiumStreamWriter
{
    /// <summary>Writes a full, non-incremental copy of the document.</summary>
    public static void Save(FpdfDocumentT document, Stream target, CancellationToken cancellationToken = default) =>
        Save(document, target, removeSecurity: false, cancellationToken);

    /// <param name="removeSecurity">Writes without the encryption of the source (FPDF_REMOVE_SECURITY), like the other save paths.</param>
    public static void Save(FpdfDocumentT document, Stream target, bool removeSecurity, CancellationToken cancellationToken)
    {
        Exception? writeError = null;
        var buffer = new byte[64 * 1024];
        PDFiumCore.Delegates.Func_int___IntPtr___IntPtr_ulong writeBlock = (_, data, size) =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = 0UL;
                while (offset < size)
                {
                    var chunk = (int)Math.Min((ulong)buffer.Length, size - offset);
                    Marshal.Copy(data + (nint)offset, buffer, 0, chunk);
                    target.Write(buffer, 0, chunk);
                    offset += (ulong)chunk;
                }

                return 1;
            }
#pragma warning disable CA1031 // The exception is rethrown after the native call returns.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                writeError ??= ex;
                return 0; // tells PDFium to abort
            }
        };

        using var fileWrite = new FPDF_FILEWRITE_ { Version = 1, WriteBlock = writeBlock };
        var ok = fpdf_save.FPDF_SaveAsCopy(document, fileWrite, removeSecurity ? 3u : 0u) != 0;
        GC.KeepAlive(writeBlock);
        if (writeError is not null)
        {
            ExceptionDispatchInfoThrow(writeError);
        }

        if (!ok)
        {
            throw new PdfAssemblyException(Core.Sandbox.WorkerError.NotWritten, "PDFium konnte das Dokument nicht speichern.");
        }
    }

    private static void ExceptionDispatchInfoThrow(Exception ex) =>
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
}
