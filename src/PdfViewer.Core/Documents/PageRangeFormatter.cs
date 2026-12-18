using System.Text;

namespace PdfViewer.Core.Documents;

/// <summary>File names for exported pages: <c>Bericht_Seiten_3-5.pdf</c>, ranges merged, shortened for many pages.</summary>
public static class PageRangeFormatter
{
    /// <summary>At most this many ranges appear in a file name; the rest is summarized.</summary>
    public const int MaxRangesInName = 3;

    /// <summary>"3-5,8,10-12" for 1-based page numbers (any order, duplicates ignored).</summary>
    public static string FormatRanges(IEnumerable<int> pageNumbers, int maxRanges = int.MaxValue)
    {
        var ranges = ToRanges(pageNumbers);
        var sb = new StringBuilder();
        for (var i = 0; i < Math.Min(ranges.Count, maxRanges); i++)
        {
            if (sb.Length > 0)
            {
                sb.Append(',');
            }

            var (from, to) = ranges[i];
            sb.Append(from);
            if (to > from)
            {
                sb.Append('-').Append(to);
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// <c>{baseName}_Seite_7.pdf</c>, <c>{baseName}_Seiten_3-5,8.pdf</c>; with more than <see cref="MaxRangesInName"/>
    /// ranges: <c>{baseName}_Seiten_1-2,4,6_und_9_weitere.pdf</c>.
    /// </summary>
    /// <param name="baseName">Name of the document without extension (unsafe characters are the caller's business).</param>
    /// <param name="pageNumbers">1-based page numbers as displayed.</param>
    public static string ExportFileName(string baseName, IReadOnlyCollection<int> pageNumbers)
    {
        var pages = pageNumbers.Distinct().Order().ToList();
        if (pages.Count == 1)
        {
            return $"{baseName}_Seite_{pages[0]}.pdf";
        }

        var ranges = ToRanges(pages);
        var shown = FormatRanges(pages, MaxRangesInName);
        if (ranges.Count <= MaxRangesInName)
        {
            return $"{baseName}_Seiten_{shown}.pdf";
        }

        var listed = ranges.Take(MaxRangesInName).Sum(r => r.To - r.From + 1);
        return $"{baseName}_Seiten_{shown}_und_{pages.Count - listed}_weitere.pdf";
    }

    private static List<(int From, int To)> ToRanges(IEnumerable<int> pageNumbers)
    {
        var ranges = new List<(int From, int To)>();
        foreach (var p in pageNumbers.Distinct().Order())
        {
            if (ranges.Count > 0 && ranges[^1].To == p - 1)
            {
                ranges[^1] = (ranges[^1].From, p);
            }
            else
            {
                ranges.Add((p, p));
            }
        }

        return ranges;
    }
}
