using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// O2: every icon character the app uses (XAML <c>&amp;#xE…;</c>, C# <c>\uE…</c>) exists in Segoe Fluent Icons
/// (Windows 11) and in Segoe MDL2 Assets (the fallback on Windows 10), so no button shows an empty box on either system.
/// A font that is not installed on the test machine is skipped (both are installed on Windows 11).
/// </summary>
public sealed partial class IconGlyphTests
{
    [Fact]
    public void All_icons_exist_in_both_icon_fonts()
    {
        var glyphs = UsedGlyphs();
        Assert.Contains('\uE7A7', glyphs.Keys); // undo
        Assert.Contains('\uE7A6', glyphs.Keys); // redo
        Assert.Contains('\uE712', glyphs.Keys); // "…" of the toolbar

        var checkedFonts = 0;
        foreach (var family in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            if (!new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var face)
                || !string.Equals(face.FamilyNames.Values.FirstOrDefault(), family, StringComparison.OrdinalIgnoreCase))
            {
                continue; // not installed here
            }

            checkedFonts++;
            var missing = glyphs.Where(g => !face.CharacterToGlyphMap.ContainsKey(g.Key)).Select(g => $"U+{(int)g.Key:X4} ({g.Value})").ToList();
            Assert.True(missing.Count == 0, $"{family} lacks: {string.Join(", ", missing)}");
        }

        Assert.True(checkedFonts > 0, "neither icon font is installed");
    }

    /// <summary>Private-use characters (U+E000–U+F8FF) in the app's XAML and C# files, with the first file using each.</summary>
    private static Dictionary<char, string> UsedGlyphs()
    {
        var app = Path.Combine(RepositoryRoot(), "src", "PdfViewer.App");
        var glyphs = new Dictionary<char, string>();
        foreach (var file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, file).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var regex = file.EndsWith(".xaml", StringComparison.Ordinal) ? XamlGlyph() : file.EndsWith(".cs", StringComparison.Ordinal) ? CodeGlyph() : null;
            if (regex is null)
            {
                continue;
            }

            foreach (Match m in regex.Matches(File.ReadAllText(file)))
            {
                var c = (char)Convert.ToInt32(m.Groups[1].Value, 16);
                if (c is >= '\uE000' and <= '\uF8FF')
                {
                    glyphs.TryAdd(c, relative);
                }
            }
        }

        return glyphs;
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("repository root not found");
    }

    [GeneratedRegex(@"&#x([0-9A-Fa-f]{4});")]
    private static partial Regex XamlGlyph();

    [GeneratedRegex(@"\\u([0-9A-Fa-f]{4})")]
    private static partial Regex CodeGlyph();
}
