using System.Text;
using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Printing;

/// <summary>
/// Name of a print job in the Windows queue: <c>Bericht – Seiten 3-5</c>, <c>Bericht – Seite 7</c>, the whole document
/// just <c>Bericht</c>. Ranges are merged (<see cref="PageRangeFormatter"/>), many ranges are shortened
/// (<c>Bericht – Seiten 1-2, 4, 6 und 9 weitere</c>), and the name stays below <see cref="MaxLength"/> characters.
/// </summary>
public static class PrintJobName
{
    public const int MaxLength = 120;
    public const int MaxRanges = 3;

    /// <param name="documentName">File name of the document (an extension .pdf is dropped).</param>
    /// <param name="pageNumbers">Printed pages, 1-based (any order, duplicates allowed).</param>
    /// <param name="pageCount">Pages of the document.</param>
    public static string Format(string documentName, IReadOnlyCollection<int> pageNumbers, int pageCount)
    {
        var name = documentName.Trim();
        if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        if (name.Length == 0)
        {
            name = "Dokument";
        }

        var unique = pageNumbers.Distinct().Order().ToList();
        string suffix;
        if (unique.Count == 0 || (unique.Count == pageCount && unique[0] == 1 && unique[^1] == pageCount))
        {
            suffix = string.Empty;
        }
        else if (unique.Count == 1)
        {
            suffix = $" – Seite {unique[0]}";
        }
        else
        {
            var ranges = PageRangeFormatter.FormatRanges(unique).Split(',');
            var sb = new StringBuilder(" – Seiten ");
            sb.AppendJoin(", ", ranges.Take(MaxRanges));
            if (ranges.Length > MaxRanges)
            {
                var listed = ranges.Take(MaxRanges).Sum(CountPages);
                sb.Append(" und ").Append(unique.Count - listed).Append(" weitere");
            }

            suffix = sb.ToString();
        }

        var maxName = Math.Max(10, MaxLength - suffix.Length);
        if (name.Length > maxName)
        {
            name = name[..(maxName - 1)].TrimEnd() + "…";
        }

        return name + suffix;
    }

    private static int CountPages(string range)
    {
        var parts = range.Split('-');
        return parts.Length == 2 ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) - int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) + 1 : 1;
    }
}
