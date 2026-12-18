namespace PdfViewer.Core.Sessions;

/// <summary>
/// A tab bar as the drag controller sees it (decision 84). Everything is in screen coordinates in physical pixels
/// (what <c>GetCursorPos</c> returns in a per-monitor DPI aware process), so bars of windows on monitors with different
/// scaling can be compared with one pointer position; <see cref="Scale"/> converts the controller's DIP thresholds to
/// the pixels of this bar.
/// </summary>
/// <param name="Window">Visible frame of the window the bar belongs to.</param>
/// <param name="Bar">The tab bar itself.</param>
/// <param name="Slots">One rectangle per tab in tab order (where each tab sits when nothing is dragged), scrolled like the bar.</param>
/// <param name="Scale">Physical pixels per DIP of the bar's monitor (1.0 = 96 DPI, 1.5 = 150 %).</param>
public sealed record TabBarGeometry(RectD Window, RectD Bar, IReadOnlyList<RectD> Slots, double Scale)
{
    public int Count => Slots.Count;

    /// <summary>Index (0..Count-1) of the slot whose center is nearest to <paramref name="x"/>; -1 without slots.</summary>
    public int NearestSlot(double x)
    {
        var best = -1;
        var bestDistance = double.PositiveInfinity;
        for (var i = 0; i < Slots.Count; i++)
        {
            var distance = Math.Abs(Slots[i].Center.X - x);
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>Insertion position (0..Count) for a tab dropped at <paramref name="x"/>: the number of tabs whose center lies left of it.</summary>
    public int InsertionIndexAt(double x)
    {
        var index = 0;
        foreach (var slot in Slots)
        {
            if (slot.Center.X < x)
            {
                index++;
            }
        }

        return index;
    }
}

/// <summary>
/// A top-level window under the pointer while a torn-off tab is dragged (decision 85), in z order (topmost first), so a
/// window of another application that covers part of ours hides the bar below it.
/// </summary>
/// <param name="Id">Identity of the window (the app's window object, or the handle of a foreign window).</param>
/// <param name="Bounds">Its visible frame (screen pixels).</param>
/// <param name="Bar">Its tab bar if it is a window of this application that accepts tabs now; null otherwise.</param>
public sealed record TabDropWindow(object Id, RectD Bounds, TabBarGeometry? Bar);

/// <summary>What a drag gesture ended with.</summary>
public enum TabDragOutcome
{
    /// <summary>Nothing changes: a click, or the tab was dropped where it was.</summary>
    None,

    /// <summary>The tab moved to <see cref="TabDragResult.Index"/> in its own bar.</summary>
    Reordered,

    /// <summary>The tab was torn off and released outside every tab bar: its window stays where it is.</summary>
    Detached,

    /// <summary>Released over the bar of <see cref="TabDragResult.TargetWindow"/>: the tab goes there, at <see cref="TabDragResult.Index"/>.</summary>
    Merged,

    /// <summary>Esc: the order, the window and the tab's place are as before the drag.</summary>
    Cancelled,
}

/// <summary>Result of releasing or canceling a drag.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Index">Reordered: the new index; Merged: the insertion index in the target bar; Cancelled: the original index.</param>
/// <param name="TargetWindow">Merged: the window that takes the tab; Cancelled: the window the tab came from.</param>
public readonly record struct TabDragResult(TabDragOutcome Outcome, int Index, object? TargetWindow = null)
{
    public static TabDragResult Nothing { get; } = new(TabDragOutcome.None, -1);
}
