using System.Collections.Concurrent;
using System.Globalization;

namespace PdfViewer.Core.Diagnostics;

/// <summary>
/// The password-protected files of the process (decision 119): their paths and names never reach the log (each gets a
/// label such as <c>protected document #1</c>, stable for the life of the process) and they are never remembered as
/// last opened files. A file is registered as soon as it turns out to need a password, before anything is logged about
/// it, and stays registered (it may be opened again). Thread-safe.
/// </summary>
public sealed class ProtectedDocuments
{
    private readonly ConcurrentDictionary<string, string> _labels = new(StringComparer.OrdinalIgnoreCase);
    private int _count;

    /// <summary>The registry of the process (used by the log and by the settings).</summary>
    public static ProtectedDocuments Shared { get; } = new();

    public int Count => _labels.Count;

    /// <summary>Registers <paramref name="path"/> (no-op if known or empty) and returns its label.</summary>
    public string Register(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        return _labels.GetOrAdd(Normalize(path), _ =>
            "protected document #" + Interlocked.Increment(ref _count).ToString(CultureInfo.InvariantCulture));
    }

    public bool Contains(string? path) => !string.IsNullOrWhiteSpace(path) && _labels.ContainsKey(Normalize(path));

    /// <summary>Label of a registered path, or null.</summary>
    public string? LabelOf(string? path) =>
        !string.IsNullOrWhiteSpace(path) && _labels.TryGetValue(Normalize(path), out var label) ? label : null;

    /// <summary>Path → label of all registered files (a snapshot).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Snapshot() => _labels.ToArray();

    /// <summary>Full path for comparison (a relative path or one with "..\" still means the same file).</summary>
    private static string Normalize(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
