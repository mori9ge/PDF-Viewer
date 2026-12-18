using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Limits;
using PdfViewer.Pdfium;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Documents;

/// <summary>A file opened as a source document.</summary>
internal sealed record LoadedSource(PdfiumDocument Document, string Name, string Path);

/// <summary>
/// The outcome of <see cref="SourceLoader.Load"/>: the opened files, one message per file that failed (also beyond the
/// limits), and the names of files the user said no to (no message for those).
/// </summary>
internal sealed record SourceLoadResult(List<LoadedSource> Loaded, List<string> Errors, List<string> Declined);

/// <summary>
/// Opens files as source documents (background thread): PDFs directly from memory, images after conversion to a
/// one-page PDF. Failures are collected per file, so one bad file never stops the others. Every file is checked against
/// the resource limits before it is unpacked (decisions 108–110), with the consent <c>consentFor</c> gives for its
/// file name.
/// </summary>
internal static class SourceLoader
{
    public static SourceLoadResult Load(IReadOnlyList<string> paths, Func<string, ResourceConsent> consentFor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consentFor);
        var result = new SourceLoadResult(new List<LoadedSource>(), new List<string>(), new List<string>());
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            try
            {
                var consent = consentFor(name);
                var document = InsertableFiles.Classify(path) switch
                {
                    InsertableKind.Pdf => PdfiumDocument.Open(path, null, consent),
                    InsertableKind.Image => PdfiumDocument.Open(ImageImporter.ConvertToPdf(path, consent, cancellationToken)),
                    _ => throw new InvalidDataException("Dateityp wird nicht unterstützt."),
                };
                if (document.IsEncrypted)
                {
                    ProtectedDocuments.Shared.Register(path); // opened without a prompt (empty user password), still protected
                }

                result.Loaded.Add(new LoadedSource(document, name, path));
            }
            catch (PdfOpenException ex) when (ex.Error == PdfOpenError.Declined)
            {
                result.Declined.Add(name);
            }
            catch (PdfOpenException ex) when (ex.IsPasswordProblem)
            {
                ProtectedDocuments.Shared.Register(path);
                result.Errors.Add($"{name}: Das Dokument ist passwortgeschützt und kann nicht eingefügt werden.");
            }
            catch (Exception ex) when (ex is PdfOpenException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            {
                result.Errors.Add($"{name}: {ex.Message}");
                AppLog.Warning(LogCategory.Exception, $"load {path} failed: {ex}");
            }
        }

        return result;
    }
}
