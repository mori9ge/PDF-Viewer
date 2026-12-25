using System.IO;
using PdfViewer.Core.Limits;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>The outcome of opening a file in the sandbox: the document or why it could not be opened (created, not thrown; decision 96).</summary>
public sealed record SandboxOpenResult(SandboxedDocument? Document, PdfOpenException? Error)
{
    /// <summary>The document, or the error thrown.</summary>
    /// <exception cref="PdfOpenException">Opening failed.</exception>
    public SandboxedDocument GetDocument() => Document ?? throw Error ?? new PdfOpenException(PdfOpenError.Unknown, "Das Dokument konnte nicht geöffnet werden.");
}

/// <summary>Opening a file in the sandbox.</summary>
public sealed partial class SandboxedDocument
{
    /// <summary>Opens a file; see <see cref="TryOpen(string, string?, ResourceConsent?)"/>.</summary>
    /// <exception cref="PdfOpenException">Opening failed.</exception>
    public static SandboxedDocument Open(string path, string? password = null, ResourceConsent? consent = null) => TryOpen(path, password, consent).GetDocument();

    /// <summary>
    /// Opens a file. Errors and limits are those of <see cref="PdfiumDocument.TryOpen(string, string?, ResourceConsent?)"/>
    /// (decisions 96, 110): file size before reading, page count before the page sizes are read, page sizes before the document is
    /// used; a question goes to <paramref name="consent"/>. The worker starts while the file is being read. If it cannot start,
    /// that is the error (<see cref="PdfOpenError.SandboxUnavailable"/>); the file is never parsed in this process instead.
    /// Worker threads only.
    /// </summary>
    public static SandboxOpenResult TryOpen(string path, string? password = null, ResourceConsent? consent = null)
    {
        SharedMemory? file = null;
        Task<WorkerConnection>? starting = null;
        var handedOver = false;
        try
        {
            // Shared for reading, writing and deleting: the file is not locked, also not while the user is asked about it.
            using (var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.SequentialScan))
            {
                var length = RandomAccess.GetLength(handle);
                if (Refuse(consent, ResourceLimits.CheckFileSize(length)) is { } refused)
                {
                    return refused;
                }

                if (length == 0)
                {
                    return Failed(PdfOpenError.InvalidFormat, "Die Datei ist leer.");
                }

                file = SharedMemory.Create(length);
                starting = Task.Run(WorkerPool.Take);
                Read(handle, file);
            }

            handedOver = true;
            return Open(file, password, consent, starting);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Failed(PdfOpenError.Unreadable, $"Die Datei kann nicht gelesen werden: {ex.Message}", ex);
        }
        catch (OutOfMemoryException ex)
        {
            return Failed(PdfOpenError.TooLarge, "Für die Datei ist nicht genug Arbeitsspeicher frei.", ex);
        }
        finally
        {
            if (!handedOver)
            {
                file?.Dispose();
                if (starting is not null)
                {
                    Abandon(starting);
                }
            }
        }
    }

    /// <summary>Opens a document from memory (the data is copied).</summary>
    public static SandboxOpenResult TryOpen(ReadOnlySpan<byte> data, string? password = null, ResourceConsent? consent = null)
    {
        if (data.IsEmpty)
        {
            return Failed(PdfOpenError.InvalidFormat, "Die Datei ist leer.");
        }

        var file = SharedMemory.Create(data.Length);
        unsafe
        {
            data.CopyTo(new Span<byte>((void*)file.Address, data.Length));
        }

        return Open(file, password, consent, Task.Run(WorkerPool.Take));
    }

    /// <summary>
    /// Opens a file this app has just written, before it takes the place of another one (decision 171): a worker of its own must
    /// read it with exactly <paramref name="expectedPages"/> pages, and with a <paramref name="password"/> it must be encrypted and
    /// refuse to open without one. No limits: the user has already accepted the sources. Worker threads only.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file is not what was to be written.</exception>
    public static SandboxedDocument OpenWritten(string path, string? password, int expectedPages)
    {
        var isProtected = !string.IsNullOrEmpty(password);
        if (isProtected)
        {
            var open = TryOpen(path);
            open.Document?.Dispose();
            if (open.Error?.Error != PdfOpenError.PasswordRequired)
            {
                throw new InvalidOperationException(open.Document is not null
                    ? "Prüfung fehlgeschlagen: Die verschlüsselte Datei ließ sich ohne Passwort öffnen."
                    : $"Prüfung fehlgeschlagen: {open.Error?.Message}");
            }
        }

        var written = TryOpen(path, password);
        if (written.Document is not { } document)
        {
            throw new InvalidOperationException($"Prüfung fehlgeschlagen: Die geschriebene Datei ließ sich nicht öffnen ({written.Error?.Message}).");
        }

        if (document.PageCount == expectedPages && document.IsEncrypted == isProtected)
        {
            return document;
        }

        document.Dispose();
        throw new InvalidOperationException("Prüfung fehlgeschlagen: Die geschriebene Datei enthält nicht dieselben Seiten.");
    }

    /// <summary>Takes over the file and the worker: both end here if the document cannot be opened.</summary>
    private static SandboxOpenResult Open(SharedMemory file, string? password, ResourceConsent? consent, Task<WorkerConnection> starting)
    {
        WorkerConnection? connection = null;
        var keep = false;
        try
        {
            connection = starting.GetAwaiter().GetResult();
            var (info, error) = SendOpen(connection, file, password);
            if (info is null)
            {
                return new SandboxOpenResult(null, PdfOpenException.FromPdfiumError((ulong)error, passwordGiven: !string.IsNullOrEmpty(password)));
            }

            if (Refuse(consent, ResourceLimits.CheckPageCount(info.PageCount)) is { } tooMany)
            {
                return tooMany;
            }

            var sizes = connection.Request(new PageSizesRequest(), p => WorkerResponse.ReadPageSizes(p, info.PageCount), CancellationToken.None);
            if (consent is not null && Refuse(consent, ResourceLimits.CheckPageSizes(sizes)) is { } tooLarge)
            {
                return tooLarge;
            }

            var document = new SandboxedDocument(file, password, info, sizes, connection);
            keep = true;
            return new SandboxOpenResult(document, null);
        }
        catch (SandboxStartException ex)
        {
            LogStartFailure(ex);
            return Failed(PdfOpenError.SandboxUnavailable, ex.Message, ex);
        }
        catch (WorkerLostException ex)
        {
            // The file ends the worker while it is opened: another attempt would end the same way.
            return Failed(PdfOpenError.WorkerFailed, WorkerFailureText.OpenFailed(ex.Failure), ex);
        }
        catch (WorkerRequestException ex)
        {
            return Failed(PdfOpenError.Unknown, "Das Dokument konnte nicht geöffnet werden.", ex);
        }
        finally
        {
            if (!keep)
            {
                connection?.Dispose();
                file.Dispose();
            }
        }
    }

    /// <summary>Hands the file and the password to a worker. The password's byte forms are overwritten right after sending (decision 166).</summary>
    private static (OpenedDocument? Document, int Error) SendOpen(WorkerConnection connection, SharedMemory file, string? password)
    {
        long handle;
        try
        {
            handle = file.GrantTo(connection.Process.Handle, writable: false);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ObjectDisposedException)
        {
            throw new WorkerLostException(WorkerFailure.Crashed); // the process ended meanwhile
        }

        var forms = string.IsNullOrEmpty(password) ? Array.Empty<byte[]>() : PasswordRules.OpenEncodings(password);
        try
        {
            return connection.Request(new OpenRequest(handle, file.Length, forms), WorkerResponse.ReadOpened, CancellationToken.None);
        }
        finally
        {
            PdfiumPasswords.Clear(forms);
        }
    }

    private static unsafe void Read(Microsoft.Win32.SafeHandles.SafeFileHandle handle, SharedMemory file)
    {
        const int Chunk = 1 << 30;
        for (long offset = 0; offset < file.Length;)
        {
            var read = RandomAccess.Read(handle, new Span<byte>((byte*)file.Address + offset, (int)Math.Min(Chunk, file.Length - offset)), offset);
            if (read == 0)
            {
                throw new IOException("Die Datei wurde beim Lesen kürzer.");
            }

            offset += read;
        }
    }

    private static SandboxOpenResult Failed(PdfOpenError error, string message, Exception? inner = null) => new(null, new PdfOpenException(error, message, inner));

    /// <summary>The error for a verdict that does not let the file open, or null to go on (always without a consent).</summary>
    private static SandboxOpenResult? Refuse(ResourceConsent? consent, ResourceVerdict verdict) => consent?.Decide(verdict) switch
    {
        null or ResourceDecision.Proceed => null,
        ResourceDecision.Declined => Failed(PdfOpenError.Declined, "Das Öffnen wurde abgebrochen."),
        _ => Failed(PdfOpenError.TooLarge, verdict.Reason),
    };
}
