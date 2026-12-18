using PdfViewer.Core.Links;

namespace PdfViewer.Tests;

/// <summary>L5: reading an outline tree with protection against cycles, deep and large trees.</summary>
public class OutlineBuilderTests
{
    /// <summary>A synthetic outline: node id → (title, target page or -1, first child, next sibling), 0 = none; root's first child is <see cref="First"/>.</summary>
    private sealed class Tree : IOutlineSource<string>
    {
        public Dictionary<int, (string Title, int Page, int First, int Next)> Nodes { get; } = new();

        public int First { get; set; }

        public string? FirstChild(string? parent) => Id(parent is null ? First : Nodes[int.Parse(parent, System.Globalization.CultureInfo.InvariantCulture)].First);

        public string? NextSibling(string node) => Id(Nodes[N(node)].Next);

        public long Identity(string node) => N(node);

        public string Title(string node) => Nodes[N(node)].Title;

        public LinkDestination? Destination(string node) => Nodes[N(node)].Page >= 0 ? new LinkDestination(Nodes[N(node)].Page, null, 700) : null;

        private static int N(string node) => int.Parse(node, System.Globalization.CultureInfo.InvariantCulture);

        private static string? Id(int n) => n == 0 ? null : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void Levels_titles_and_targets_are_read_in_file_order()
    {
        var tree = new Tree { First = 1 };
        tree.Nodes[1] = ("Kapitel 1", 0, 2, 4);
        tree.Nodes[2] = ("1.1 Grundlagen", 1, 3, 0);
        tree.Nodes[3] = ("1.1.1 Übersicht", 1, 0, 0);
        tree.Nodes[4] = ("Kapitel 2", 2, 0, 0);

        var outline = OutlineBuilder.Build(7, tree);

        Assert.Equal(7, outline.SourceId);
        Assert.Equal(4, outline.Count);
        Assert.False(outline.Truncated);
        Assert.Equal(new[] { "Kapitel 1", "Kapitel 2" }, outline.Roots.Select(r => r.Title));
        var deepest = outline.Roots[0].Children[0].Children[0];
        Assert.Equal("1.1.1 Übersicht", deepest.Title);
        Assert.Equal(2, deepest.Level);
        Assert.Equal(new LinkDestination(1, null, 700), deepest.Destination);
    }

    [Fact]
    public void A_cycle_ends_the_branch_instead_of_looping()
    {
        var tree = new Tree { First = 1 };
        tree.Nodes[1] = ("A", 0, 2, 3);
        tree.Nodes[2] = ("A.1", 0, 1, 0); // child points back to its parent
        tree.Nodes[3] = ("B", 1, 0, 1);   // sibling chain loops back

        var outline = OutlineBuilder.Build(1, tree);

        Assert.True(outline.Truncated);
        Assert.Equal(3, outline.Count);
        Assert.Equal(new[] { "A", "B" }, outline.Roots.Select(r => r.Title));
        Assert.Empty(outline.Roots[0].Children[0].Children);
    }

    [Fact]
    public void Deep_and_large_trees_stop_at_the_limits()
    {
        var deep = new Tree { First = 1 };
        for (var i = 1; i <= 100; i++)
        {
            deep.Nodes[i] = ($"Ebene {i}", 0, i < 100 ? i + 1 : 0, 0);
        }

        var d = OutlineBuilder.Build(1, deep);
        Assert.True(d.Truncated);
        Assert.Equal(OutlineBuilder.MaxDepth, d.Count);

        var wide = new Tree { First = 1 };
        for (var i = 1; i <= OutlineBuilder.MaxEntries + 50; i++)
        {
            wide.Nodes[i] = ($"Eintrag {i}", 0, 0, i < OutlineBuilder.MaxEntries + 50 ? i + 1 : 0);
        }

        var w = OutlineBuilder.Build(1, wide);
        Assert.True(w.Truncated);
        Assert.Equal(OutlineBuilder.MaxEntries, w.Count);
    }

    [Fact]
    public void Entries_without_a_valid_target_are_kept_but_have_no_target()
    {
        var entry = new OutlineEntry("Kaputt", new LinkDestination(99, null, null), 0, Array.Empty<OutlineEntry>());

        Assert.False(entry.HasTarget(10));
        Assert.True(entry.HasTarget(100));
        Assert.False(new OutlineEntry("Ohne Ziel", null, 0, Array.Empty<OutlineEntry>()).HasTarget(10));
    }

    [Theory]
    [InlineData("  Kapitel\r\n 1\t ", "Kapitel 1")]
    [InlineData("", "(ohne Titel)")]
    [InlineData(null, "(ohne Titel)")]
    public void Titles_are_cleaned(string? title, string expected)
    {
        Assert.Equal(expected, OutlineBuilder.CleanTitle(title));
        Assert.Equal(OutlineBuilder.MaxTitleLength, OutlineBuilder.CleanTitle(new string('x', 1000)).Length);
    }

    [Fact]
    public void An_empty_outline_has_no_entries()
    {
        Assert.False(OutlineBuilder.Build(1, new Tree { First = 0 }).HasEntries);
        Assert.False(DocumentOutline.Empty(3).HasEntries);
    }
}
