using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;

namespace PdfViewer.Core.Documents;

/// <summary>
/// What is written besides the pages (snapshots taken when the save or export started).
/// </summary>
/// <param name="AnnotationsOf">
/// Managed annotations of a page (page coordinates), or null if the viewer never took over the page's annotations:
/// then the page keeps the annotations of its source unchanged. For managed pages, Highlight, Ink and supported FreeText
/// annotations of the source are replaced by the given ones; other annotation types (links, forms, notes) are kept.
/// </param>
/// <param name="FormValues">Edited form values (null: the forms stay as in the files).</param>
/// <param name="FormModelOf">Form model of a source (null: no forms are handled).</param>
/// <param name="FlattenForms">The setting "Formular beim Speichern flachklopfen".</param>
public sealed record AssembleOptions(
    Func<PageRef, PageAnnotations?>? AnnotationsOf = null,
    FormFieldValueStore? FormValues = null,
    Func<int, FormModel?>? FormModelOf = null,
    bool FlattenForms = false);

/// <summary>
/// Writes a new PDF that consists of exactly the given pages, in this order, with their rotation. Page content and
/// the text layer are copied (no rasterizing). Implemented outside Core (PDFium); used for saving and for exporting
/// selected pages.
/// </summary>
public interface IPdfAssembler
{
    /// <param name="pages">Pages of the result (at least one); the same source page may appear several times.</param>
    /// <param name="target">Stream the PDF is written to (not closed).</param>
    /// <param name="progress">Receives values from 0 to 1; may be null.</param>
    /// <param name="cancellationToken">Cancels between steps and while writing; the target then holds an incomplete file.</param>
    void Assemble(IReadOnlyList<PageRef> pages, Stream target, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="Assemble(IReadOnlyList{PageRef}, Stream, IProgress{double}?, CancellationToken)"/>, and writes
    /// the annotations managed by the viewer as real PDF annotations (Highlight, Ink, FreeText) in the same pass.
    /// </summary>
    void Assemble(IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?>? annotationsOf, Stream target, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// The complete pass: pages, rotation, annotations and form values (decision 43: the form stays fillable where
    /// possible, else the widgets are flattened). Returns what happened to the forms.
    /// </summary>
    FormSavePlan Assemble(IReadOnlyList<PageRef> pages, AssembleOptions options, Stream target, IProgress<double>? progress, CancellationToken cancellationToken);
}
