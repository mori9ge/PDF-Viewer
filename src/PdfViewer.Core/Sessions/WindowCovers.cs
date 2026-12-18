namespace PdfViewer.Core.Sessions;

/// <summary>
/// Which top-level windows hide a tab bar from a dragged tab or a moved window (decisions 84, 88, 98): only windows the
/// user sees and clicks there. Decided from the window's extended style and whether it belongs to this process.
/// <list type="bullet">
/// <item><b>Click-through</b> (layered and transparent, of any process): drag previews, overlays. Never a cover.</item>
/// <item><b>Overlays on this app's windows</b> (layered and non-activating, of this process): the layer Visual Studio's
/// XAML diagnostics puts over every window of a debugged WPF app (exactly the window's frame, above it in z order),
/// tooltips and similar popups. Never a cover: they are drawn over the window, not instead of it, and the app's own
/// windows are never non-activating. Before this rule, the layer of the target window hid its bar, so neither a tab
/// nor a whole window could dock while the app ran in the debugger (decision 98).</item>
/// <item>Everything else covers, also non-activating windows of other processes (the on-screen keyboard, the shell's
/// snap bar: <see cref="WindowDockPolicy.StableWindows"/> decides about those while a window moves).</item>
/// </list>
/// </summary>
public static class WindowCovers
{
    /// <summary><c>WS_EX_TRANSPARENT</c>: mouse input goes to the windows below.</summary>
    public const int ExTransparent = 0x20;

    /// <summary><c>WS_EX_LAYERED</c>: drawn by the DWM with transparency.</summary>
    public const int ExLayered = 0x80000;

    /// <summary><c>WS_EX_NOACTIVATE</c>: never becomes the active window.</summary>
    public const int ExNoActivate = 0x08000000;

    /// <summary>Whether a visible window with <paramref name="extendedStyle"/> hides what lies below it.</summary>
    /// <param name="extendedStyle">The window's <c>GWL_EXSTYLE</c>.</param>
    /// <param name="ownProcess">The window belongs to this process.</param>
    public static bool IsCover(int extendedStyle, bool ownProcess)
    {
        var layered = (extendedStyle & ExLayered) != 0;
        if (layered && (extendedStyle & ExTransparent) != 0)
        {
            return false;
        }

        return !(ownProcess && layered && (extendedStyle & ExNoActivate) != 0);
    }
}
