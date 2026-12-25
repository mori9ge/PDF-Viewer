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
/// PDFium writes without encryption (<c>FPDF_REMOVE_SECURITY</c>). With a password (L4c, decision 94) the assembled file
/// is encrypted with AES-256 (<see cref="PdfEncryptor"/>) and checked before it replaces the target: PDFium must refuse it
/// without the password and open it with the password with the same number of pages; otherwise nothing is written.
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
        await Task.Run(() =>
        {
            AtomicFileWriter.CleanUpLeftovers(target, TimeSpan.FromHours(1));
            AtomicFileWriter.Write(target, (stream, ct) => plan = Assemble(assembler, pages, options, stream, security, progress, ct), cancellationToken);
        }, CancellationToken.None);

        // The saved file becomes the new source (from memory, so the file stays replaceable). Pages with annotations
        // take them over from the file right away, in the background (loading a page parses its content).
        var annotated = Enumerable.Range(0, pages.Count).Where(i => annotations(pages[i]) is { Count: > 0 }).ToArray();
        var saved = await Task.Run(() =>
        {
            var document = SandboxedDocument.Open(target, password);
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
    /// output first into memory, then encrypted and checked (<see cref="Protect"/>), so only the encrypted file is ever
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
        destination.Write(Protect(plain.ToArray(), password, pages.Count, cancellationToken));
        return plan;
    }

    /// <summary>
    /// Encrypts a file PDFium wrote and checks the result with PDFium (worker thread): refused without the password,
    /// opened with it, same page count. Throws <see cref="InvalidOperationException"/> if the check fails.
    /// </summary>
    internal static byte[] Protect(byte[] plain, string password, int expectedPages, CancellationToken cancellationToken)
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

        var bytes = encrypted.ToArray();
        var withoutPassword = PdfiumDocument.TryOpen(bytes);
        withoutPassword.Document?.Dispose();
        if (withoutPassword.Error?.Error != PdfOpenError.PasswordRequired)
        {
            throw new InvalidOperationException(withoutPassword.Document is not null
                ? "Prüfung fehlgeschlagen: Die verschlüsselte Datei ließ sich ohne Passwort öffnen."
                : $"Prüfung fehlgeschlagen: {withoutPassword.Error?.Message}");
        }

        var withPassword = PdfiumDocument.TryOpen(bytes, password);
        using var check = withPassword.Document
            ?? throw new InvalidOperationException($"Prüfung fehlgeschlagen: Die verschlüsselte Datei ließ sich mit dem Passwort nicht öffnen ({withPassword.Error?.Message}).");
        if (!check.IsEncrypted || check.PageCount != expectedPages)
        {
            throw new InvalidOperationException("Prüfung fehlgeschlagen: Die verschlüsselte Datei enthält nicht dieselben Seiten.");
        }

        return bytes;
    }
}
