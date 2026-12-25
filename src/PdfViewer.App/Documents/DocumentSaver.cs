using System.Diagnostics;
using System.IO;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Documents;

/// <summary>
/// Saving one document, independent of any window (the window adds dialogs, progress and messages): the page list,
/// rotation, annotations and form values of one snapshot are assembled in the background into a temporary file next to
/// the target, which then replaces it in one step (<see cref="AtomicFileWriter"/>); the saved file becomes the session's
/// only source and the session is clean again. Only this session changes, whichever tab is active meanwhile.
/// <para>
/// PDFium runs only in worker processes (decision 171): one puts the pages together, another one opens the temporary file before it
/// replaces the target and must find the same number of pages; it then shows the saved document. If either fails, the
/// target stays as it was and nothing of the document is lost.
/// </para>
/// <para>
/// PDFium writes without encryption (<c>FPDF_REMOVE_SECURITY</c>). With a password (L4c, decision 94) the assembled file
/// is encrypted here with AES-256 (<see cref="PdfEncryptor"/>), and the check also requires that it does not open without it.
/// </para>
/// </summary>
internal static class DocumentSaver
{
    /// <summary>
    /// Saves <paramref name="session"/> into <paramref name="target"/>, encrypted as <paramref name="security"/> says (null:
    /// not protected, only for documents without protected sources, decision 114). Throws on errors (the target stays
    /// unchanged) and <see cref="OperationCanceledException"/> when canceled.
    /// Call <see cref="DocumentSession.WhenFormModelsLoadedAsync"/> first (the window does, before it marks the session
    /// as saving).
    /// </summary>
    public static async Task<FormSavePlan> SaveAsync(DocumentSession session, string target, bool flattenForms, IProgress<double>? progress, CancellationToken cancellationToken, OutputSecurity? security = null)
    {
        security ??= OutputSecurity.NotProtected;
        security.EnsureFits(session.Protection); // never drops the protection without a decision
        var password = security.Password;
        var pages = session.Model.Pages; // immutable snapshot
        var options = session.ExportOptions(flattenForms); // annotations and form values of the same moment
        var annotations = options.AnnotationsOf!;
        var plan = FormSavePlan.NoForms;
        var assembler = new PdfiumAssembler(session.Sources);
        var document = await Task.Run(() =>
        {
            SandboxedDocument? written = null;
            try
            {
                AtomicFileWriter.CleanUpLeftovers(target, TimeSpan.FromHours(1));
                AtomicFileWriter.Write(
                    target,
                    (stream, ct) => plan = Assemble(assembler, pages, options, stream, security, progress, ct),
                    path => written = SandboxedDocument.OpenWritten(path, password, pages.Count),
                    cancellationToken);
                return written!;
            }
            catch
            {
                written?.Dispose(); // checked, but the target could not be replaced
                throw;
            }
        }, CancellationToken.None);

        // The saved file becomes the new source (from memory, so the file stays replaceable). Pages with annotations
        // take them over from the file right away, in the background (loading a page parses its content).
        var annotated = Enumerable.Range(0, pages.Count).Where(i => annotations(pages[i]) is { Count: > 0 }).ToArray();
        var saved = await Task.Run(() =>
        {
            try
            {
                foreach (var i in annotated.Where(i => i < document.PageCount))
                {
                    document.GetImportedAnnotations(i);
                }
            }
            catch (InvalidOperationException ex)
            {
                AppLog.Warning(LogCategory.Exception, $"save: annotations of the saved file not taken over in advance: {ex.Message}");
            }

            return document;
        }, CancellationToken.None);

        if (session.IsDisposed)
        {
            saved.Dispose(); // the tab was closed meanwhile (after canceling was no longer possible)
            return plan;
        }

        session.ReplaceWithSaved(saved, Path.GetFullPath(target));
        return plan;
    }

    /// <summary>
    /// Assembles <paramref name="pages"/> into <paramref name="destination"/> (worker thread): directly, or for encrypted
    /// output first into memory, then encrypted (<see cref="Protect"/>), so only the encrypted file is ever
    /// written (decision 115). The plain bytes exist only in this process's memory.
    /// </summary>
    internal static FormSavePlan Assemble(PdfiumAssembler assembler, IReadOnlyList<PageRef> pages, AssembleOptions options, Stream destination, OutputSecurity security, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        if (security.Password is not { } password)
        {
            return assembler.Assemble(pages, options, destination, progress, cancellationToken);
        }

        using var plain = new MemoryStream();
        var plan = assembler.Assemble(pages, options, plain, progress, cancellationToken);
        destination.Write(Protect(plain.ToArray(), password, cancellationToken));
        return plan;
    }

    /// <summary>
    /// Encrypts a file a worker wrote (worker thread). It happens in this process, so a worker taken over by a malicious file can
    /// neither weaken nor skip it and never gets the new password (decision 172); <see cref="PdfEncryptor"/> reads the file with
    /// managed code that refuses what it does not know. Whoever writes the result checks it (<see cref="SandboxedDocument.OpenWritten"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The file cannot be encrypted.</exception>
    internal static byte[] Protect(byte[] plain, string password, CancellationToken cancellationToken)
    {
        using var encrypted = new MemoryStream();
        try
        {
            using var encryption = Aes256Encryption.Create(password); // the file key is overwritten when done (decision 133)
            PdfEncryptor.Encrypt(plain, encrypted, encryption, cancellationToken);
        }
        catch (PdfSyntaxException ex)
        {
            throw new InvalidOperationException($"Die Datei konnte nicht verschlüsselt werden: {ex.Message}", ex);
        }

        return encrypted.ToArray();
    }
}
