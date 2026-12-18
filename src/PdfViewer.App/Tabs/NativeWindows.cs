using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PdfViewer.Core;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App.Tabs;

/// <summary>
/// The Win32 calls of dragging tabs (decisions 84, 85). The process is per-monitor DPI aware (PerMonitorV2,
/// app.manifest): cursor positions and window rectangles are physical screen pixels on every monitor, the same
/// coordinates WPF's <c>PointToScreen</c> returns, so all drag geometry is compared in one coordinate system and windows
/// are moved in pixels (<c>SetWindowPos</c>), never through WPF's <c>Left</c>/<c>Top</c>, whose DIPs depend on the monitor.
/// </summary>
internal static partial class NativeWindows
{
    private const int DwmwaExtendedFrameBounds = 9;
    private const int DwmwaCloaked = 14;
    private const int GwlExStyle = -20;
    private const int WsExLayered = 0x80000;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint MonitorDefaultToNearest = 2;
    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;
    private const int VkControl = 0x11;
    private const int VkEscape = 0x1B;
    private const int SmSwapButton = 23;
    private const uint LwaAlpha = 0x2;
    private const int WmStyleChanging = 0x007C;

    /// <summary>The cursor position in physical screen pixels.</summary>
    public static PointD CursorPosition() =>
        GetCursorPos(out var p) ? new PointD(p.X, p.Y) : new PointD(double.NaN, double.NaN);

    /// <summary>The window handle, or zero before it exists.</summary>
    public static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>
    /// The visible frame of a window in physical screen pixels (without the invisible resize borders Windows 10/11 add
    /// around a window), or null when the window has no handle (yet).
    /// </summary>
    public static RectD? FrameBounds(Window window)
    {
        var hwnd = Handle(window);
        return hwnd == IntPtr.Zero ? null : FrameBounds(hwnd);
    }

    /// <inheritdoc cref="FrameBounds(Window)"/>
    public static RectD? FrameBounds(IntPtr hwnd)
    {
        if (DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out var frame, Marshal.SizeOf<NativeRect>()) == 0)
        {
            return frame.ToRect();
        }

        return OuterBounds(hwnd);
    }

    /// <summary>The window rectangle <c>SetWindowPos</c> works with (including the invisible resize borders).</summary>
    public static RectD? OuterBounds(IntPtr hwnd) => GetWindowRect(hwnd, out var rect) ? rect.ToRect() : null;

    /// <summary>Physical pixels per DIP of the window's monitor (1.0 = 96 DPI), as Windows sees it right now.</summary>
    public static double DpiScale(IntPtr hwnd)
    {
        var dpi = hwnd == IntPtr.Zero ? 0 : GetDpiForWindow(hwnd);
        return dpi == 0 ? 1 : dpi / 96.0;
    }

    /// <summary>Moves the window's top left to (x, y) physical pixels; size, z order and activation stay.</summary>
    public static void MoveTo(IntPtr hwnd, double x, double y) =>
        SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);

    /// <summary>Moves and sizes the window to <paramref name="bounds"/> (physical pixels, the rectangle of <see cref="OuterBounds"/>).</summary>
    public static void SetBounds(IntPtr hwnd, RectD bounds) =>
        SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(bounds.X), (int)Math.Round(bounds.Y), (int)Math.Round(bounds.Width), (int)Math.Round(bounds.Height), SwpNoZOrder | SwpNoActivate);

    /// <summary>Puts the window on top of the other (non-topmost) windows without activating it.</summary>
    public static void BringToTop(IntPtr hwnd) =>
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);

    /// <summary>The work area (screen without the taskbar) of the monitor at or nearest to the point, in physical pixels.</summary>
    public static RectD WorkAreaAt(PointD point)
    {
        var monitor = MonitorFromPoint(new NativePoint { X = (int)Math.Round(point.X), Y = (int)Math.Round(point.Y) }, MonitorDefaultToNearest);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info) ? info.Work.ToRect() : RectD.Empty;
    }

    /// <summary>Whether the window accepts input (a modal dialog disables its owner).</summary>
    public static bool IsEnabled(IntPtr hwnd) => IsWindowEnabled(hwnd);

    /// <summary>Makes a window non-activating like an overlay (UI test: the diagnostics layer, decision 98).</summary>
    internal static void AddNoActivateForTest(IntPtr hwnd) =>
        _ = SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WindowCovers.ExNoActivate);

    /// <summary>Position, normal bounds and maximized state, to put a moved window back exactly (Esc).</summary>
    public static object? GetPlacement(IntPtr hwnd)
    {
        var placement = new WindowPlacement { Length = Marshal.SizeOf<WindowPlacement>() };
        return GetWindowPlacement(hwnd, ref placement) ? placement : null;
    }

    /// <summary>Restores what <see cref="GetPlacement"/> returned.</summary>
    public static void SetPlacement(IntPtr hwnd, object? placement)
    {
        if (placement is WindowPlacement p)
        {
            _ = SetWindowPlacement(hwnd, ref p);
        }
    }

    /// <summary>
    /// The visible top-level windows whose frame contains the point (or lies within <paramref name="margin"/> pixels of
    /// it), topmost first (<c>EnumWindows</c> enumerates in z order). Minimized, cloaked (other virtual desktop, hidden
    /// UWP frames), click-through windows and overlays of this app (<see cref="WindowCovers"/>) are skipped, because the
    /// user does not see them there. The bounds returned are the real frames, not inflated.
    /// </summary>
    public static IReadOnlyList<(IntPtr Handle, RectD Bounds)> WindowsAt(PointD point, int max, double margin = 0)
    {
        var result = new List<(IntPtr, RectD)>();
        foreach (var hwnd in TopLevelWindows())
        {
            if (!IsSeen(hwnd, out var bounds) || !bounds.Inflate(margin, margin).Contains(point))
            {
                continue;
            }

            result.Add((hwnd, bounds));
            if (result.Count >= max)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>All top-level windows the user sees (same rules as <see cref="WindowsAt"/>), with their frames (decision 88: covers at the start of a move).</summary>
    public static IReadOnlyList<(IntPtr Handle, RectD Bounds)> VisibleWindows()
    {
        var result = new List<(IntPtr, RectD)>();
        foreach (var hwnd in TopLevelWindows())
        {
            if (IsSeen(hwnd, out var bounds))
            {
                result.Add((hwnd, bounds));
            }
        }

        return result;
    }

    /// <summary>The window class name (diagnostic log).</summary>
    public static unsafe string ClassName(IntPtr hwnd)
    {
        const int Capacity = 128;
        var buffer = stackalloc char[Capacity];
        var length = GetClassName(hwnd, buffer, Capacity);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    /// <summary>Visible, not minimized, not cloaked, a cover (<see cref="WindowCovers.IsCover"/>), with a frame.</summary>
    private static bool IsSeen(IntPtr hwnd, out RectD bounds)
    {
        bounds = RectD.Empty;
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return false;
        }

        _ = GetWindowThreadProcessId(hwnd, out var processId);
        if (!WindowCovers.IsCover(GetWindowLong(hwnd, GwlExStyle), processId == (uint)Environment.ProcessId))
        {
            return false;
        }

        if (FrameBounds(hwnd) is not { } frame || frame.IsEmpty || IsCloaked(hwnd))
        {
            return false;
        }

        bounds = frame;
        return true;
    }

    /// <summary>
    /// Draws the whole window with <paramref name="opacity"/> (0..1) through the layered window style and
    /// <c>SetLayeredWindowAttributes</c> (the DWM blends it; WPF keeps rendering as before). 1 removes the style again,
    /// so a normal window costs nothing extra.
    /// </summary>
    public static void SetOpacity(IntPtr hwnd, double opacity)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var exStyle = GetWindowLong(hwnd, GwlExStyle);
        if (opacity >= 1)
        {
            if ((exStyle & WsExLayered) != 0)
            {
                _ = SetWindowLong(hwnd, GwlExStyle, exStyle & ~WsExLayered);
            }

            return;
        }

        if ((exStyle & WsExLayered) == 0)
        {
            _ = SetWindowLong(hwnd, GwlExStyle, exStyle | WsExLayered);
        }

        _ = SetLayeredWindowAttributes(hwnd, 0, (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), LwaAlpha);
    }

    /// <summary>
    /// WM_STYLECHANGING of a window that is to stay layered (decision 88): WPF's <c>HwndTarget</c> removes WS_EX_LAYERED
    /// from every extended style change of a window without <c>AllowsTransparency</c> ("prevents an external call to
    /// SetLayeredWindowAttributes from making the window layered"), so <see cref="SetOpacity"/> alone has no effect. A
    /// hook of the window (it runs before <c>HwndTarget</c>) sets the bit in the new style and marks the message handled.
    /// Measured: WPF keeps rendering, the DWM blends the window (60 % blue over red gave exactly R102 B153).
    /// Returns whether the message was such a change.
    /// </summary>
    public static unsafe bool KeepLayeredStyle(int message, IntPtr wParam, IntPtr lParam)
    {
        if (message != WmStyleChanging || unchecked((int)wParam.ToInt64()) != GwlExStyle || lParam == IntPtr.Zero)
        {
            return false;
        }

        var style = (StyleStruct*)lParam;
        style->New |= WsExLayered;
        return true;
    }

    /// <summary>The opacity set with <see cref="SetOpacity"/> (1 for a window that is not layered).</summary>
    public static double Opacity(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || (GetWindowLong(hwnd, GwlExStyle) & WsExLayered) == 0)
        {
            return 1;
        }

        return GetLayeredWindowAttributes(hwnd, out _, out var alpha, out var flags) && (flags & LwaAlpha) != 0 ? alpha / 255.0 : 1;
    }

    /// <summary>Whether a key is down right now (physical state, also during Windows' modal move loop).</summary>
    public static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    /// <summary>Ctrl (either side) is down.</summary>
    public static bool IsControlDown() => IsKeyDown(VkControl);

    /// <summary>Esc is down.</summary>
    public static bool IsEscapeDown() => IsKeyDown(VkEscape);

    /// <summary>
    /// The primary mouse button is down (the one that drags a title bar; physical state, so with swapped buttons the
    /// right one).
    /// </summary>
    public static bool IsPrimaryButtonDown() => IsKeyDown(GetSystemMetrics(SmSwapButton) != 0 ? VkRButton : VkLButton);

    private static bool IsCloaked(IntPtr hwnd) => DwmGetWindowAttributeInt(hwnd, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;

    private static unsafe List<IntPtr> TopLevelWindows()
    {
        var list = new List<IntPtr>(256);
        var handle = GCHandle.Alloc(list);
        try
        {
            _ = EnumWindows(&CollectWindow, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return list;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int CollectWindow(IntPtr hwnd, IntPtr state)
    {
        if (GCHandle.FromIntPtr(state).Target is List<IntPtr> list)
        {
            list.Add(hwnd);
        }

        return 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StyleStruct
    {
        public int Old;
        public int New;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly RectD ToRect() => RectD.FromLtrb(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public NativePoint MinPosition;
        public NativePoint MaxPosition;
        public NativeRect NormalPosition;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out NativePoint point);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out NativeRect value, int size);

    [LibraryImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static partial int DwmGetWindowAttributeInt(IntPtr hwnd, int attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    private static partial IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowEnabled(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(IntPtr hwnd, int index);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(IntPtr hwnd, ref WindowPlacement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPlacement(IntPtr hwnd, ref WindowPlacement placement);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static partial int SetWindowLong(IntPtr hwnd, int index, int value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLayeredWindowAttributes(IntPtr hwnd, out uint colorKey, out byte alpha, out uint flags);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassName(IntPtr hwnd, char* name, int maxCount);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumWindows(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int> callback, IntPtr state);
}
