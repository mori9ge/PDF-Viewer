namespace PdfViewer.Core.Printing;

/// <summary>Duplex choice of the print dialog (stored per printer in the settings).</summary>
public enum PrintDuplex
{
    None,

    /// <summary>Binding on the long edge (System.Drawing: Duplex.Vertical for portrait).</summary>
    LongEdge,

    /// <summary>Binding on the short edge (Duplex.Horizontal).</summary>
    ShortEdge,
}
