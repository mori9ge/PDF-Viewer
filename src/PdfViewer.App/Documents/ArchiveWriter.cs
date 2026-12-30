using System.IO;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Archive;
using PdfViewer.Core.IO;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.App.Documents;

/// <summary>A document converted to PDF/A, not written yet: the user first sees what was changed.</summary>
/// <param name="Data">The file; empty if there is none (<see cref="Verdict"/>).</param>
/// <param name="Findings">What was changed or prevents the conversion.</param>
/// <param name="Pages">Pages of the file.</param>
internal sealed record ArchiveDraft(ReadOnlyMemory<byte> Data, IReadOnlyList<ArchiveFinding> Findings, int Pages)
{
    public ArchiveVerdict Verdict => ArchivePolicy.Decide(Findings);
}

/// <summary>
/// "Als PDF/A speichern" without the window (decisions 190–192). First the current state of the document is converted in a worker, into the
/// memory of this process: until the user agrees nothing is on the disk. What is written then is exactly what was shown. The session does not
/// change: it keeps its file, its changes and its undo history.
/// </summary>
internal static class ArchiveWriter
{
    /// <summary>Converts the pages of <paramref name="session"/> as they are now. Call <see cref="DocumentSession.WhenFormModelsLoadedAsync"/> first.</summary>
    /// <exception cref="IOException">The worker could not do it.</exception>
    public static async Task<ArchiveDraft> PrepareAsync(DocumentSession session, bool asPictures, OutputSecurity security, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        security.EnsureFits(session.Protection); // never drops the protection without a decision
        if (security.IsEncrypted)
        {
            throw new InvalidOperationException("PDF/A erlaubt keinen Passwortschutz.");
        }

        var pages = session.Model.Pages; // immutable snapshot
        var options = session.ExportOptions(flattenForms: false);
        var assembler = new PdfiumAssembler(session.Sources);
        return await Task.Run(
            () =>
            {
                using var data = new MemoryStream();
                var findings = assembler.AssembleArchive(pages, options, asPictures, data, progress, cancellationToken);
                if (asPictures && ArchivePolicy.Decide(findings) >= ArchiveVerdict.OnlyAsPictures)
                {
                    throw new InvalidOperationException(string.Join("\n", findings.Select(ArchivePolicy.Describe)));
                }

                return new ArchiveDraft(data.GetBuffer().AsMemory(0, (int)data.Length), findings, pages.Count);
            },
            CancellationToken.None);
    }

    /// <summary>
    /// Writes the draft into <paramref name="target"/>. Before the file takes its place there, one worker must open it with the right number of
    /// pages and another one find no violation of PDF/A-2b (decision 192); otherwise there is no file.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file is not what was to be written.</exception>
    public static Task WriteAsync(ArchiveDraft draft, string target, IProgress<double>? progress, CancellationToken cancellationToken) => Task.Run(
        () =>
        {
            AtomicFileWriter.CleanUpLeftovers(target, TimeSpan.FromHours(1));
            AtomicFileWriter.Write(
                target,
                (stream, _) => stream.Write(draft.Data.Span),
                path =>
                {
                    using var written = SandboxedDocument.OpenWritten(path, null, draft.Pages);
                    var violations = PdfiumAssembler.CheckArchive(written, progress, cancellationToken);
                    if (violations.Count > 0)
                    {
                        throw new InvalidOperationException("Prüfung fehlgeschlagen: Die geschriebene Datei erfüllt PDF/A-2b nicht.\n\n" + string.Join("\n", violations.Select(ArchivePolicy.Describe)));
                    }
                },
                cancellationToken);
        },
        CancellationToken.None);
}
