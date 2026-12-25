using System.Runtime.InteropServices;

namespace PdfViewer.App.Viewing;

/// <summary>
/// Whether the clipboard offers something Ctrl+V can insert, without opening it. WPF's <c>Clipboard.Contains…</c>
/// opens the clipboard and, while another process holds it or the session is locked, retries ten times with a 100 ms
/// pause: the paste command's CanExecute runs on every command requery, so the UI thread stood still for as long as
/// the clipboard was unavailable. <c>IsClipboardFormatAvailable</c> never opens the clipboard and never waits. The
/// formats are the ones paste reads (<see cref="RawImageData"/>: "PNG", DIB, bitmap; file lists); the system
/// synthesizes DIB and bitmap from each other.
/// </summary>
internal static partial class ClipboardProbe
{
    private const uint CfBitmap = 2;
    private const uint CfDib = 8;
    private const uint CfHdrop = 15;
    private const uint CfDibV5 = 17;

    private static readonly Lazy<uint> PngFormat = new(() => RegisterClipboardFormatW("PNG"));

    /// <summary>The clipboard holds a file list or image data. Cheap enough for every CanExecute.</summary>
    public static bool HasInsertable() =>
        IsClipboardFormatAvailable(CfHdrop) || IsClipboardFormatAvailable(CfDib) || IsClipboardFormatAvailable(CfDibV5)
        || IsClipboardFormatAvailable(CfBitmap) || (PngFormat.Value != 0 && IsClipboardFormatAvailable(PngFormat.Value));

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);
}
