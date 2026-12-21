using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Theme;

/// <summary>
/// Dark or light title bar of a window (decision 160): an attribute of the desktop window manager, number 20 since Windows
/// 10 2004 and 19 in the versions before it (from 1809 on). Older systems know neither and refuse; the title bar then simply stays
/// light. In high contrast Windows draws the title bar in the contrast theme, so the attribute is off.
/// </summary>
internal static partial class TitleBar
{
    private const int UseImmersiveDarkMode = 20;
    private const int UseImmersiveDarkModeBefore2004 = 19;

    /// <summary>Sets the title bar for the current theme; without effect while the window has no handle.</summary>
    /// <returns>Whether Windows accepted it.</returns>
    public static bool Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || window.WindowStyle == WindowStyle.None)
        {
            return false;
        }

        var dark = DesignTokens.Palette.Theme == EffectiveTheme.Dark ? 1 : 0;
        return DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int)) >= 0
            || DwmSetWindowAttribute(handle, UseImmersiveDarkModeBefore2004, ref dark, sizeof(int)) >= 0;
    }

    /// <summary>Whether the title bar of a window is dark right now; null if Windows does not say (tests).</summary>
    internal static bool? IsDark(Window window) =>
        DwmGetWindowAttribute(new WindowInteropHelper(window).Handle, UseImmersiveDarkMode, out var value, sizeof(int)) >= 0 ? value != 0 : null;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
