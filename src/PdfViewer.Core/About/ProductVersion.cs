using System.Globalization;

namespace PdfViewer.Core.About;

/// <summary>
/// The product version as "Über PDF-Viewer" shows it (decision 105): the plain version from Directory.Build.props,
/// e.g. "1.0.0", without a Git commit. The build writes no build metadata into the informational version; should one
/// appear anyway ("1.0.0+…", e.g. from an SDK default), it is cut off, so the commit never shows up in the version.
/// </summary>
/// <param name="Version">The version without build metadata, e.g. "1.0.0" or "1.1.0-beta.2".</param>
public sealed record ProductVersion(string Version)
{
    /// <summary>
    /// Reads an informational version such as "1.0.0" and drops build metadata after "+". Empty input falls back to
    /// <paramref name="fallback"/> (the assembly version, at most three parts).
    /// </summary>
    public static ProductVersion Parse(string? informationalVersion, Version? fallback = null)
    {
        var text = informationalVersion?.Trim() ?? string.Empty;
        var plus = text.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            text = text[..plus];
        }

        return new ProductVersion(text.Length > 0 ? text : FallbackText(fallback));
    }

    /// <summary>"Version 1.0.0".</summary>
    public string DisplayText => string.Create(CultureInfo.InvariantCulture, $"Version {Version}");

    private static string FallbackText(Version? fallback) =>
        fallback is null ? "0.0.0" : fallback.ToString(fallback.Build >= 0 ? 3 : 2);
}
