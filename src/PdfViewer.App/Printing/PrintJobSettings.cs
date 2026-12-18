using PdfViewer.Core.Printing;

namespace PdfViewer.App.Printing;

/// <summary>Raster quality of "Als Bild drucken".</summary>
internal static class PrintQuality
{
    public const int Draft = 150;
    public const int Standard = 300;
    public const int High = 600;

    public static int Normalize(int dpi) => dpi switch
    {
        <= Draft => Draft,
        >= High => High,
        _ => Standard,
    };
}

/// <summary>
/// Everything the print dialog decided, as one immutable snapshot that the print job runs with.
/// </summary>
/// <param name="PrinterName">Windows printer name.</param>
/// <param name="Paper">Paper of the job (null: the driver's default).</param>
/// <param name="Orientation">Automatic (per page), portrait or landscape.</param>
/// <param name="Duplex">One-sided or two-sided (only if the driver can).</param>
/// <param name="Color">Color (false: grayscale; only if the driver supports color).</param>
/// <param name="Copies">1..999.</param>
/// <param name="Collate">Sort the copies.</param>
/// <param name="Selection">Page range, odd/even, reversed.</param>
/// <param name="Layout">Scaling, centering, orientation for the layout calculator.</param>
/// <param name="Annotations">Print highlights, ink, text boxes and form values.</param>
/// <param name="AsImage">Raster path in bands instead of vector output.</param>
/// <param name="QualityDpi">Raster resolution (150, 300, 600; at most the printer resolution).</param>
/// <param name="PagesPerSheet">N-up: 1, 2, 4, 6, 9.</param>
/// <param name="NUp">Order, gap and frames of N-up sides.</param>
/// <param name="DevMode">The driver's DEVMODE after "Druckereinstellungen…" (null: driver defaults).</param>
/// <param name="OutputFile">Print to a file (tests with "Microsoft Print to PDF"); null for the normal case.</param>
internal sealed record PrintJobSettings(
    string PrinterName,
    PrinterPaper? Paper,
    PrintOrientation Orientation,
    PrintDuplex Duplex,
    bool Color,
    int Copies,
    bool Collate,
    PrintSelection Selection,
    PrintLayoutOptions Layout,
    bool Annotations,
    bool AsImage,
    int QualityDpi,
    int PagesPerSheet = 1,
    NUpOptions? NUp = null,
    byte[]? DevMode = null,
    string? OutputFile = null)
{
    /// <summary>
    /// The driver makes the copies if it can make that many and, for sorted copies, can collate; otherwise the job
    /// repeats the pages itself (<see cref="PrintCopies"/>).
    /// </summary>
    public bool CopiesByDriver(PrinterCapabilities capabilities) =>
        Copies <= 1 || (Copies <= capabilities.MaximumCopies && (!Collate || capabilities.CanCollate));

    /// <summary>Options of the plan for the preview and the job.</summary>
    public PrintPlanOptions PlanOptions(PrinterCapabilities capabilities) => new(
        Layout,
        Copies,
        Collate,
        Duplex != PrintDuplex.None,
        CopiesByDriver(capabilities),
        PagesPerSheet,
        NUp);
}
