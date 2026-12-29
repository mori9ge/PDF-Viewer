using System.IO;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Sandbox;
using PdfViewer.Core.Security;
using PDFiumCore;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium;

/// <summary>
/// Assembles a new PDF from pages of several source documents with PDFium itself:
/// <list type="number">
/// <item>Per source document, all needed pages are imported with <b>one</b> <c>FPDF_ImportPagesByIndex</c> call
/// (duplicates allowed), so fonts and images shared by these pages are copied once.</item>
/// <item><c>FPDF_MovePages</c> brings the pages into the final order.</item>
/// <item><c>FPDFPage_SetRotation</c> adds the user rotation to the page's own /Rotate.</item>
/// <item>Annotations managed by the viewer are written as real Highlight/Ink/FreeText annotations with appearance
/// streams (<see cref="PdfiumAnnotations"/>); other annotations of the imported pages (links, notes) are kept.</item>
/// <item>Links (J4.6): /Link annotations are copied with their pages, URI actions always survive. An internal link (/Dest
/// or GoTo to a page) survives the import only if its target page was imported before it in the same call (PDFium maps
/// page references while importing and drops references to pages it has not seen yet). Each source is therefore imported
/// in descending page order, so links to later pages (table of contents, citations) survive; links back to earlier pages
/// of a recombined file are lost.</item>
/// <item><c>FPDF_SaveAsCopy</c> writes a complete (non-incremental) file into the target stream.</item>
/// </list>
/// Page content streams and resources are copied as they are: vector content and the text layer stay intact,
/// nothing is rasterized. Not copied (PDFium's page import works on pages only): bookmarks/outlines, the AcroForm
/// form dictionary, named destinations, file attachments, document JavaScript, XMP metadata, encryption.
/// <para>
/// Forms (decision 43, <see cref="FormSavePlanner"/>): if the field tree can be kept, the file is assembled from a
/// working copy of the form's source instead (the AcroForm and everything else of that file stays), and the edited
/// values are set through its form-fill environment. Otherwise the widgets are flattened into the page content
/// (<see cref="PdfiumFlattener"/>), with the values the display documents hold.
/// </para>
/// <para>
/// Whole documents (J4.6): a list that holds every page of one source without a form exactly once (reordered and rotated
/// as the user likes: the usual "edit and save") is written from a working copy of that source as well, so internal
/// links, named destinations, bookmarks and metadata stay intact.
/// </para>
/// <para>
/// Every PDFium step takes <see cref="PdfiumLibrary.Sync"/> separately, so the viewer keeps rendering between steps.
/// The caller must keep the source documents open until assembling returns.
/// </para>
/// </summary>
internal sealed class PageAssembly
{
    private readonly IReadOnlyDictionary<int, IAssemblySource> _sources;

    private readonly bool _completeAppearances;

    private PageAssembly(IReadOnlyDictionary<int, IAssemblySource> sources, bool completeAppearances)
    {
        _sources = sources;
        _completeAppearances = completeAppearances;
    }

    /// <param name="sources">The sources by <see cref="PageRef.SourceId"/>.</param>
    /// <param name="pages">Pages of the result, at least one, all of them pages of <paramref name="sources"/>.</param>
    /// <param name="annotations">Per page of the result: what changes about the annotations of the source (decision 183), or null for nothing.</param>
    /// <param name="baseSource">The source whose working copy is the base, or null for a new document.</param>
    /// <param name="flattenForms">Burn the form fields into the pages (only without <paramref name="baseSource"/>).</param>
    /// <param name="completeAppearances">Gives every annotation and form field the look PDFium draws for it, also those of other programs without one (PDF/A).</param>
    /// <exception cref="PdfAssemblyException">PDFium could not do it.</exception>
    public static void Run(
        IReadOnlyDictionary<int, IAssemblySource> sources, IReadOnlyList<PageRef> pages, IReadOnlyList<IReadOnlyList<AnnotationEdit>?>? annotations, int? baseSource, bool flattenForms,
        Stream target, IProgress<double>? progress, CancellationToken cancellationToken, bool completeAppearances = false)
    {
        PdfiumLibrary.EnsureInitialized();
        var assembly = new PageAssembly(sources, completeAppearances);
        if (baseSource is { } id)
        {
            assembly.AssembleFromWorkingCopy(pages, annotations, id, target, progress, cancellationToken);
        }
        else
        {
            assembly.AssembleImported(pages, annotations, flattenForms, target, progress, cancellationToken);
        }
    }

    /// <summary>The usual path: a new document, pages imported per source; widgets flattened if the plan says so.</summary>
    private void AssembleImported(IReadOnlyList<PageRef> pages, IReadOnlyList<IReadOnlyList<AnnotationEdit>?>? annotations, bool flattenForms, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        // Flattening burns in what the display documents show: they get the values of this snapshot first.
        var formSources = flattenForms
            ? pages.Select(p => p.SourceId).Distinct().Where(id => _sources[id].Model is { HasFields: true }).ToHashSet()
            : new HashSet<int>();
        using var sources = new ImportSources(_sources);
        foreach (var id in formSources)
        {
            sources.Get(id).ApplyFormValues(_sources[id].Values, id);
        }

        FpdfDocumentT destination;
        lock (PdfiumLibrary.Sync)
        {
            destination = fpdf_edit.FPDF_CreateNewDocument();
            if (destination is null || destination.__Instance == IntPtr.Zero)
            {
                throw new PdfAssemblyException(WorkerError.PagesNotCopied, "PDFium konnte kein neues Dokument anlegen.");
            }
        }

        try
        {
            // 1. Import per source, in order of first appearance. destinationOrder[k] = final position of imported page k.
            var destinationOrder = new List<int>(pages.Count);
            ImportGroups(sources, destination, pages, Enumerable.Range(0, pages.Count), destinationOrder, progress, cancellationToken);

            // 2. Reorder: move the page destined for position i to index i, for i = 0, 1, ...
            cancellationToken.ThrowIfCancellationRequested();
            Reorder(destination, destinationOrder);
            progress?.Report(0.7);

            // 2b. Forms that cannot stay fillable: widgets into the page content (before the user rotation).
            for (var i = 0; i < pages.Count; i++)
            {
                if (formSources.Contains(pages[i].SourceId) && _sources[pages[i].SourceId].Model!.HasWidgetsOn(pages[i].SourcePageIndex))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    PdfiumFlattener.FlattenWidgets(destination, i);
                }
            }

            FinishAndSave(destination, null, pages, annotations, target, progress, removeSecurity: false, cancellationToken);
        }
        finally
        {
            lock (PdfiumLibrary.Sync)
            {
                fpdfview.FPDF_CloseDocument(destination);
            }
        }
    }

    /// <summary>
    /// A working copy of a source file is the base: the form stays fillable (decision 43), or a whole document keeps its
    /// structure (J4.6, no form). Its pages that are not in the list (none of them has fields, see the planner) are
    /// deleted, pages of other sources imported, then everything is ordered and rotated, the edited values set through
    /// the copy's form-fill environment (PDFium writes /V and the appearances), and the annotations written.
    /// </summary>
    private void AssembleFromWorkingCopy(IReadOnlyList<PageRef> pages, IReadOnlyList<IReadOnlyList<AnnotationEdit>?>? annotations, int formSourceId, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var formSource = _sources[formSourceId];
        var model = formSource.Model;
        using var info = new FPDF_FORMFILLINFO { Version = 1 };
        using var sources = new ImportSources(_sources);
        using var copy = formSource.OpenWorkingCopy(); // closed last, after its form environment
        var destination = copy.Document;
        FpdfFormHandleT? form = null;
        lock (PdfiumLibrary.Sync)
        {
            if (model is not null)
            {
                form = fpdf_formfill.FPDFDOC_InitFormFillEnvironment(destination, info);
            }
        }

        var loaded = new Dictionary<int, FpdfPageT>();
        try
        {
            // 1. Pages of the form source that are not part of the list go (backwards, so indices stay valid).
            var positionOf = new Dictionary<int, int>();
            for (var i = 0; i < pages.Count; i++)
            {
                if (pages[i].SourceId == formSourceId)
                {
                    positionOf[pages[i].SourcePageIndex] = i;
                }
            }

            lock (PdfiumLibrary.Sync)
            {
                for (var i = fpdfview.FPDF_GetPageCount(destination) - 1; i >= 0; i--)
                {
                    if (!positionOf.ContainsKey(i))
                    {
                        fpdf_edit.FPDFPageDelete(destination, i);
                    }
                }
            }

            // 2. The kept pages are in source order; pages of other sources are appended per source.
            var destinationOrder = positionOf.Keys.Order().Select(i => positionOf[i]).ToList();
            var others = Enumerable.Range(0, pages.Count).Where(i => pages[i].SourceId != formSourceId);
            ImportGroups(sources, destination, pages, others, destinationOrder, progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Reorder(destination, destinationOrder);
            progress?.Report(0.7);

            // 3. Edited values through the form environment of the copy (it still holds the file's values).
            if (form is not null && form.__Instance != IntPtr.Zero && model is { IsEditable: true })
            {
                lock (PdfiumLibrary.Sync)
                {
                    FpdfPageT LoadPage(int sourcePageIndex)
                    {
                        var index = positionOf[sourcePageIndex];
                        if (!loaded.TryGetValue(index, out var page))
                        {
                            page = fpdfview.FPDF_LoadPage(destination, index);
                            fpdf_formfill.FORM_OnAfterLoadPage(page, form);
                            loaded[index] = page;
                        }

                        return page;
                    }

                    var written = 0;
                    foreach (var (name, value) in formSource.Values.EditedOf(formSourceId))
                    {
                        if (model.Find(name) is { IsEditable: true } field && !value.Equals(field.FileValue) && field.Widgets.All(w => positionOf.ContainsKey(w.PageIndex)))
                        {
                            PdfiumForms.SetValue(form, LoadPage, field, value);
                            written++;
                        }
                    }

                    ClosePages(loaded, form);
                    if (written > 0)
                    {
                        AppLog.Info(LogCategory.General, $"assemble: {written} form value(s) written, form kept fillable");
                    }
                }
            }

            FinishAndSave(destination, form, pages, annotations, target, progress, removeSecurity: true, cancellationToken);
        }
        finally
        {
            lock (PdfiumLibrary.Sync)
            {
                ClosePages(loaded, form);
                if (form is not null && form.__Instance != IntPtr.Zero)
                {
                    fpdf_formfill.FPDFDOC_ExitFormFillEnvironment(form);
                }
            }
        }
    }

    private static void ClosePages(Dictionary<int, FpdfPageT> pages, FpdfFormHandleT? form)
    {
        foreach (var page in pages.Values)
        {
            if (form is not null && form.__Instance != IntPtr.Zero)
            {
                fpdf_formfill.FORM_OnBeforeClosePage(page, form);
            }

            fpdfview.FPDF_ClosePage(page);
        }

        pages.Clear();
    }

    /// <summary>Imports the given positions of the page list, one call per source, appending at the end.</summary>
    private static void ImportGroups(ImportSources sources, FpdfDocumentT destination, IReadOnlyList<PageRef> pages, IEnumerable<int> positions, List<int> destinationOrder, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var imported = destinationOrder.Count;
        foreach (var group in positions.GroupBy(i => pages[i].SourceId))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Descending source page order: PDFium keeps a link's reference to a page only if that page was imported
            // earlier in the same call, so links to later pages (contents, citations) survive (J4.6). Reorder() restores
            // the list order afterwards.
            var groupPositions = group.OrderByDescending(p => pages[p].SourcePageIndex).ThenBy(p => p).ToArray();
            var indices = groupPositions.Select(p => pages[p].SourcePageIndex).ToArray();
            var source = sources.Get(group.Key);
            lock (PdfiumLibrary.Sync)
            {
                if (fpdf_ppo.FPDF_ImportPagesByIndex(destination, source.Handle, ref indices[0], (ulong)indices.Length, imported) == 0)
                {
                    throw new PdfAssemblyException(WorkerError.PagesNotCopied, "Die Seiten einer Datei konnten nicht übernommen werden.");
                }
            }

            for (var i = imported; i < imported + groupPositions.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PdfiumAnnotations.DetachLostPopups(destination, i);
            }

            destinationOrder.AddRange(groupPositions);
            imported += groupPositions.Length;
            progress?.Report(0.6 * imported / pages.Count);
        }
    }

    /// <summary>Rotation, annotations, writing (shared by both paths).</summary>
    private void FinishAndSave(FpdfDocumentT destination, FpdfFormHandleT? form, IReadOnlyList<PageRef> pages, IReadOnlyList<IReadOnlyList<AnnotationEdit>?>? annotations, Stream target, IProgress<double>? progress, bool removeSecurity, CancellationToken cancellationToken)
    {
        // 3. User rotation on top of the page's own /Rotate.
        for (var i = 0; i < pages.Count; i++)
        {
            if (pages[i].Rotation != 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Rotate(destination, i, pages[i].QuarterTurns);
            }
        }

        progress?.Report(0.75);

        // 3b. Annotations (same pass, before writing).
        var links = annotations is null ? new Dictionary<int, IReadOnlyList<AnnotationLink>>() : WriteAnnotations(destination, pages, annotations, cancellationToken);

        if (_completeAppearances)
        {
            for (var i = 0; i < pages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CompleteAppearances(destination, i, form);
            }
        }

        progress?.Report(0.8);

        // 4. Write. New answers to comments need references PDFium cannot write: they are put into the finished file (decision 187).
        using var finished = links.Count > 0 ? new MemoryStream() : null;
        lock (PdfiumLibrary.Sync)
        {
            PdfiumStreamWriter.Save(destination, finished ?? target, removeSecurity, cancellationToken);
        }

        if (finished is not null)
        {
            try
            {
                AnnotationLink.Resolve(finished.GetBuffer(), links);
            }
            catch (PdfSyntaxException ex)
            {
                throw new PdfAssemblyException(WorkerError.NotWritten, "Eine Antwort konnte nicht mit ihrem Kommentar verbunden werden: " + ex.Message);
            }

            finished.WriteTo(target);
        }

        progress?.Report(1);
    }

    /// <summary>
    /// The source documents of one assembly, opened when their first page is imported and closed at the end.
    /// </summary>
    private sealed class ImportSources(IReadOnlyDictionary<int, IAssemblySource> sources) : IDisposable
    {
        private readonly Dictionary<int, ImportSource> _open = new();

        public PdfiumDocument Get(int sourceId)
        {
            if (!_open.TryGetValue(sourceId, out var source))
            {
                _open[sourceId] = source = sources[sourceId].OpenForImport();
            }

            return source.Document;
        }

        public void Dispose()
        {
            foreach (var source in _open.Values)
            {
                source.Dispose();
            }

            _open.Clear();
        }
    }

    private static void Reorder(FpdfDocumentT destination, List<int> destinationOrder)
    {
        // current[k] = final position of the page currently at index k.
        var current = destinationOrder.ToList();
        for (var target = 0; target < current.Count; target++)
        {
            var from = current.IndexOf(target, target);
            if (from == target)
            {
                continue;
            }

            var index = new[] { from };
            lock (PdfiumLibrary.Sync)
            {
                if (fpdf_edit.FPDF_MovePages(destination, ref index[0], 1, target) == 0)
                {
                    throw new PdfAssemblyException(WorkerError.PagesNotCopied, "PDFium konnte die Seitenreihenfolge nicht herstellen.");
                }
            }

            current.RemoveAt(from);
            current.Insert(target, target);
        }
    }

    /// <summary>
    /// Changes the annotations of every page of the assembled document. New ones are in page coordinates of
    /// the source page at rotation 0 (own /Rotate only); the assembled page has /Rotate = own + user rotation, so the
    /// page matrix is taken with the user rotation turned back (FPDF_PageToDevice adds its rotation to /Rotate).
    /// </summary>
    /// <returns>The links of new answers by page.</returns>
    private static Dictionary<int, IReadOnlyList<AnnotationLink>> WriteAnnotations(FpdfDocumentT destination, IReadOnlyList<PageRef> pages, IReadOnlyList<IReadOnlyList<AnnotationEdit>?> annotations, CancellationToken cancellationToken)
    {
        var links = new Dictionary<int, IReadOnlyList<AnnotationLink>>();
        var written = 0;
        var first = new Dictionary<(int Source, int Page), int>();
        for (var i = 0; i < pages.Count; i++)
        {
            var edits = annotations[i];
            if (edits is null)
            {
                continue; // nothing changed: the page keeps the annotations of its source
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Copies of a page that were imported together can have one list of annotations: it is changed once.
            if (!first.TryAdd((pages[i].SourceId, pages[i].SourcePageIndex), i)
                && PdfiumAnnotations.ShareList(destination, first[(pages[i].SourceId, pages[i].SourcePageIndex)], i))
            {
                continue;
            }

            lock (PdfiumLibrary.Sync)
            {
                var page = fpdfview.FPDF_LoadPage(destination, i);
                if (page is null || page.__Instance == IntPtr.Zero)
                {
                    throw new PdfAssemblyException(WorkerError.PagesNotCopied, $"Seite {i + 1} konnte nicht geladen werden.");
                }

                try
                {
                    var userTurns = pages[i].QuarterTurns;
                    var turnBack = (4 - userTurns) % 4;
                    var width = fpdfview.FPDF_GetPageWidthF(page);
                    var height = fpdfview.FPDF_GetPageHeightF(page);
                    var displaySize = userTurns % 2 == 1 ? new Core.SizeD(height, width) : new Core.SizeD(width, height);
                    var pageToUser = PdfiumDocument.GetPageToDisplayMatrix(page, displaySize, turnBack).Invert();
                    var ownRotation = PageRef.NormalizeRotation((fpdf_edit.FPDFPageGetRotation(page) - userTurns) * 90);
                    if (PdfiumAnnotations.Apply(page, edits, pageToUser, ownRotation) is { Count: > 0 } ofPage)
                    {
                        links.Add(i, ofPage);
                    }

                    written += edits.Count;
                }
                finally
                {
                    fpdfview.FPDF_ClosePage(page);
                }
            }
        }

        if (written > 0)
        {
            AppLog.Info(LogCategory.General, $"assemble: {written} annotation change(s) written");
        }

        return links;
    }

    /// <summary>Drawing a page once is enough: PDFium keeps the looks it makes for it in the document.</summary>
    private static void CompleteAppearances(FpdfDocumentT destination, int pageIndex, FpdfFormHandleT? form)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = fpdfview.FPDF_LoadPage(destination, pageIndex);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                throw new PdfAssemblyException(WorkerError.PagesNotCopied, $"Seite {pageIndex + 1} konnte nicht geladen werden.");
            }

            var hasForm = form is not null && form.__Instance != IntPtr.Zero;
            try
            {
                if (hasForm)
                {
                    fpdf_formfill.FORM_OnAfterLoadPage(page, form);
                }

                if (fpdf_annot.FPDFPageGetAnnotCount(page) > 0)
                {
                    PdfiumArchiveHelper.Draw(page, 1, 1, (bitmap, p) =>
                    {
                        if (hasForm)
                        {
                            fpdf_formfill.FPDF_FFLDraw(form, bitmap, p, 0, 0, 1, 1, 0, 0);
                        }
                    });
                }
            }
            finally
            {
                if (hasForm)
                {
                    fpdf_formfill.FORM_OnBeforeClosePage(page, form);
                }

                fpdfview.FPDF_ClosePage(page);
            }
        }
    }

    private static void Rotate(FpdfDocumentT destination, int pageIndex, int quarterTurns)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = fpdfview.FPDF_LoadPage(destination, pageIndex);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                throw new PdfAssemblyException(WorkerError.PagesNotCopied, $"Seite {pageIndex + 1} konnte nicht gedreht werden.");
            }

            try
            {
                var rotation = (fpdf_edit.FPDFPageGetRotation(page) + quarterTurns) % 4;
                fpdf_edit.FPDFPageSetRotation(page, rotation);
            }
            finally
            {
                fpdfview.FPDF_ClosePage(page);
            }
        }
    }
}
