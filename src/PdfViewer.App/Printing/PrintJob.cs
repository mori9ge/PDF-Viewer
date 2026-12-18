using System.Diagnostics;
using System.IO;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Core.Printing;
using PdfViewer.Pdfium;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>Progress of a print job for the progress dialog.</summary>
internal sealed record PrintProgress(string Text, double Fraction);

/// <summary>
/// One print job (H4), independent of the document once it is assembled:
/// <list type="number">
/// <item><see cref="Create"/> (UI thread): a snapshot of the pages to print, their sizes and the annotations and form
/// values (the immutable stores of this moment); the job name.</item>
/// <item><see cref="Assemble"/> (background): the temporary print PDF of only these pages (decision 52), opened for
/// printing. Only this step reads the document's sources; the caller keeps them unchanged meanwhile.</item>
/// <item><see cref="BuildPlan"/> and <see cref="RenderSide"/> (print thread): the sides of the plan, each rendered into
/// the printer DC as vectors or in raster bands, one page loaded at a time.</item>
/// <item><see cref="Dispose"/>: closes the print PDF and deletes its folder, also after cancellation and errors.</item>
/// </list>
/// </summary>
internal sealed class PrintJob : IDisposable
{
    /// <summary>Largest raster band in bytes (H4.4: memory stays bounded however large the page is).</summary>
    public const int MaxBandBytes = 8 * 1024 * 1024;

    private readonly IPdfAssembler _assembler;
    private readonly AssembleOptions _options;
    private readonly AppTempFolder? _temp;
    private readonly bool _encrypt;
    private PrintTempFile? _file;
    private PdfiumPrintDocument? _document;
    private int _disposed;

    private PrintJob(IPdfAssembler assembler, AssembleOptions options, AppTempFolder? temp, bool encrypt, PrintJobSettings settings, PrinterCapabilities capabilities, IReadOnlyList<PageRef> pages, IReadOnlyList<SizeD> pageSizes, string name)
    {
        _assembler = assembler;
        _options = options;
        _temp = temp;
        _encrypt = encrypt;
        Settings = settings;
        Capabilities = capabilities;
        Pages = pages;
        PageSizes = pageSizes;
        Name = name;
    }

    public PrintJobSettings Settings { get; }

    public PrinterCapabilities Capabilities { get; }

    /// <summary>Pages in print order (a snapshot of the page list).</summary>
    public IReadOnlyList<PageRef> Pages { get; }

    /// <summary>Display sizes of <see cref="Pages"/> (points, after the user's rotation).</summary>
    public IReadOnlyList<SizeD> PageSizes { get; }

    /// <summary>Name in the Windows print queue.</summary>
    public string Name { get; }

    /// <summary>The temporary print PDF (null before <see cref="Assemble"/> and after <see cref="Dispose"/>).</summary>
    public string? TempPath => _file?.Path;

    /// <summary>The one-time password of an encrypted print PDF (tests only; never logged).</summary>
    internal string? TempPassword => _file?.Password;

    /// <summary>Folder of the print PDF; stays set after <see cref="Dispose"/> (tests check that it is gone).</summary>
    public string? TempFolder { get; private set; }

    public PrintPlan? Plan { get; private set; }

    /// <summary>Snapshot of what to print (UI thread). Throws <see cref="InvalidOperationException"/> with a German message for an invalid range.</summary>
    /// <param name="temp">Temp folder (null: the application's).</param>
    public static PrintJob Create(DocumentSession session, PrintJobSettings settings, PrinterCapabilities capabilities, int currentPage, IReadOnlyList<int> selectedPages, AppTempFolder? temp = null)
    {
        var pages = session.Model.Pages;
        var selection = settings.Selection.Resolve(pages.Count, currentPage, selectedPages);
        if (!selection.IsValid)
        {
            throw new InvalidOperationException(selection.Error);
        }

        var sizes = selection.PageIndices.Select(i => session.PageSizes[i]).ToList();
        var name = PrintJobName.Format(Path.GetFileName(session.FilePath), selection.PageNumbers, pages.Count);
        // Protected sources: the print PDF in the temp folder is encrypted (decision 115).
        return new PrintJob(new PdfiumAssembler(session.Sources), PrintAssembly.OptionsFor(session, settings.Annotations), temp, session.Protection.IsProtected, settings, capabilities, selection.ToPageRefs(pages), sizes, name);
    }

    /// <summary>Background: assembles and opens the print PDF.</summary>
    public void Assemble(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        _file = PrintAssembly.Create(_assembler, Pages, _options, _temp, _encrypt, progress, cancellationToken);
        TempFolder = _file.Folder;
        _document = PdfiumPrintDocument.Open(_file.Path, _file.Password);
        if (_document.PageCount != Pages.Count)
        {
            throw new IOException($"Die Druckdatei hat {_document.PageCount} statt {Pages.Count} Seiten.");
        }
    }

    /// <summary>Builds the sides with the sheets the printer reports for portrait and landscape.</summary>
    public PrintPlan BuildPlan(Func<bool, PrintSheet> sheetFor) =>
        Plan = PrintPlanner.Build(PageSizes, Settings.PlanOptions(Capabilities), sheetFor);

    /// <summary>
    /// Renders one side into a printer page DC. The DC's own paper and printable area win: if they differ from the
    /// planned sheet (the driver chose another paper), the side is placed again on it.
    /// </summary>
    public void RenderSide(PrintSide side, IntPtr hdc, CancellationToken cancellationToken)
    {
        var document = _document ?? throw new InvalidOperationException("Die Druckdatei ist nicht zusammengesetzt.");
        if (side.IsBlank)
        {
            return;
        }

        var geometry = PrinterCatalog.ReadGeometry(hdc);
        var actual = PrinterCatalog.ReadSheet(hdc);
        if (Differs(side.Sheet, actual))
        {
            AppLog.Info(LogCategory.General, $"print: printer reports {actual} instead of {side.Sheet}; side placed again");
            side = PrintPlanner.PlaceSide(side.Pages.Select(p => p.Position).ToList(), PageSizes, side.Landscape, actual, Settings.PlanOptions(Capabilities));
        }

        var options = (Settings.Annotations ? PrintRenderOptions.Annotations : PrintRenderOptions.None)
            | (Settings.Color || !Capabilities.SupportsColor ? PrintRenderOptions.None : PrintRenderOptions.Grayscale);
        foreach (var printed in side.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var placement = printed.Placement;
            var (x, y, w, h) = geometry.ToDevice(placement.Bounds);
            var (cx, cy, cw, ch) = geometry.ToDevice(placement.Clip);
            using var page = document.LoadPage(printed.Position);
            var saved = GdiNative.SaveDC(hdc);
            try
            {
                _ = GdiNative.IntersectClipRect(hdc, cx, cy, cx + cw, cy + ch);
                if (Settings.AsImage)
                {
                    RenderBands(page, hdc, (x, y, w, h), placement, geometry, options, cancellationToken);
                }
                else
                {
                    page.RenderToDevice(hdc, x, y, w, h, placement.QuarterTurns, options);
                }
            }
            finally
            {
                GdiNative.RestoreDC(hdc, saved);
            }

            if (side.Frames)
            {
                GdiNative.DrawFrame(hdc, x, y, x + w, y + h, geometry.DpiX / 150);
            }
        }
    }

    /// <summary>
    /// "Als Bild drucken": the page at the chosen resolution (at most the printer's) in horizontal bands of at most
    /// <see cref="MaxBandBytes"/>, each sent and released before the next one is rendered.
    /// </summary>
    private void RenderBands(PdfiumPrintDocument.PrintPage page, IntPtr hdc, (int X, int Y, int W, int H) target, PagePlacement placement, DeviceGeometry geometry, PrintRenderOptions options, CancellationToken cancellationToken)
    {
        var dpi = Math.Min(PrintQuality.Normalize(Settings.QualityDpi), geometry.DpiX);
        var pixelWidth = Math.Max(1, (int)Math.Round(placement.Bounds.Width / 72 * dpi));
        var pixelHeight = Math.Max(1, (int)Math.Round(placement.Bounds.Height / 72 * dpi));
        var bandHeight = Math.Clamp(MaxBandBytes / (pixelWidth * 4), 16, pixelHeight);
        for (var top = 0; top < pixelHeight; top += bandHeight)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = Math.Min(bandHeight, pixelHeight - top);
            using var band = page.RenderBand(pixelWidth, pixelHeight, placement.QuarterTurns, top, rows, options, cancellationToken);
            var y0 = target.Y + (int)((long)top * target.H / pixelHeight);
            var y1 = target.Y + (int)((long)(top + rows) * target.H / pixelHeight);
            GdiNative.DrawBand(hdc, target.X, y0, target.W, Math.Max(1, y1 - y0), band.Pixels, pixelWidth, rows);
        }
    }

    private static bool Differs(PrintSheet planned, PrintSheet actual)
    {
        const double tolerance = 1.5; // points
        return Math.Abs(planned.Paper.Width - actual.Paper.Width) > tolerance
            || Math.Abs(planned.Paper.Height - actual.Paper.Height) > tolerance
            || Math.Abs(planned.Imageable.X - actual.Imageable.X) > tolerance
            || Math.Abs(planned.Imageable.Y - actual.Imageable.Y) > tolerance
            || Math.Abs(planned.Imageable.Width - actual.Imageable.Width) > tolerance
            || Math.Abs(planned.Imageable.Height - actual.Imageable.Height) > tolerance;
    }

    /// <summary>Closes the print PDF and deletes its folder (idempotent, any thread).</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _document?.Dispose();
        _document = null;
        _file?.Dispose();
        _file = null;
    }
}
