using System.ComponentModel;
using System.Drawing.Printing;
using System.IO;

namespace PdfViewer.App.Printing;

/// <summary>Understandable German messages for print failures (H4.3).</summary>
internal static class PrintErrors
{
    private const int ErrorAccessDenied = 5;
    private const int ErrorNotEnoughMemory = 8;
    private const int ErrorOutOfMemory = 14;
    private const int ErrorInvalidPrinterName = 1801;
    private const int ErrorUnknownPrinterDriver = 1797;
    private const int ErrorPrinterDeleted = 1905;
    private const int ErrorPrinterNotFound = 3012;
    private const int RpcServerUnavailable = 1722;
    private const int RpcCallFailed = 1726;
    private const int EptNotRegistered = 1753;
    private const int ErrorServiceNotActive = 1062;
    private const int ErrorNotSupported = 50;
    private const int ErrorInvalidParameter = 87;

    public static string Describe(Exception error, string printer) => error switch
    {
        InvalidPrinterException => $"Der Drucker „{printer}“ ist nicht installiert oder nicht erreichbar.",
        Win32Exception { NativeErrorCode: ErrorAccessDenied } => $"Zugriff verweigert: Es fehlt die Berechtigung, auf „{printer}“ zu drucken.",
        Win32Exception { NativeErrorCode: ErrorInvalidPrinterName or ErrorPrinterNotFound or ErrorPrinterDeleted or ErrorUnknownPrinterDriver } => $"Der Drucker „{printer}“ wurde nicht gefunden oder sein Treiber fehlt.",
        Win32Exception { NativeErrorCode: RpcServerUnavailable or RpcCallFailed or EptNotRegistered or ErrorServiceNotActive } => "Die Druckwarteschlange (Spooler) ist nicht erreichbar. Bitte den Windows-Dienst „Druckwarteschlange“ prüfen und erneut drucken.",
        Win32Exception { NativeErrorCode: ErrorNotEnoughMemory or ErrorOutOfMemory } or OutOfMemoryException or InsufficientMemoryException => "Zu wenig Speicher für diese Seite. Bitte „Als Bild drucken“ ausschalten oder eine niedrigere Qualität wählen und erneut drucken.",
        Win32Exception { NativeErrorCode: ErrorNotSupported or ErrorInvalidParameter } => $"Der Drucker „{printer}“ unterstützt eine gewählte Einstellung nicht (z. B. das Papierformat). Bitte ein anderes Papierformat oder andere Einstellungen wählen.",
        Win32Exception win32 => $"Windows meldet beim Drucken auf „{printer}“ einen Fehler: {win32.Message} (Code {win32.NativeErrorCode}).",
        UnauthorizedAccessException => "Zugriff verweigert: Die Druckdaten konnten nicht im Temp-Ordner angelegt werden.",
        IOException io => $"Die Druckdaten konnten nicht vorbereitet werden: {io.Message}",
        InvalidOperationException op => op.Message,
        _ => $"Unerwarteter Fehler beim Drucken: {error.Message}",
    };
}
