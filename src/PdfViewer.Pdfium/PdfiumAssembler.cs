using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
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
public sealed class PdfiumAssembler : IPdfAssembler
{
    private readonly PdfiumSources _sources;

    public PdfiumAssembler(PdfiumSources sources) => _sources = sources;

    public void Assemble(IReadOnlyList<PageRef> pages, Stream target, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Assemble(pages, new AssembleOptions(), target, progress, cancellationToken);

    public void Assemble(IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?>? annotationsOf, Stream target, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Assemble(pages, new AssembleOptions(annotationsOf), target, progress, cancellationToken);

    public FormSavePlan Assemble(IReadOnlyList<PageRef> pages, AssembleOptions options, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        if (pages.Count == 0)
        {
            throw new ArgumentException("Ein PDF braucht mindestens eine Seite.", nameof(pages));
        }

        var sw = Stopwatch.StartNew();
        PdfiumLibrary.EnsureInitialized();
        var plan = options.FormModelOf is null ? FormSavePlan.NoForms : FormSavePlanner.Plan(pages, options.FormModelOf, options.FlattenForms);
        var values = options.FormValues ?? FormFieldValueStore.Empty;
        if (plan is { Mode: FormSaveMode.Preserve, FormSourceId: { } formSource })
        {
            AssembleFromWorkingCopy(pages, options, formSource, values, target, progress, cancellationToken);
        }
        else if (plan.Mode == FormSaveMode.None && WholeSourceWithoutForm(pages) is { } wholeSource)
        {
            AssembleFromWorkingCopy(pages, options, wholeSource, values, target, progress, cancellationToken);
        }
        else
        {
            AssembleImported(pages, options, plan, values, target, progress, cancellationToken);
        }

        AppLog.Info(LogCategory.General, $"assemble: {pages.Count} pages, forms {plan.Mode}{(plan.Reason is null ? string.Empty : $" ({plan.Reason})")}, {sw.ElapsedMilliseconds} ms");
        return plan;
    }

    /// <summary>
    /// The source whose pages the list holds completely, each exactly once (any order, any rotation), if that source has
    /// no form; else null. Such a save keeps the whole file structure (J4.6). Subsets (deleted or extracted pages),
    /// duplicates and several sources use the import path: a working copy would carry document-level content (attachments,
    /// JavaScript, bookmarks) of the whole file into a partial export.
    /// </summary>
    internal int? WholeSourceWithoutForm(IReadOnlyList<PageRef> pages)
    {
        var sourceId = pages[0].SourceId;
        if (pages.Any(p => p.SourceId != sourceId) || !_sources.Contains(sourceId))
        {
            return null;
        }

        var document = _sources.Get(sourceId).Document;
        if (document.FormKind != FormKind.None || pages.Count != document.PageCount)
        {
            return null;
        }

        var seen = new bool[document.PageCount];
        foreach (var page in pages)
        {
            if (page.SourcePageIndex < 0 || page.SourcePageIndex >= seen.Length || seen[page.SourcePageIndex])
            {
                return null;
            }

            seen[page.SourcePageIndex] = true;
        }

        return sourceId;
    }

    /// <summary>The usual path: a new document, pages imported per source; widgets flattened if the plan says so.</summary>
    private void AssembleImported(IReadOnlyList<PageRef> pages, AssembleOptions options, FormSavePlan plan, FormFieldValueStore values, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        // Flattening burns in what the display documents show: they get the values of this snapshot first.
        var formSources = plan.Mode == FormSaveMode.Flatten
            ? pages.Select(p => p.SourceId).Distinct().Where(id => options.FormModelOf?.Invoke(id) is { HasFields: true }).ToHashSet()
            : new HashSet<int>();
        using var sources = new ImportSources(_sources, options.FormModelOf);
        foreach (var id in formSources)
        {
            sources.Get(id).ApplyFormValues(values, id);
        }

        FpdfDocumentT destination;
        lock (PdfiumLibrary.Sync)
        {
            destination = fpdf_edit.FPDF_CreateNewDocument();
            if (destination is null || destination.__Instance == IntPtr.Zero)
            {
                throw new InvalidOperationException("PDFium konnte kein neues Dokument anlegen.");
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
                if (formSources.Contains(pages[i].SourceId) && options.FormModelOf!(pages[i].SourceId)!.HasWidgetsOn(pages[i].SourcePageIndex))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    PdfiumFlattener.FlattenWidgets(destination, i);
                }
            }

            FinishAndSave(destination, pages, options, target, progress, removeSecurity: false, cancellationToken);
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
    private void AssembleFromWorkingCopy(IReadOnlyList<PageRef> pages, AssembleOptions options, int formSourceId, FormFieldValueStore values, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var formSource = _sources.Get(formSourceId);
        var model = options.FormModelOf?.Invoke(formSourceId);
        using var info = new FPDF_FORMFILLINFO { Version = 1 };
        using var sources = new ImportSources(_sources, options.FormModelOf);
        using var copy = formSource.Document.OpenWorkingCopy(); // closed last, after its form environment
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
                for (var i = formSource.Document.PageCount - 1; i >= 0; i--)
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
                    foreach (var (name, value) in values.EditedOf(formSourceId))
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

            FinishAndSave(destination, pages, options, target, progress, removeSecurity: true, cancellationToken);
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
    private void ImportGroups(ImportSources sources, FpdfDocumentT destination, IReadOnlyList<PageRef> pages, IEnumerable<int> positions, List<int> destinationOrder, IProgress<double>? progress, CancellationToken cancellationToken)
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
                    throw new IOException($"Die Seiten aus „{_sources.Get(group.Key).DisplayName}“ konnten nicht übernommen werden.");
                }
            }

            destinationOrder.AddRange(groupPositions);
            imported += groupPositions.Length;
            progress?.Report(0.6 * imported / pages.Count);
        }
    }

    /// <summary>Rotation, annotations, writing (shared by both paths).</summary>
    private static void FinishAndSave(FpdfDocumentT destination, IReadOnlyList<PageRef> pages, AssembleOptions options, Stream target, IProgress<double>? progress, bool removeSecurity, CancellationToken cancellationToken)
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
        if (options.AnnotationsOf is not null)
        {
            WriteAnnotations(destination, pages, options.AnnotationsOf, cancellationToken);
        }

        progress?.Report(0.8);

        // 4. Write.
        lock (PdfiumLibrary.Sync)
        {
            PdfiumStreamWriter.Save(destination, target, removeSecurity, cancellationToken);
        }

        progress?.Report(1);
    }

    /// <summary>
    /// The source documents of one assembly, opened in this process when their first page is imported and closed at the end
    /// (one of the exceptions of decision 167; documents the app made itself are open here anyway).
    /// </summary>
    private sealed class ImportSources(PdfiumSources sources, Func<int, FormModel?>? modelOf) : IDisposable
    {
        private readonly Dictionary<int, ImportSource> _open = new();

        public PdfiumDocument Get(int sourceId)
        {
            if (!_open.TryGetValue(sourceId, out var source))
            {
                _open[sourceId] = source = sources.Get(sourceId).Document.OpenForImport(modelOf?.Invoke(sourceId));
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
                    throw new IOException("PDFium konnte die Seitenreihenfolge nicht herstellen.");
                }
            }

            current.RemoveAt(from);
            current.Insert(target, target);
        }
    }

    /// <summary>
    /// Writes the managed annotations of every page into the assembled document. Annotations are in page coordinates of
    /// the source page at rotation 0 (own /Rotate only); the assembled page has /Rotate = own + user rotation, so the
    /// page matrix is taken with the user rotation turned back (FPDF_PageToDevice adds its rotation to /Rotate).
    /// </summary>
    private static void WriteAnnotations(FpdfDocumentT destination, IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?> annotationsOf, CancellationToken cancellationToken)
    {
        var written = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            var managed = annotationsOf(pages[i]);
            if (managed is null)
            {
                continue; // never taken over: the imported page keeps the annotations of its source
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (PdfiumLibrary.Sync)
            {
                var page = fpdfview.FPDF_LoadPage(destination, i);
                if (page is null || page.__Instance == IntPtr.Zero)
                {
                    throw new IOException($"Seite {i + 1} konnte nicht geladen werden.");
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
                    PdfiumAnnotations.Replace(page, managed, pageToUser, ownRotation);
                    if (managed.Count > 0)
                    {
                        PdfiumAnnotations.GenerateAppearances(page);
                        written += managed.Count;
                    }
                }
                finally
                {
                    fpdfview.FPDF_ClosePage(page);
                }
            }
        }

        if (written > 0)
        {
            AppLog.Info(LogCategory.General, $"assemble: {written} annotation(s) written");
        }
    }

    private static void Rotate(FpdfDocumentT destination, int pageIndex, int quarterTurns)
    {
        lock (PdfiumLibrary.Sync)
        {
            var page = fpdfview.FPDF_LoadPage(destination, pageIndex);
            if (page is null || page.__Instance == IntPtr.Zero)
            {
                throw new IOException($"Seite {pageIndex + 1} konnte nicht gedreht werden.");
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
