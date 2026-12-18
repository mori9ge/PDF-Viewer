namespace PdfViewer.Core.Text;

/// <summary>
/// Sorts indices by two precomputed keys (phase J3.2, decision 69). The layout sorted index arrays with comparison delegates
/// that read the keys from arrays on every comparison; profiling showed about 40 % of the layout time there. Here the keys
/// are copied once into an array of structs that is sorted with a struct comparer (inlined by the JIT, no delegate call,
/// no bounds checks into other arrays). Ties of both keys are broken by <c>Tie</c>, so the order is total and does not
/// depend on the sort algorithm.
/// </summary>
internal static class KeySort
{
    /// <summary>
    /// Sorts <paramref name="items"/> in place by (<paramref name="primary"/>, <paramref name="secondary"/>, <paramref name="tie"/>)
    /// of each item, compared with <see cref="double.CompareTo(double)"/> and <see cref="int.CompareTo(int)"/> like the former
    /// comparison delegates.
    /// </summary>
    public static void Sort(Span<int> items, Func<int, double> primary, Func<int, double> secondary, Func<int, int> tie)
    {
        if (items.Length < 2)
        {
            return;
        }

        var entries = new Entry[items.Length];
        for (var k = 0; k < items.Length; k++)
        {
            var item = items[k];
            entries[k] = new Entry(primary(item), secondary(item), tie(item), item);
        }

        entries.AsSpan().Sort(default(EntryComparer));
        for (var k = 0; k < items.Length; k++)
        {
            items[k] = entries[k].Item;
        }
    }

    /// <summary>
    /// Sorts <paramref name="items"/> in place by (<paramref name="group"/>, <paramref name="key"/>, item): first by the group
    /// alone (a primitive key sort), then each group by key and item. The same order as <see cref="Sort"/> with these keys,
    /// with fewer comparisons when there are many small groups (characters of a page grouped by their code).
    /// </summary>
    public static void SortGrouped(Span<int> items, Func<int, char> group, Func<int, double> key)
    {
        if (items.Length < 2)
        {
            return;
        }

        var groups = new char[items.Length];
        for (var k = 0; k < items.Length; k++)
        {
            groups[k] = group(items[k]);
        }

        groups.AsSpan().Sort(items);
        var start = 0;
        for (var k = 1; k <= items.Length; k++)
        {
            if (k == items.Length || groups[k] != groups[start])
            {
                Sort(items[start..k], key, static i => 0, static i => i);
                start = k;
            }
        }
    }

    private readonly record struct Entry(double Primary, double Secondary, int Tie, int Item);

    private readonly struct EntryComparer : IComparer<Entry>
    {
        public int Compare(Entry x, Entry y)
        {
            var c = x.Primary.CompareTo(y.Primary);
            if (c != 0)
            {
                return c;
            }

            c = x.Secondary.CompareTo(y.Secondary);
            return c != 0 ? c : x.Tie.CompareTo(y.Tie);
        }
    }
}
