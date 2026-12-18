namespace PdfViewer.Core.Forms;

/// <summary>
/// What a render worker needs to draw the form fields of a source document in a defined state: the value snapshot the
/// tile was requested for and whether fields are highlighted.
/// </summary>
/// <param name="SourceId">Source document the values are applied to.</param>
/// <param name="Values">Form value snapshot (only the entries of <paramref name="SourceId"/> are used).</param>
/// <param name="HighlightFields">Draw the light blue field highlight.</param>
public sealed record FormRenderState(int SourceId, FormFieldValueStore Values, bool HighlightFields);
