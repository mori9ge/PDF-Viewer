using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Archive;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.Pdfium;

/// <summary>
/// Writes a new PDF from pages of an editing session (decision 171). Here is what the app decides itself: what happens to the forms
/// (<see cref="FormSavePlanner"/>), whether a whole document keeps its structure, and which annotations a page gets. PDFium puts the
/// pages together (<see cref="PageAssembly"/>) in a worker process that lives only for this file (<see cref="SandboxedAssembly"/>).
/// <para>
/// In this process only if every page comes from a <see cref="PdfiumDocument"/>, i.e. from pixels the app wrote itself (images as
/// pages) or, in tests, from files opened that way on purpose. A <see cref="SandboxedDocument"/> cannot be opened here at all: there
/// is no other way if the worker does not start.
/// </para>
/// The caller must keep the source documents open until assembling returns.
/// </summary>
public sealed class PdfiumAssembler : IPdfAssembler
{
    private readonly PdfiumSources _sources;

    public PdfiumAssembler(PdfiumSources sources) => _sources = sources;

    public void Assemble(IReadOnlyList<PageRef> pages, Stream target, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Assemble(pages, new AssembleOptions(), target, progress, cancellationToken);

    public void Assemble(IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?>? annotationsOf, Stream target, IProgress<double>? progress, CancellationToken cancellationToken) =>
        Assemble(pages, new AssembleOptions(annotationsOf), target, progress, cancellationToken);

    /// <exception cref="WritingFailedException">The worker could not write the file; <paramref name="target"/> holds an incomplete one.</exception>
    public FormSavePlan Assemble(IReadOnlyList<PageRef> pages, AssembleOptions options, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var (plan, input) = Decide(pages, options, AnnotationEdit.ForSaving);
        var ownPagesOnly = input.Sources.All(s => s.Document is PdfiumDocument);
        if (ownPagesOnly)
        {
            PageAssembly.Run(
                input.Sources.ToDictionary(s => s.Id, IAssemblySource (s) => new OwnSource((PdfiumDocument)s.Document, options.FormModelOf?.Invoke(s.Id), input.Values)),
                pages, input.Annotations, input.BaseSource, input.FlattenForms, target, progress, cancellationToken);
        }
        else
        {
            SandboxedAssembly.Run(input, target, progress, cancellationToken);
        }

        AppLog.Info(LogCategory.General, $"assemble: {pages.Count} pages{(ownPagesOnly ? string.Empty : " (worker)")}, forms {plan.Mode}{(plan.Reason is null ? string.Empty : $" ({plan.Reason})")}, {sw.ElapsedMilliseconds} ms");
        return plan;
    }

    /// <summary>
    /// Puts pages together for printing (decision 175): always in a worker, also pages the app made from images, because the same worker
    /// draws them afterwards. The source documents must stay open until this returns.
    /// </summary>
    /// <param name="cancellation">Ends the worker, also after this has returned.</param>
    /// <exception cref="PrintingFailedException">The worker could not do it.</exception>
    internal SandboxedPrint PreparePrint(IReadOnlyList<PageRef> pages, AssembleOptions options, IProgress<double>? progress, CancellationToken cancellation)
    {
        var sw = Stopwatch.StartNew();
        var (plan, input) = Decide(pages, options, AnnotationEdit.ForPrinting);
        var print = SandboxedPrint.Prepare(input, progress, cancellation);
        AppLog.Info(LogCategory.General, $"print: {pages.Count} pages put together (worker), forms {plan.Mode}, {sw.ElapsedMilliseconds} ms");
        return print;
    }

    /// <summary>
    /// Writes the pages as PDF/A-2b (decision 190), always in a worker. The conversion burns in the form fields itself, so a whole document
    /// keeps bookmarks and targets of links.
    /// </summary>
    /// <param name="asPictures">Every page becomes a picture (decision 191).</param>
    /// <returns>What was changed; with a blocked finding (<see cref="ArchivePolicy.Decide"/>) <paramref name="target"/> stays empty.</returns>
    /// <exception cref="WritingFailedException">The worker could not write the file.</exception>
    public IReadOnlyList<ArchiveFinding> AssembleArchive(IReadOnlyList<PageRef> pages, AssembleOptions options, bool asPictures, Stream target, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var (plan, input) = Decide(pages, options with { FlattenForms = asPictures }, AnnotationEdit.ForSaving);
        var findings = SandboxedAssembly.RunArchive(input, target, asPictures, progress, cancellationToken).ToList();
        if (!asPictures)
        {
            // What putting the pages together already took away, before the conversion saw them.
            if (input.Sources.Any(s => s.Document is SandboxedDocument && s.Id != input.BaseSource))
            {
                findings.Add(new ArchiveFinding(ArchiveIssue.Rearranged, 1));
            }

            var fields = plan.Mode == FormSaveMode.Flatten ? input.Sources.Sum(s => options.FormModelOf?.Invoke(s.Id)?.Fields.Count ?? 0) : 0;
            if (fields > 0 && !findings.Exists(f => f.Issue == ArchiveIssue.FormFields))
            {
                findings.Add(new ArchiveFinding(ArchiveIssue.FormFields, fields));
            }
        }

        AppLog.Info(LogCategory.General, $"archive: {pages.Count} pages (worker){(asPictures ? " as pictures" : string.Empty)}, {string.Join(", ", findings.Select(f => f.Issue))}, {sw.ElapsedMilliseconds} ms");
        return findings;
    }

    /// <summary>The violations of PDF/A-2b in a file this app has written (decision 192), found by a worker of its own.</summary>
    /// <exception cref="WritingFailedException">The check did not come to an end.</exception>
    public static IReadOnlyList<ArchiveFinding> CheckArchive(ISourceDocument file, IProgress<double>? progress, CancellationToken cancellationToken) =>
        SandboxedAssembly.CheckArchive(new PdfSource(0, file, string.Empty, null), progress, cancellationToken);

    /// <summary>What the app decides itself.</summary>
    /// <param name="editsOf">What has to be changed about the annotations a page has in its file (decision 183).</param>
    private (FormSavePlan Plan, AssemblyInput Input) Decide(IReadOnlyList<PageRef> pages, AssembleOptions options, Func<PageAnnotations, IReadOnlyList<AnnotationEdit>> editsOf)
    {
        if (pages.Count == 0)
        {
            throw new ArgumentException("Ein PDF braucht mindestens eine Seite.", nameof(pages));
        }

        var plan = options.FormModelOf is null ? FormSavePlan.NoForms : FormSavePlanner.Plan(pages, options.FormModelOf, options.FlattenForms);
        var baseSource = plan.Mode switch
        {
            FormSaveMode.Preserve => plan.FormSourceId,
            FormSaveMode.None => WholeSourceWithoutForm(pages),
            _ => null,
        };
        var annotations = options.AnnotationsOf is { } annotationsOf ? EditsOf(pages, annotationsOf, editsOf) : null;
        var values = options.FormValues ?? FormFieldValueStore.Empty;
        var sources = pages.Select(p => p.SourceId).Distinct().Select(_sources.Get).ToList();
        return (plan, new AssemblyInput(sources, pages, annotations, baseSource, plan.Mode == FormSaveMode.Flatten, id => options.FormModelOf?.Invoke(id) is { HasFields: true }, values));
    }

    /// <summary>Per page its changes, one list for all copies of a page; null: nothing to change, or the page was never loaded.</summary>
    private static IReadOnlyList<AnnotationEdit>?[] EditsOf(IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?> annotationsOf, Func<PageAnnotations, IReadOnlyList<AnnotationEdit>> editsOf)
    {
        var known = new Dictionary<PageAnnotations, IReadOnlyList<AnnotationEdit>>(ReferenceEqualityComparer.Instance);
        return pages.Select(page =>
        {
            if (annotationsOf(page) is not { } annotations)
            {
                return null;
            }

            if (!known.TryGetValue(annotations, out var edits))
            {
                known.Add(annotations, edits = editsOf(annotations));
            }

            return edits.Count == 0 ? null : edits;
        }).ToArray();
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

    /// <summary>A document open in this process anyway: pages the app made from images.</summary>
    private sealed class OwnSource(PdfiumDocument document, FormModel? model, FormFieldValueStore values) : IAssemblySource
    {
        public FormModel? Model => model;

        public FormFieldValueStore Values => values;

        /// <summary>A second document if annotations were taken over from this one: the edits refer to those of the file.</summary>
        public ImportSource OpenForImport()
        {
            if (!document.HasTakenOverAnnotations)
            {
                return new ImportSource(document, isOwner: false);
            }

            var copy = document.OpenAgain();
            if (model is not null)
            {
                copy.UseFormModel(model);
            }

            return new ImportSource(copy, isOwner: true);
        }

        public WorkingCopy OpenWorkingCopy() => document.OpenWorkingCopy();
    }
}
