using System.Diagnostics;
using System.Globalization;
using System.IO;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Core.Security;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Documents;

/// <summary>
/// Creates the PDF for pages dragged out of the sidebar (to Explorer or the desktop): exactly the dragged pages as
/// currently shown, including unsaved changes, rotation and annotations, assembled with <see cref="IPdfAssembler"/>. The file goes
/// into its own subfolder of <see cref="AppTempFolder"/> and keeps a readable name, e.g. <c>Bericht_Seiten_3-5.pdf</c>.
/// Pages of a protected document are encrypted in memory before anything is written, so the temp folder only ever
/// holds the encrypted file (decision 115). The file is deleted after the drag (<see cref="DragExportCleanup"/>: right
/// away if nothing was dropped, after a grace period for Explorer's copy otherwise, at the latest when the document
/// closes); the temp folder is also cleaned at start and exit.
/// </summary>
internal static class DragExport
{
    /// <summary>
    /// Selections up to this size are exported when the drag starts instead of on the first request (fallback for
    /// drop targets that do not cope with delayed data). 0 = always lazy. <c>PDFVIEWER_DRAG_EAGER_MAX_PAGES</c>.
    /// </summary>
    public static int EagerMaxPages { get; } =
        int.TryParse(Environment.GetEnvironmentVariable("PDFVIEWER_DRAG_EAGER_MAX_PAGES"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? Math.Clamp(n, 0, 10_000)
            : 0;

    /// <param name="sources">Source documents of the pages (must stay open during the call).</param>
    /// <param name="pages">Pages to export, in this order.</param>
    /// <param name="displayIndices">0-based positions in the document, used for the file name.</param>
    /// <param name="documentName">Name of the document (with or without extension).</param>
    /// <param name="temp">Temp folder (null: the application's default).</param>
    /// <param name="annotationsOf">Annotations of the pages as shown (highlights, ink, text boxes); null keeps those of the sources.</param>
    /// <param name="options">Annotations and form values as shown (decision 43: forms stay fillable if the export holds the whole form, else they are flattened); replaces <paramref name="annotationsOf"/>.</param>
    /// <param name="security">Encryption of the file (null: none; protected documents pass their decision, decision 114).</param>
    /// <param name="cancellationToken">Ends a worker that takes too long: the drop target and the window wait for the file.</param>
    /// <returns>Full path of the created PDF.</returns>
    public static string Create(PdfiumSources sources, IReadOnlyList<PageRef> pages, IReadOnlyCollection<int> displayIndices, string documentName, AppTempFolder? temp = null, Func<PageRef, PageAnnotations?>? annotationsOf = null, AssembleOptions? options = null, OutputSecurity? security = null, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        security ??= OutputSecurity.NotProtected;
        security.EnsureFits(ProtectionState.Of(sources.All.Select(s => new SourceProtection(false, s.Document.IsEncrypted, s.Document.HasOwnerRights, false))));
        var folder = (temp ?? AppTempFolder.Default).CreateSubfolder("drag");
        var baseName = AppTempFolder.SafeFileName(Path.GetFileNameWithoutExtension(documentName), 80);
        var path = Path.Combine(folder, PageRangeFormatter.ExportFileName(baseName, displayIndices.Select(i => i + 1).ToList()));
        try
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            {
                DocumentSaver.Assemble(new PdfiumAssembler(sources), pages, options ?? new AssembleOptions(annotationsOf), stream, security, null, cancellationToken);
            }

            if (security.Password is { } password)
            {
                // Protected content must be protected; the check costs two more workers, so only here (the window waits).
                var check = Task.Run(() => SandboxedDocument.OpenWritten(path, password, pages.Count).Dispose(), CancellationToken.None);
                try
                {
                    check.WaitAsync(cancellationToken).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException)
                {
                    check.Forget("check of a dragged file"); // ends by its own time limit
                    throw;
                }
            }
        }
        catch
        {
            AppTempFolder.TryDeleteFolder(folder); // nothing half-written stays behind
            throw;
        }

        AppLog.Info(LogCategory.Document, $"drag export: {pages.Count} page(s) -> {path} ({security}) in {sw.ElapsedMilliseconds} ms");
        return path;
    }
}
