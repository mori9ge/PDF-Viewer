using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Security;

namespace PdfViewer.App.Printing;

/// <summary>
/// The temporary print PDF of one job (decision 52): its own subfolder of <see cref="AppTempFolder"/>
/// (<c>%TEMP%\PdfViewer\Work\print-…</c>). <see cref="Dispose"/> deletes the folder; whatever cannot be deleted at that
/// moment (a file still open elsewhere) is removed when the application exits or starts the next time.
/// </summary>
internal sealed class PrintTempFile : IDisposable
{
    private int _disposed;

    public PrintTempFile(string folder, string path, string? password = null)
    {
        Folder = folder;
        Path = path;
        Password = password;
    }

    public string Folder { get; }

    public string Path { get; }

    /// <summary>
    /// The one-time password of an encrypted print PDF (protected sources, decision 115): random, only in memory, only
    /// for opening the file for this job. Null: not encrypted.
    /// </summary>
    internal string? Password { get; }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        if (!AppTempFolder.TryDeleteFolder(Folder))
        {
            AppLog.Warning(LogCategory.Document, $"print: temp folder {Folder} not deleted now; removed at exit or next start");
        }
    }
}

/// <summary>
/// Assembles exactly the pages to print, as they are shown right now (order, rotation, annotations, text boxes, form
/// values), into a temporary PDF with the same <see cref="IPdfAssembler"/> pass that saving uses (decision 52). Nothing
/// has to be saved first and the document's file is never touched. Only the requested pages are assembled.
/// For protected sources the file is assembled in memory and written only encrypted (AES-256) with a random one-time
/// password, so no plain copy of protected content lies in the temp folder (decision 115).
/// </summary>
internal static class PrintAssembly
{
    public const string FilePrefix = "print";

    /// <summary>
    /// What the print PDF contains besides the pages: with annotations, the same snapshot a save writes, with the form
    /// fields always flattened (their current appearance becomes page content, never the field highlight of the view);
    /// without annotations, nothing (the printer path then also renders without annotations).
    /// Call <see cref="DocumentSession.WhenFormModelsLoadedAsync"/> first.
    /// </summary>
    public static AssembleOptions OptionsFor(DocumentSession session, bool annotations) =>
        annotations ? session.ExportOptions(flattenForms: true) : new AssembleOptions();

    /// <summary>Writes an unencrypted print PDF (see the overload).</summary>
    public static PrintTempFile Create(IPdfAssembler assembler, IReadOnlyList<PageRef> pages, AssembleOptions options, AppTempFolder? temp, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Create(assembler, pages, options, temp, encrypt: false, progress, cancellationToken);

    /// <summary>
    /// Writes the print PDF. On error or cancellation the folder is deleted again and the exception is passed on.
    /// </summary>
    /// <param name="assembler">The document's assembler; its sources must stay unchanged until this returns.</param>
    /// <param name="pages">Pages in print order (duplicates allowed).</param>
    /// <param name="options">Snapshot from <see cref="OptionsFor"/>.</param>
    /// <param name="temp">Temp folder (null: the application's default).</param>
    /// <param name="encrypt">Protected sources: write the file only encrypted, with <see cref="PrintTempFile.Password"/>.</param>
    /// <param name="progress">0..1.</param>
    /// <param name="cancellationToken">Cancels between pages and while writing.</param>
    public static PrintTempFile Create(IPdfAssembler assembler, IReadOnlyList<PageRef> pages, AssembleOptions options, AppTempFolder? temp, bool encrypt, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var folder = (temp ?? AppTempFolder.Default).CreateSubfolder(FilePrefix);
        var file = new PrintTempFile(folder, System.IO.Path.Combine(folder, "Druck.pdf"), encrypt ? OneTimePassword() : null);
        try
        {
            using (var stream = new FileStream(file.Path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (file.Password is not { } password)
                {
                    assembler.Assemble(pages, options, stream, progress, cancellationToken);
                }
                else
                {
                    using var plain = new MemoryStream();
                    assembler.Assemble(pages, options, plain, progress, cancellationToken);
                    try
                    {
                        using var encryption = Aes256Encryption.Create(password); // key overwritten when done (decision 133)
                        PdfEncryptor.Encrypt(plain.ToArray(), stream, encryption, cancellationToken);
                    }
                    catch (PdfSyntaxException ex)
                    {
                        throw new IOException($"Die Druckdatei konnte nicht verschlüsselt werden: {ex.Message}", ex);
                    }
                }
            }

            AppLog.Info(LogCategory.Document, $"print: {pages.Count} page(s) assembled into {file.Path}{(encrypt ? " (encrypted)" : string.Empty)} in {sw.ElapsedMilliseconds} ms");
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>48 random hexadecimal characters (192 bits): ASCII, within the 127 bytes of the security handler.</summary>
    private static string OneTimePassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
}
