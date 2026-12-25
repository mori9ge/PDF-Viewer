using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;

namespace PdfViewer.App.Printing;

/// <summary>What of a document is printed besides its pages.</summary>
internal static class PrintAssembly
{
    /// <summary>
    /// With annotations, the same snapshot a save writes, with the form fields always flattened (their current appearance becomes page
    /// content, never the field highlight of the view); without annotations, nothing (the pages are then also drawn without them).
    /// Call <see cref="DocumentSession.WhenFormModelsLoadedAsync"/> first.
    /// </summary>
    public static AssembleOptions OptionsFor(DocumentSession session, bool annotations) =>
        annotations ? session.ExportOptions(flattenForms: true) : new AssembleOptions();
}
