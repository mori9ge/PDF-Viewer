using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Annotations;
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
        var (plan, input) = Decide(pages, options);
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
        var (plan, input) = Decide(pages, options);
        var print = SandboxedPrint.Prepare(input, progress, cancellation);
        AppLog.Info(LogCategory.General, $"print: {pages.Count} pages put together (worker), forms {plan.Mode}, {sw.ElapsedMilliseconds} ms");
        return print;
    }

    /// <summary>What the app decides itself.</summary>
    private (FormSavePlan Plan, AssemblyInput Input) Decide(IReadOnlyList<PageRef> pages, AssembleOptions options)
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
        var annotations = options.AnnotationsOf is { } annotationsOf ? pages.Select(annotationsOf).ToArray() : null;
        var values = options.FormValues ?? FormFieldValueStore.Empty;
        var sources = pages.Select(p => p.SourceId).Distinct().Select(_sources.Get).ToList();
        return (plan, new AssemblyInput(sources, pages, annotations, baseSource, plan.Mode == FormSaveMode.Flatten, id => options.FormModelOf?.Invoke(id) is { HasFields: true }, values));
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

        public ImportSource OpenForImport() => new(document, isOwner: false);

        public WorkingCopy OpenWorkingCopy() => document.OpenWorkingCopy();
    }
}
