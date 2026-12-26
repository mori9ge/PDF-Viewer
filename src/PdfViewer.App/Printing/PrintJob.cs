using System.Diagnostics;
using System.IO;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>Progress of a print job for the progress dialog.</summary>
internal sealed record PrintProgress(string Text, double Fraction);

/// <summary>
/// One print job (H4), independent of the document once it is assembled:
/// <list type="number">
/// <item><see cref="Create"/> (UI thread): a snapshot of the pages to print, their sizes and the annotations and form
/// values (the immutable stores of this moment); the job name.</item>
/// <item><see cref="Assemble"/> (background): a print worker puts only these pages together and keeps them in its memory
/// (decision 175). Only this step reads the document's sources; the caller keeps them unchanged meanwhile.</item>
/// <item><see cref="BuildPlan"/> and <see cref="RenderSide"/> (print thread): the sides of the plan, each page drawn by
/// the worker, checked and then put on the printer DC as vectors or in raster bands, one at a time.</item>
/// <item><see cref="Dispose"/>: ends the worker, also after cancellation and errors. There is no print file on the disk.</item>
/// </list>
/// </summary>
internal sealed class PrintJob : IDisposable
{
    /// <summary>Largest raster band in bytes (H4.4: memory stays bounded however large the page is).</summary>
    public const int MaxBandBytes = 8 * 1024 * 1024;

    private readonly PdfiumAssembler _assembler;
    private readonly AssembleOptions _options;
    private SandboxedPrint? _print;
    private int _disposed;

    private PrintJob(PdfiumAssembler assembler, AssembleOptions options, PrintJobSettings settings, PrinterCapabilities capabilities, IReadOnlyList<PageRef> pages, IReadOnlyList<SizeD> pageSizes, string name)
    {
        _assembler = assembler;
        _options = options;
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

    public PrintPlan? Plan { get; private set; }

    /// <summary>Snapshot of what to print (UI thread). Throws <see cref="InvalidOperationException"/> with a German message for an invalid range.</summary>
    public static PrintJob Create(DocumentSession session, PrintJobSettings settings, PrinterCapabilities capabilities, int currentPage, IReadOnlyList<int> selectedPages)
    {
        var pages = session.Model.Pages;
        var selection = settings.Selection.Resolve(pages.Count, currentPage, selectedPages);
        if (!selection.IsValid)
        {
            throw new InvalidOperationException(selection.Error);
        }

        var sizes = selection.PageIndices.Select(i => session.PageSizes[i]).ToList();
        var name = PrintJobName.Format(Path.GetFileName(session.FilePath), selection.PageNumbers, pages.Count);
        return new PrintJob(new PdfiumAssembler(session.Sources), PrintAssembly.OptionsFor(session, settings.Annotations), settings, capabilities, selection.ToPageRefs(pages), sizes, name);
    }

    /// <summary>Background: starts the print worker, which puts the pages together. <paramref name="cancellationToken"/> ends it at any time until <see cref="Dispose"/>.</summary>
    /// <exception cref="PrintingFailedException">The worker could not do it.</exception>
    public void Assemble(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        _print = _assembler.PreparePrint(Pages, _options, progress, cancellationToken);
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
        var print = _print ?? throw new InvalidOperationException("Die Seiten sind noch nicht zusammengesetzt.");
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

        var grayscale = !Settings.Color && Capabilities.SupportsColor;
        foreach (var printed in side.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var placement = printed.Placement;
            var (x, y, w, h) = geometry.ToDevice(placement.Bounds);
            var (cx, cy, cw, ch) = geometry.ToDevice(placement.Clip);
            var turns = ((placement.QuarterTurns % 4) + 4) % 4;

            // Drawn and checked completely before anything of it reaches the printer. Null: as a picture, chosen by the user or because the
            // page cannot be drawn with the pens of Windows.
            var recording = Settings.AsImage
                ? null
                : print.RecordPage(printed.Position, new PrintTarget(geometry.Width, geometry.Height, x, y, w, h, cx, cy, cw, ch, turns), Settings.Annotations);
            if (recording is null && !Settings.AsImage)
            {
                AppLog.Info(LogCategory.General, "print: a page is not drawable as vectors, rendered instead");
            }

            using var player = new RecordingPlayer(hdc); // disposed after RestoreDC: nothing it created is selected any more
            var saved = GdiNative.SaveDC(hdc);
            try
            {
                _ = GdiNative.IntersectClipRect(hdc, cx, cy, cx + cw, cy + ch);
                if (recording is null)
                {
                    RenderBands(print, printed.Position, hdc, (x, y, w, h), placement, turns, geometry, grayscale, cancellationToken);
                }
                else
                {
                    recording.Play(player, cancellationToken);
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
    private void RenderBands(SandboxedPrint print, int page, IntPtr hdc, (int X, int Y, int W, int H) target, PagePlacement placement, int turns, DeviceGeometry geometry, bool grayscale, CancellationToken cancellationToken)
    {
        var dpi = Math.Min(PrintQuality.Normalize(Settings.QualityDpi), geometry.DpiX);
        var pixelWidth = Math.Max(1, (int)Math.Round(placement.Bounds.Width / 72 * dpi));
        var pixelHeight = Math.Max(1, (int)Math.Round(placement.Bounds.Height / 72 * dpi));
        var bandHeight = Math.Clamp(MaxBandBytes / (pixelWidth * 4), 16, pixelHeight);
        for (var top = 0; top < pixelHeight; top += bandHeight)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = Math.Min(bandHeight, pixelHeight - top);
            var y0 = target.Y + (int)((long)top * target.H / pixelHeight);
            var y1 = target.Y + (int)((long)(top + rows) * target.H / pixelHeight);
            print.RenderBand(
                page, pixelWidth, pixelHeight, turns, top, rows, Settings.Annotations, grayscale,
                pixels => GdiNative.DrawBand(hdc, target.X, y0, target.W, Math.Max(1, y1 - y0), pixels, pixelWidth, rows));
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

    /// <summary>Ends the worker with the pages (idempotent, any thread).</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _print?.Dispose();
        _print = null;
    }
}
