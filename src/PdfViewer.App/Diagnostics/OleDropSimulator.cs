using System.Reflection;
using System.Windows;
using System.Windows.Interop;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Drives WPF's own OLE drop target of a window (the object Windows calls while something is dragged from Explorer over
/// it) with a real data object at a screen point: hit test, AllowDrop, event routing (DragEnter, DragOver, Drop with
/// all handlers of the window) and the effect returned to the drag source are exactly those of a real drag. Only the
/// mouse loop of the source is missing. Used by the UI test and the integration tests (phase O1).
/// </summary>
internal sealed class OleDropSimulator
{
    private readonly object _target;
    private readonly MethodInfo _enter;
    private readonly MethodInfo _over;
    private readonly MethodInfo _leave;
    private readonly MethodInfo _drop;

    public OleDropSimulator(Window window)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var assembly = typeof(UIElement).Assembly;
        var type = assembly.GetType("System.Windows.OleDropTarget", throwOnError: true)!;
        _target = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { handle }, null)!;
        var iface = type.GetInterfaces().First(i => i.Name == "IOleDropTarget");
        _enter = iface.GetMethod("OleDragEnter")!;
        _over = iface.GetMethod("OleDragOver")!;
        _leave = iface.GetMethod("OleDragLeave")!;
        _drop = iface.GetMethod("OleDrop")!;
    }

    /// <summary>Left mouse button held, no modifier (MK_LBUTTON).</summary>
    private const int LeftButton = 1;

    private const DragDropEffects ExplorerEffects = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;

    /// <summary>Enters at <paramref name="screen"/> (physical pixels) and returns the effect the window reports.</summary>
    public DragDropEffects Enter(IDataObject data, Point screen) => Call(_enter, new object[] { data, LeftButton, Pack(screen), (int)ExplorerEffects });

    public DragDropEffects Over(Point screen) => Call(_over, new object[] { LeftButton, Pack(screen), (int)ExplorerEffects });

    public void Leave() => _leave.Invoke(_target, Array.Empty<object>());

    public DragDropEffects Drop(IDataObject data, Point screen) => Call(_drop, new object[] { data, 0, Pack(screen), (int)ExplorerEffects });

    /// <summary>Enter, two moves and the drop at one point, like a short real drag; returns the effect of the drop.</summary>
    public (DragDropEffects Over, DragDropEffects Drop) DragAndDrop(IDataObject data, Point screen)
    {
        Enter(data, screen);
        Over(screen);
        var over = Over(screen);
        return (over, Drop(data, screen));
    }

    private DragDropEffects Call(MethodInfo method, object[] args)
    {
        method.Invoke(_target, args);
        return (DragDropEffects)(int)args[^1]; // the ref parameter "effects"
    }

    private static long Pack(Point p) => ((long)(int)Math.Round(p.Y) << 32) | (uint)(int)Math.Round(p.X);
}
