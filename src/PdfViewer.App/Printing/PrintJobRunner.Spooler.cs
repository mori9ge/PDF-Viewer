using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Printing;
using System.Runtime.ExceptionServices;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>
/// Sends an assembled <see cref="PrintJob"/> to the Windows spooler with <c>System.Drawing.Printing</c> (decision 51).
/// <list type="bullet">
/// <item>Runs on its own STA thread: some drivers show UI while starting the document (e.g. "Microsoft Print to PDF"
/// asks for a file name), which needs an STA; the UI thread stays free.</item>
/// <item><c>QueryPageSettings</c> sets paper, orientation and color per side, <c>PrintPage</c> renders the side into the
/// page DC (<see cref="PrintJob.RenderSide"/>), one side at a time.</item>
/// <item>Cancellation and errors set <c>Cancel</c>: the print controller then calls <c>AbortDoc</c> and the spooler
/// deletes the half-sent job. (An exception escaping <c>PrintPage</c> would end the document normally and print the
/// pages sent so far, so every error is caught there and rethrown after <c>Print</c>.)</item>
/// </list>
/// </summary>
internal static partial class PrintJobRunner
{
    /// <summary>ERROR_CANCELLED: the user canceled a driver dialog (e.g. the file name of "Microsoft Print to PDF").</summary>
    private const int ErrorCancelled = 1223;

    /// <summary>Sends the job; completes when the spooler has the whole document, or with the error or cancellation.</summary>
    public static Task RunAsync(PrintJob job, IProgress<PrintProgress>? progress, CancellationToken cancellationToken)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Run(job, progress, cancellationToken);
                done.SetResult();
            }
            catch (OperationCanceledException ex)
            {
                done.SetCanceled(ex.CancellationToken.IsCancellationRequested ? ex.CancellationToken : cancellationToken);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
            {
                done.SetCanceled(cancellationToken);
            }
#pragma warning disable CA1031 // passed to the awaiting UI code, which shows a message
            catch (Exception ex)
#pragma warning restore CA1031
            {
                done.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Print job",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static void Run(PrintJob job, IProgress<PrintProgress>? progress, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var settings = job.Settings;
        var caps = job.Capabilities;
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new PrintProgress("Seiten werden für den Drucker eingerichtet …", 0));

        // The plan with the sheets the driver reports for this paper (the page DC is checked again per side).
        var sheets = new Dictionary<bool, PrintSheet>();
        PrintSheet SheetFor(bool landscape)
        {
            if (!sheets.TryGetValue(landscape, out var sheet))
            {
                sheet = PrinterCatalog.MeasureSheet(settings.PrinterName, settings.Paper, landscape, settings.DevMode);
                sheets[landscape] = sheet;
            }

            return sheet;
        }

        var plan = job.BuildPlan(SheetFor);
        var sides = plan.Sides;
        if (sides.Count == 0)
        {
            return;
        }

        var printerSettings = CreatePrinterSettings(settings, caps, sides[0].Landscape);
        if (!printerSettings.IsValid)
        {
            throw new InvalidPrinterException(printerSettings);
        }

        using var document = new PrintDocument
        {
            DocumentName = job.Name,
            PrinterSettings = printerSettings,
            PrintController = new StandardPrintController(),
            OriginAtMargins = false,
        };
        ApplyPage(document.DefaultPageSettings, printerSettings, settings, caps, sides[0].Landscape);

        var index = 0;
        Exception? failure = null;
        document.QueryPageSettings += (_, e) =>
        {
            if (index < sides.Count)
            {
                ApplyPage(e.PageSettings, printerSettings, settings, caps, sides[index].Landscape);
            }
        };
        document.PrintPage += (_, e) =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new PrintProgress($"Seite {index + 1} von {sides.Count} wird vorbereitet", (double)index / sides.Count));
                var hdc = e.Graphics!.GetHdc();
                try
                {
                    job.RenderSide(sides[index], hdc, cancellationToken);
                }
                finally
                {
                    e.Graphics.ReleaseHdc(hdc);
                }

                index++;
                e.HasMorePages = index < sides.Count;
            }
#pragma warning disable CA1031 // rethrown after Print(); the job must be aborted, not finished
            catch (Exception ex)
#pragma warning restore CA1031
            {
                failure = ex;
                e.Cancel = true;
                e.HasMorePages = false;
            }
        };

        progress?.Report(new PrintProgress("Verbindung zum Drucker …", 0));
        document.Print();
        if (failure is not null)
        {
            AppLog.Warning(LogCategory.Exception, $"print {job.Name}: aborted after {index} of {sides.Count} sides: {failure.GetType().Name}: {failure.Message}");
            ExceptionDispatchInfo.Throw(failure);
        }

        progress?.Report(new PrintProgress($"{sides.Count} {(sides.Count == 1 ? "Seite" : "Seiten")} an den Drucker übergeben", 1));
        AppLog.Info(LogCategory.Document, $"print {job.Name}: {sides.Count} sides to {settings.PrinterName} ({(settings.AsImage ? $"raster {settings.QualityDpi} dpi" : "vector")}, copies {settings.Copies} by {(plan.CopiesByDriver ? "driver" : "app")}) in {sw.ElapsedMilliseconds} ms");
    }
}
