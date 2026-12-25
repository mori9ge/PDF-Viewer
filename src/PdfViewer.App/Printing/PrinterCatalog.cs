using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Printing;
using System.Printing;
using System.Runtime.InteropServices;
using PdfViewer.Core;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>A paper format of a printer; size in points (portrait).</summary>
internal sealed record PrinterPaper(string Name, int Kind, int RawKind, SizeD Size)
{
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{Name} ({Size.Width / 72 * 25.4:F0} × {Size.Height / 72 * 25.4:F0} mm)");
}

internal enum PrinterState
{
    Unknown,
    Ready,
    Busy,
    Offline,
    Paused,
    Error,
}

/// <summary>Queue state of a printer with a German text for the dialog.</summary>
internal sealed record PrinterStatus(PrinterState State, string Text)
{
    public static PrinterStatus Unknown { get; } = new(PrinterState.Unknown, "Status unbekannt");

    public bool IsProblem => State is PrinterState.Offline or PrinterState.Paused or PrinterState.Error;
}

/// <summary>What a printer driver supports (read once per printer, in the background).</summary>
internal sealed record PrinterCapabilities(
    string Name,
    bool IsValid,
    IReadOnlyList<PrinterPaper> Papers,
    PrinterPaper? DefaultPaper,
    bool CanDuplex,
    bool SupportsColor,
    bool DefaultColor,
    int MaximumCopies,
    bool CanCollate,
    bool CanLandscape)
{
    public PrinterPaper? FindPaper(string? name) =>
        name is null ? null : Papers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}

/// <summary>
/// Access to the installed printers through <c>System.Drawing.Printing</c> (driver capabilities, DEVMODE) and
/// <c>System.Printing</c> (queue state). Every method may block (drivers, network printers, the spooler) and is called
/// in the background only; the dialog opens without waiting for any of them.
/// </summary>
internal static partial class PrinterCatalog
{
    private const int LogPixelsX = 88;
    private const int LogPixelsY = 90;
    private const int HorzRes = 8;
    private const int VertRes = 10;
    private const int PhysicalWidth = 110;
    private const int PhysicalHeight = 111;
    private const int PhysicalOffsetX = 112;
    private const int PhysicalOffsetY = 113;
    private const short DcCollate = 22;

    /// <summary>Installed printers and the Windows default printer (null if there is none).</summary>
    public static (IReadOnlyList<string> Names, string? Default) LoadPrinters()
    {
        var names = new List<string>();
        foreach (string name in PrinterSettings.InstalledPrinters)
        {
            names.Add(name);
        }

        string? defaultName = null;
        try
        {
            var settings = new PrinterSettings();
            defaultName = settings.IsValid ? settings.PrinterName : null;
        }
        catch (Exception ex) when (ex is InvalidPrinterException or Win32Exception)
        {
            AppLog.Warning(LogCategory.Exception, $"print: default printer not readable: {ex.Message}");
        }

        return (names, defaultName);
    }

    /// <summary>Reads what the driver supports.</summary>
    public static PrinterCapabilities LoadCapabilities(string name)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var settings = new PrinterSettings { PrinterName = name };
            if (!settings.IsValid)
            {
                return Invalid(name);
            }

            var papers = new List<PrinterPaper>();
            foreach (PaperSize size in settings.PaperSizes)
            {
                if (size.Width > 0 && size.Height > 0 && size.Kind != PaperKind.Custom)
                {
                    papers.Add(ToPaper(size));
                }
            }

            var defaultSize = settings.DefaultPageSettings.PaperSize;
            var defaultPaper = papers.FirstOrDefault(p => p.RawKind == defaultSize.RawKind && string.Equals(p.Name, defaultSize.PaperName, StringComparison.Ordinal))
                ?? papers.FirstOrDefault(p => p.RawKind == defaultSize.RawKind);
            var caps = new PrinterCapabilities(
                name,
                true,
                papers,
                defaultPaper,
                settings.CanDuplex,
                settings.SupportsColor,
                settings.SupportsColor && settings.DefaultPageSettings.Color,
                Math.Max(1, settings.MaximumCopies),
                DeviceCapabilitiesW(name, null, DcCollate, IntPtr.Zero, IntPtr.Zero) == 1,
                settings.LandscapeAngle != 0);
            AppLog.Info(LogCategory.Document, $"print: capabilities of {name}: {papers.Count} papers, duplex {caps.CanDuplex}, color {caps.SupportsColor}, copies {caps.MaximumCopies}, collate {caps.CanCollate}, landscape {caps.CanLandscape}, {sw.ElapsedMilliseconds} ms");
            return caps;
        }
        catch (Exception ex) when (ex is InvalidPrinterException or Win32Exception or ExternalException)
        {
            AppLog.Warning(LogCategory.Exception, $"print: capabilities of {name} not readable: {ex.Message}");
            return Invalid(name);
        }
    }

    private static PrinterCapabilities Invalid(string name) =>
        new(name, false, Array.Empty<PrinterPaper>(), null, false, false, false, 1, false, true);

    public static PrinterPaper ToPaper(PaperSize size) =>
        new(size.PaperName, (int)size.Kind, size.RawKind, new SizeD(size.Width * 0.72, size.Height * 0.72));

    /// <summary>The queue state (System.Printing); network printers are asked on their server.</summary>
    public static PrinterStatus LoadStatus(string name)
    {
        try
        {
            using var server = name.StartsWith(@"\\", StringComparison.Ordinal) && name.IndexOf('\\', 2) is var slash and > 2
                ? new PrintServer(name[..slash])
                : new LocalPrintServer();
            var queueName = name.StartsWith(@"\\", StringComparison.Ordinal) ? name[(name.IndexOf('\\', 2) + 1)..] : name;
            using var queue = server.GetPrintQueue(queueName);
            queue.Refresh();
            if (queue.IsOffline || queue.IsNotAvailable)
            {
                return new PrinterStatus(PrinterState.Offline, "Offline");
            }

            if (queue.IsPaused)
            {
                return new PrinterStatus(PrinterState.Paused, "Angehalten");
            }

            if (queue.IsPaperJammed)
            {
                return new PrinterStatus(PrinterState.Error, "Papierstau");
            }

            if (queue.IsOutOfPaper)
            {
                return new PrinterStatus(PrinterState.Error, "Kein Papier");
            }

            if (queue.IsInError || queue.HasPaperProblem || queue.NeedUserIntervention)
            {
                return new PrinterStatus(PrinterState.Error, "Fehler – bitte den Drucker prüfen");
            }

            var jobs = queue.NumberOfJobs;
            if (queue.IsPrinting || queue.IsBusy || jobs > 0)
            {
                return new PrinterStatus(PrinterState.Busy, jobs > 0 ? $"Bereit ({jobs} {(jobs == 1 ? "Auftrag" : "Aufträge")} in der Warteschlange)" : "Druckt gerade");
            }

            return new PrinterStatus(PrinterState.Ready, "Bereit");
        }
        catch (Exception ex) when (ex is PrintQueueException or PrintServerException or PrintSystemException or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            AppLog.Warning(LogCategory.Exception, $"print: status of {name} not readable: {ex.Message}");
            return PrinterStatus.Unknown;
        }
    }

    /// <summary>
    /// Paper and printable area for this paper and orientation, measured from an information context of the driver
    /// (physical size and offset, printable resolution), in points in the orientation of the sheet.
    /// </summary>
    public static PrintSheet MeasureSheet(string printer, PrinterPaper? paper, bool landscape, byte[]? devMode)
    {
        var settings = new PrinterSettings { PrinterName = printer };
        PrintDevMode.Apply(settings, devMode);
        var page = (PageSettings)settings.DefaultPageSettings.Clone();
        if (paper is not null && FindPaperSize(settings, paper) is { } size)
        {
            page.PaperSize = size;
        }

        page.Landscape = landscape;
        using var graphics = settings.CreateMeasurementGraphics(page);
        var hdc = graphics.GetHdc();
        try
        {
            return ReadSheet(hdc);
        }
        finally
        {
            graphics.ReleaseHdc(hdc);
        }
    }

    /// <summary>The sheet of a device context (printer page or information context), in points.</summary>
    public static PrintSheet ReadSheet(IntPtr hdc)
    {
        var dpiX = Math.Max(1, GetDeviceCaps(hdc, LogPixelsX));
        var dpiY = Math.Max(1, GetDeviceCaps(hdc, LogPixelsY));
        double X(int px) => px * 72.0 / dpiX;
        double Y(int px) => px * 72.0 / dpiY;
        var paper = new SizeD(X(GetDeviceCaps(hdc, PhysicalWidth)), Y(GetDeviceCaps(hdc, PhysicalHeight)));
        var imageable = new RectD(X(GetDeviceCaps(hdc, PhysicalOffsetX)), Y(GetDeviceCaps(hdc, PhysicalOffsetY)), X(GetDeviceCaps(hdc, HorzRes)), Y(GetDeviceCaps(hdc, VertRes)));
        return paper.Width > 0 && paper.Height > 0 ? new PrintSheet(paper, imageable) : PrintSheet.A4Portrait;
    }

    /// <summary>Resolution and physical offset of a device context, for mapping sheet points to device pixels.</summary>
    public static DeviceGeometry ReadGeometry(IntPtr hdc) => new(
        Math.Max(1, GetDeviceCaps(hdc, LogPixelsX)),
        Math.Max(1, GetDeviceCaps(hdc, LogPixelsY)),
        GetDeviceCaps(hdc, PhysicalOffsetX),
        GetDeviceCaps(hdc, PhysicalOffsetY),
        Math.Max(1, GetDeviceCaps(hdc, HorzRes)),
        Math.Max(1, GetDeviceCaps(hdc, VertRes)));

    public static PaperSize? FindPaperSize(PrinterSettings settings, PrinterPaper paper)
    {
        PaperSize? sameKind = null;
        foreach (PaperSize size in settings.PaperSizes)
        {
            if (size.RawKind == paper.RawKind && string.Equals(size.PaperName, paper.Name, StringComparison.Ordinal))
            {
                return size;
            }

            sameKind ??= size.RawKind == paper.RawKind ? size : null;
        }

        return sameKind;
    }

    [LibraryImport("gdi32.dll")]
    private static partial int GetDeviceCaps(IntPtr hdc, int index);

    [LibraryImport("winspool.drv", EntryPoint = "DeviceCapabilitiesW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DeviceCapabilitiesW(string device, string? port, short capability, IntPtr output, IntPtr devMode);
}

/// <summary>Device pixels per inch, offset and size of the printable area (device pixels) of a printer page.</summary>
internal readonly record struct DeviceGeometry(int DpiX, int DpiY, int OffsetX, int OffsetY, int Width, int Height)
{
    /// <summary>A rectangle in sheet points to device pixels (origin at the printable area).</summary>
    public (int X, int Y, int Width, int Height) ToDevice(RectD sheetRect)
    {
        var left = (int)Math.Round(sheetRect.Left * DpiX / 72.0) - OffsetX;
        var top = (int)Math.Round(sheetRect.Top * DpiY / 72.0) - OffsetY;
        var right = (int)Math.Round(sheetRect.Right * DpiX / 72.0) - OffsetX;
        var bottom = (int)Math.Round(sheetRect.Bottom * DpiY / 72.0) - OffsetY;
        return (left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }
}
