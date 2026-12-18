using System.Drawing.Printing;
using PdfViewer.Core.Printing;

namespace PdfViewer.App.Printing;

/// <summary>
/// Runs a print job (H4). This part maps the dialog's choices onto the driver settings
/// (<c>System.Drawing.Printing</c>, DEVMODE): the driver's own dialog settings first, the dialog's options on top.
/// </summary>
internal static partial class PrintJobRunner
{
    /// <summary>
    /// Printer settings for a job: DEVMODE of "Druckereinstellungen…", then paper, orientation, duplex (DMDUP_VERTICAL =
    /// long edge, DMDUP_HORIZONTAL = short edge), color, copies and collation (only if the driver makes the copies;
    /// otherwise 1 copy and the plan repeats the pages).
    /// </summary>
    public static PrinterSettings CreatePrinterSettings(PrintJobSettings settings, PrinterCapabilities caps, bool landscape)
    {
        var printer = new PrinterSettings { PrinterName = settings.PrinterName };
        PrintDevMode.Apply(printer, settings.DevMode);
        var copiesByDriver = settings.CopiesByDriver(caps);
        printer.Copies = (short)(copiesByDriver ? Math.Clamp(settings.Copies, 1, PrintCopies.MaxCopies) : 1);
        printer.Collate = copiesByDriver && settings.Collate;
        if (caps.CanDuplex)
        {
            printer.Duplex = settings.Duplex switch
            {
                PrintDuplex.LongEdge => Duplex.Vertical,
                PrintDuplex.ShortEdge => Duplex.Horizontal,
                _ => Duplex.Simplex,
            };
        }

        if (settings.OutputFile is { } file)
        {
            printer.PrintToFile = true;
            printer.PrintFileName = file;
        }

        ApplyPage(printer.DefaultPageSettings, printer, settings, caps, landscape);
        return printer;
    }

    /// <summary>Paper, orientation and color of one page (also used per page in QueryPageSettings).</summary>
    public static void ApplyPage(PageSettings page, PrinterSettings printer, PrintJobSettings settings, PrinterCapabilities caps, bool landscape)
    {
        if (settings.Paper is { } paper && PrinterCatalog.FindPaperSize(printer, paper) is { } size)
        {
            page.PaperSize = size;
        }

        page.Landscape = landscape && caps.CanLandscape;
        if (caps.SupportsColor)
        {
            page.Color = settings.Color;
        }
    }
}
