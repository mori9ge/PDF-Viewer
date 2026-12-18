using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Drop diagnosis (phase O1.1): logs DragEnter, DragOver, DragLeave and Drop of a window to the log, once on the way
/// down (tunneling, before any handler) and once on the way up (bubbling, also handled events): target element and its
/// named ancestors, AllowDrop, offered formats, allowed and chosen effects, Handled. DragOver is logged only when target
/// or outcome changes (it repeats every few milliseconds). Enabled with <c>PDFVIEWER_DROP_LOG=1</c> or by the UI test.
/// </summary>
internal static class DropDiagnostics
{
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("PDFVIEWER_DROP_LOG") == "1";

    /// <summary>Also receives every logged line (UI test report).</summary>
    public static Action<string>? Sink { get; set; }

    /// <summary>The last logged DragOver line per window and phase, to skip repeated lines.</summary>
    private static readonly ConditionalWeakTable<UIElement, Dictionary<string, string>> LastOver = new();

    public static void Attach(UIElement root)
    {
        root.AddHandler(UIElement.PreviewDragEnterEvent, new DragEventHandler((_, e) => Log(root, "DragEnter", "in", e)), true);
        root.AddHandler(UIElement.DragEnterEvent, new DragEventHandler((_, e) => Log(root, "DragEnter", "out", e)), true);
        root.AddHandler(UIElement.PreviewDragOverEvent, new DragEventHandler((_, e) => Log(root, "DragOver", "in", e)), true);
        root.AddHandler(UIElement.DragOverEvent, new DragEventHandler((_, e) => Log(root, "DragOver", "out", e)), true);
        root.AddHandler(UIElement.DragLeaveEvent, new DragEventHandler((_, e) => Log(root, "DragLeave", "out", e)), true);
        root.AddHandler(UIElement.PreviewDropEvent, new DragEventHandler((_, e) => Log(root, "Drop", "in", e)), true);
        root.AddHandler(UIElement.DropEvent, new DragEventHandler((_, e) => Log(root, "Drop", "out", e)), true);
    }

    private static void Log(UIElement root, string name, string phase, DragEventArgs e)
    {
        if (!Enabled)
        {
            return;
        }

        var line = Describe(name, phase, e);
        var last = LastOver.GetValue(root, _ => new Dictionary<string, string>());
        if (name == "DragOver")
        {
            if (last.TryGetValue(phase, out var previous) && previous == line)
            {
                return;
            }

            last[phase] = line;
        }
        else
        {
            last.Clear();
        }

        AppLog.Info(LogCategory.InputTrace, "drop: " + line);
        Sink?.Invoke(line);
    }

    /// <summary>One log line for a drag event (also used by tests).</summary>
    public static string Describe(string name, string phase, DragEventArgs e)
    {
        string[] formats;
        try
        {
            formats = e.Data.GetFormats(false);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            formats = new[] { "?" };
        }

        var target = e.OriginalSource as DependencyObject;
        return string.Create(CultureInfo.InvariantCulture,
            $"{name} {phase} target {Path(target)} allowDrop {(target as UIElement)?.AllowDrop} allowed {e.AllowedEffects} effects {e.Effects} handled {e.Handled} keys {e.KeyStates} formats [{string.Join(", ", formats.Take(12))}]");
    }

    /// <summary>Type and name of the element, then the names of up to four named ancestors.</summary>
    private static string Path(DependencyObject? element)
    {
        if (element is null)
        {
            return "-";
        }

        var parts = new List<string> { Name(element) };
        DependencyObject? current = element;
        while (parts.Count < 5 && (current = Parent(current)) is not null)
        {
            if (current is FrameworkElement { Name.Length: > 0 })
            {
                parts.Add(Name(current));
            }
        }

        return string.Join(" < ", parts);
    }

    private static DependencyObject? Parent(DependencyObject? d) => d is null ? null :
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    private static string Name(DependencyObject d) =>
        d is FrameworkElement { Name.Length: > 0 } fe ? $"{d.GetType().Name}#{fe.Name}" : d.GetType().Name;
}
