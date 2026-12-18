using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>
/// The driver's DEVMODE as a byte snapshot: it carries the settings of the driver's own dialog ("Druckereinstellungen…":
/// tray, quality, stapling, …) from the dialog into the print job. The dialog's own options (paper, orientation,
/// duplex, color, copies) are applied on top of it.
/// </summary>
internal static partial class PrintDevMode
{
    private const int DmOutBuffer = 2;
    private const int DmInPrompt = 4;
    private const int DmInBuffer = 8;
    private const int IdOk = 1;
    private const uint GmemMoveable = 0x0002;

    /// <summary>Applies a snapshot to printer and page settings (nothing if null).</summary>
    public static void Apply(PrinterSettings settings, byte[]? devMode)
    {
        if (devMode is null || devMode.Length == 0)
        {
            return;
        }

        var handle = GlobalAlloc(GmemMoveable, (nuint)devMode.Length);
        if (handle == IntPtr.Zero)
        {
            throw new InsufficientMemoryException("Die Druckereinstellungen konnten nicht übernommen werden.");
        }

        try
        {
            var pointer = GlobalLock(handle);
            Marshal.Copy(devMode, 0, pointer, devMode.Length);
            GlobalUnlock(handle);
            settings.SetHdevmode(handle);
            settings.DefaultPageSettings.SetHdevmode(handle);
        }
        finally
        {
            GlobalFree(handle);
        }
    }

    /// <summary>The DEVMODE of these settings as bytes.</summary>
    public static byte[] Capture(PrinterSettings settings, PageSettings page)
    {
        var handle = settings.GetHdevmode(page);
        try
        {
            var pointer = GlobalLock(handle);
            try
            {
                var size = (int)GlobalSize(handle);
                var bytes = new byte[size];
                Marshal.Copy(pointer, bytes, 0, size);
                return bytes;
            }
            finally
            {
                GlobalUnlock(handle);
            }
        }
        finally
        {
            GlobalFree(handle);
        }
    }

    /// <summary>
    /// Shows the driver's own settings dialog (UI thread, modal to <paramref name="owner"/>). Returns the changed DEVMODE,
    /// or null if the user canceled or the driver has no dialog.
    /// </summary>
    public static byte[]? ShowDriverDialog(IntPtr owner, string printer, byte[] current)
    {
        if (!OpenPrinterW(printer, out var hPrinter, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var input = Marshal.AllocHGlobal(current.Length);
        IntPtr output = IntPtr.Zero;
        try
        {
            Marshal.Copy(current, 0, input, current.Length);
            var size = DocumentPropertiesW(owner, hPrinter, printer, IntPtr.Zero, IntPtr.Zero, 0);
            if (size <= 0)
            {
                return null;
            }

            output = Marshal.AllocHGlobal(Math.Max(size, current.Length));
            var result = DocumentPropertiesW(owner, hPrinter, printer, output, input, DmInBuffer | DmInPrompt | DmOutBuffer);
            if (result != IdOk)
            {
                return null;
            }

            var bytes = new byte[size];
            Marshal.Copy(output, bytes, 0, size);
            return bytes;
        }
        finally
        {
            Marshal.FreeHGlobal(input);
            if (output != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(output);
            }

            if (!ClosePrinter(hPrinter))
            {
                AppLog.Warning(LogCategory.General, $"print: ClosePrinter failed ({Marshal.GetLastPInvokeError()})");
            }
        }
    }

    [LibraryImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenPrinterW(string printerName, out IntPtr printer, IntPtr defaults);

    [LibraryImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ClosePrinter(IntPtr printer);

    [LibraryImport("winspool.drv", EntryPoint = "DocumentPropertiesW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DocumentPropertiesW(IntPtr window, IntPtr printer, string deviceName, IntPtr devModeOutput, IntPtr devModeInput, int mode);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GlobalLock(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(IntPtr memory);

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GlobalFree(IntPtr memory);
}
