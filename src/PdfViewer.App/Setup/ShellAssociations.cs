using System.Runtime.InteropServices;

namespace PdfViewer.App.Setup;

/// <summary>Tells Windows that file associations changed, so Explorer and settings read names and icons again (decision 149).</summary>
internal static partial class ShellAssociations
{
    private const int AssociationChanged = 0x08000000; // SHCNE_ASSOCCHANGED

    // SHCNF_IDLIST | SHCNF_FLUSHNOWAIT: the hook process ends right after the call, so the delivery has to begin before it
    // returns, but it must not wait for a window that hangs.
    private const uint BeginDelivery = 0x3000;

    public static void NotifyChanged() => SHChangeNotify(AssociationChanged, BeginDelivery, 0, 0);

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);
}
