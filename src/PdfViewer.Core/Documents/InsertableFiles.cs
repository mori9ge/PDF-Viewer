namespace PdfViewer.Core.Documents;

/// <summary>What a file can be inserted as.</summary>
public enum InsertableKind
{
    Unsupported,
    Pdf,
    Image,
}

/// <summary>Classification and ordering of files that are inserted into a document (dialog, drag and drop).</summary>
public static class InsertableFiles
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".bmp", ".dib", ".tif", ".tiff", ".gif", ".webp",
    };

    /// <summary>File dialog filter for all insertable files.</summary>
    public const string DialogFilter =
        "PDF und Bilder|*.pdf;*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.tif;*.tiff;*.gif;*.webp|PDF-Dokumente (*.pdf)|*.pdf|Bilder|*.png;*.jpg;*.jpeg;*.jpe;*.jfif;*.bmp;*.dib;*.tif;*.tiff;*.gif;*.webp|Alle Dateien (*.*)|*.*";

    public static InsertableKind Classify(string path)
    {
        var extension = Path.GetExtension(path);
        if (string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return InsertableKind.Pdf;
        }

        return ImageExtensions.Contains(extension) ? InsertableKind.Image : InsertableKind.Unsupported;
    }

    /// <summary>
    /// Splits files into supported ones (sorted by file name like Explorer: numbers by value, case-insensitive) and
    /// unsupported ones (order kept).
    /// </summary>
    public static (IReadOnlyList<string> Supported, IReadOnlyList<string> Unsupported) Partition(IEnumerable<string> paths)
    {
        var supported = new List<string>();
        var unsupported = new List<string>();
        foreach (var p in paths)
        {
            (Classify(p) == InsertableKind.Unsupported ? unsupported : supported).Add(p);
        }

        supported.Sort((a, b) => NaturalFileNameComparer.Instance.Compare(Path.GetFileName(a), Path.GetFileName(b)));
        return (supported, unsupported);
    }
}

/// <summary>
/// Compares file names like Windows Explorer does: case-insensitive, digit runs compared by their numeric value
/// ("Scan 2" before "Scan 10").
/// </summary>
public sealed class NaturalFileNameComparer : IComparer<string>
{
    public static NaturalFileNameComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                var si = i;
                var sj = j;
                while (i < x.Length && char.IsDigit(x[i]))
                {
                    i++;
                }

                while (j < y.Length && char.IsDigit(y[j]))
                {
                    j++;
                }

                // Compare digit runs by value: strip leading zeros, then length, then digits.
                var a = x.AsSpan(si, i - si).TrimStart('0');
                var b = y.AsSpan(sj, j - sj).TrimStart('0');
                var c = a.Length != b.Length ? a.Length.CompareTo(b.Length) : a.CompareTo(b, StringComparison.Ordinal);
                if (c != 0)
                {
                    return c;
                }

                continue;
            }

            var cc = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
            if (cc != 0)
            {
                return cc;
            }

            i++;
            j++;
        }

        var rest = (x.Length - i).CompareTo(y.Length - j);
        return rest != 0 ? rest : string.CompareOrdinal(x, y);
    }
}
