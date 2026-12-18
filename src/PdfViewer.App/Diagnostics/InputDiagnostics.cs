using System.Collections.Concurrent;
using System.Diagnostics;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Input diagnosis of the main view (phase J1.1). Counts the window messages that matter for wheel, touchpad and touch
/// gestures as they reach the window procedure of the main view's window, and, when enabled with the environment
/// variable <c>PDFVIEWER_INPUT_LOG=1</c>, writes every such message and every WPF wheel/manipulation event of the
/// main view (with its Handled state) to the log. Off by default: a touchpad gesture produces about a hundred messages.
/// </summary>
internal static class InputDiagnostics
{
    public const int WmMouseWheel = 0x020A;
    public const int WmMouseHWheel = 0x020E;

    private static readonly ConcurrentDictionary<string, int> Counts = new();

    /// <summary>Writes every message and event to the log (environment variable, or the UI test).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("PDFVIEWER_INPUT_LOG") == "1";

    /// <summary>Name of a message relevant for gestures, or null for every other message.</summary>
    public static string? MessageName(int msg) => msg switch
    {
        WmMouseWheel => "WM_MOUSEWHEEL",
        WmMouseHWheel => "WM_MOUSEHWHEEL",
        0x0119 => "WM_GESTURE",
        0x011A => "WM_GESTURENOTIFY",
        0x0240 => "WM_TOUCH",
        0x0238 => "WM_POINTERDEVICECHANGE",
        0x0245 => "WM_POINTERUPDATE",
        0x0246 => "WM_POINTERDOWN",
        0x0247 => "WM_POINTERUP",
        0x0249 => "WM_POINTERENTER",
        0x024A => "WM_POINTERLEAVE",
        0x024B => "WM_POINTERACTIVATE",
        0x024C => "WM_POINTERCAPTURECHANGED",
        0x024E => "WM_POINTERWHEEL",
        0x024F => "WM_POINTERHWHEEL",
        0x0250 => "DM_POINTERHITTEST",
        _ => null,
    };

    /// <summary>A gesture message reached the window procedure; <paramref name="outcome"/> says what the view did with it.</summary>
    public static void OnMessage(string name, int delta, int keys, string outcome)
    {
        Counts.AddOrUpdate(name, 1, (_, n) => n + 1);
        if (Enabled)
        {
            AppLog.Info(LogCategory.InputTrace, FormattableString.Invariant($"input: {name} delta {delta} keys 0x{keys:X} -> {outcome}"));
        }
    }

    /// <summary>A WPF input event of the main view (wheel, manipulation) and whether it was handled.</summary>
    public static void OnEvent(string name, string details, bool handled)
    {
        Counts.AddOrUpdate(name, 1, (_, n) => n + 1);
        if (Enabled)
        {
            AppLog.Info(LogCategory.InputTrace, FormattableString.Invariant($"input: {name} {details} handled {handled}"));
        }
    }

    /// <summary>How often each message and event was seen (UI test report).</summary>
    public static string Summary() =>
        string.Join(", ", Counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => FormattableString.Invariant($"{c.Key} {c.Value}")));

    public static void Reset() => Counts.Clear();
}
