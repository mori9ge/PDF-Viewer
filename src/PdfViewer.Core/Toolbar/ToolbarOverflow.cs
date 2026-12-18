namespace PdfViewer.Core.Toolbar;

/// <summary>A group as it is measured now: its width in DIP (including its leading divider) and whether it is shown at all.</summary>
public readonly record struct ToolbarGroupWidth(ToolbarGroup Group, double Width, bool Visible = true);

/// <summary>Which groups stay in the toolbar and which go into the overflow menu ("…").</summary>
public sealed record ToolbarOverflowResult(IReadOnlyList<ToolbarGroup> Shown, IReadOnlyList<ToolbarGroup> Overflow)
{
    public bool HasOverflow => Overflow.Count > 0;
}

/// <summary>
/// Narrow windows (phase O2.6): when the groups do not fit, groups of low priority move into the overflow menu at the
/// right end of the left part, lowest priority first (equal priority: the one further right first), until the rest
/// plus the "…" button fits. Pinned groups (page number, search, the sidebar switch) never move. Nothing is lost: every
/// visible group is either shown or in the overflow, both in toolbar order.
/// </summary>
public static class ToolbarOverflow
{
    public static ToolbarOverflowResult Compute(IReadOnlyList<ToolbarGroupWidth> groups, double available, double overflowButtonWidth)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var order = ToolbarConfiguration.Groups.Select(g => g.Group).ToList();
        var visible = groups.Where(g => g.Visible).OrderBy(g => order.IndexOf(g.Group)).ToList();
        var total = visible.Sum(g => Math.Max(0, g.Width));
        if (total <= available + 0.5)
        {
            return new ToolbarOverflowResult(visible.Select(g => g.Group).ToList(), Array.Empty<ToolbarGroup>());
        }

        var budget = available - overflowButtonWidth;
        var candidates = visible
            .Where(g => ToolbarConfiguration.Get(g.Group).Priority < ToolbarConfiguration.Pinned)
            .OrderBy(g => ToolbarConfiguration.Get(g.Group).Priority)
            .ThenByDescending(g => order.IndexOf(g.Group))
            .ToList();
        var moved = new HashSet<ToolbarGroup>();
        foreach (var g in candidates)
        {
            if (total <= budget + 0.5)
            {
                break;
            }

            moved.Add(g.Group);
            total -= Math.Max(0, g.Width);
        }

        return new ToolbarOverflowResult(
            visible.Where(g => !moved.Contains(g.Group)).Select(g => g.Group).ToList(),
            visible.Where(g => moved.Contains(g.Group)).Select(g => g.Group).ToList());
    }
}
