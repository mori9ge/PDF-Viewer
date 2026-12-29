using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>What a worker puts together, decided by <see cref="PdfiumAssembler"/>: a file (decision 171) or the pages of a print job (decision 175).</summary>
/// <param name="Sources">The documents the pages come from.</param>
/// <param name="Pages">At least one.</param>
/// <param name="Annotations">See <see cref="PageAssembly.Run"/>.</param>
/// <param name="BaseSource">See <see cref="PageAssembly.Run"/>.</param>
/// <param name="FlattenForms">See <see cref="PageAssembly.Run"/>.</param>
/// <param name="HandlesForm">Whether the form of a source is written: its fields and values are handed over.</param>
/// <param name="Values">The edited values.</param>
internal sealed record AssemblyInput(
    IReadOnlyList<PdfSource> Sources, IReadOnlyList<PageRef> Pages, IReadOnlyList<IReadOnlyList<AnnotationEdit>?>? Annotations, int? BaseSource, bool FlattenForms,
    Func<int, bool> HandlesForm, FormFieldValueStore Values);
