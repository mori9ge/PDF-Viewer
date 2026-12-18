namespace PdfViewer.Core.Sessions;

/// <summary>
/// File paths of open documents compared the way Windows does: absolute, with "." and ".." resolved, without trailing
/// separators, case-insensitive. Used to find a document that is already open in a window (no duplicate tabs).
/// </summary>
public static class SessionPath
{
    /// <summary>The comparer for normalized paths (Windows file names are case-insensitive).</summary>
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Normalized absolute path; null for null, empty or invalid input.</summary>
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(path.Trim().Trim('"'));
            var root = Path.GetPathRoot(full) ?? string.Empty;
            return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return null;
        }
    }

    /// <summary>Whether two paths denote the same file (after normalization). Null never equals anything.</summary>
    public static bool AreSame(string? a, string? b)
    {
        var na = Normalize(a);
        var nb = Normalize(b);
        return na is not null && nb is not null && Comparer.Equals(na, nb);
    }
}
