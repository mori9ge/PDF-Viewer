namespace PdfViewer.Pdfium;

/// <summary>How a tile is rendered: for the view, or like the printer does (print preview, decision 53).</summary>
public enum TileRenderMode
{
    /// <summary>The viewer: every annotation with an appearance, form fields with the field highlight as requested.</summary>
    Display,

    /// <summary>Print preview: annotations and fields by their print flag (<c>FPDF_PRINTING</c>).</summary>
    Print,

    /// <summary>Print preview with "Anmerkungen mitdrucken" off: page content only, no annotations, no form fields.</summary>
    PrintWithoutAnnotations,
}
