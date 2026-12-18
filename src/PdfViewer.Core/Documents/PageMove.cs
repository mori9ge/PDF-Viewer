namespace PdfViewer.Core.Documents;

/// <summary>
/// Pure logic for moving several pages to an insertion slot (drag and drop in the sidebar). A slot is a gap between
/// pages of the <b>current</b> list: 0 = before the first page, Count = after the last one. The moved pages keep their
/// relative order and end up as one block where the slot was.
/// </summary>
public static class PageMove
{
    /// <summary>
    /// New order as indices into the old list (newOrder[i] = old index of the page now at i).
    /// </summary>
    public static int[] ComputeOrder(int count, IEnumerable<int> selected, int slot)
    {
        var moved = Normalize(count, selected);
        slot = Math.Clamp(slot, 0, count);
        var isMoved = new bool[count];
        foreach (var i in moved)
        {
            isMoved[i] = true;
        }

        var order = new List<int>(count);
        for (var i = 0; i < count; i++)
        {
            if (!isMoved[i])
            {
                order.Add(i);
            }
        }

        order.InsertRange(TargetIndex(count, moved, slot), moved);
        return order.ToArray();
    }

    /// <summary>Index of the first moved page in the new list: the slot minus the moved pages before it.</summary>
    public static int TargetIndex(int count, IEnumerable<int> selected, int slot)
    {
        slot = Math.Clamp(slot, 0, count);
        return slot - Normalize(count, selected).Count(i => i < slot);
    }

    /// <summary>True if the move would not change the order (e.g. dropping a block onto its own position).</summary>
    public static bool IsNoOp(int count, IEnumerable<int> selected, int slot)
    {
        var order = ComputeOrder(count, selected, slot);
        for (var i = 0; i < order.Length; i++)
        {
            if (order[i] != i)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Distinct, valid indices in ascending order.</summary>
    internal static int[] Normalize(int count, IEnumerable<int> indices) =>
        indices.Where(i => i >= 0 && i < count).Distinct().Order().ToArray();
}
