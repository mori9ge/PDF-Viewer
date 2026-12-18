using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using PdfViewer.App.Theme;
using PdfViewer.Core.Rendering;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// M7: the design tokens meet WCAG AA (text 4.5:1, icons and control borders 3:1) on every surface they are used on,
/// and the surface around the document takes its colors only from the tokens (no color literals scattered in the code).
/// </summary>
public partial class DesignTokenTests
{
    public static TheoryData<string, string, double> Pairs() => new()
    {
        // Text on the surfaces.
        { nameof(T.TextPrimary), nameof(T.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(T.TextPrimary), nameof(T.LayerBackground), ColorContrast.TextMinimum },
        { nameof(T.TextPrimary), nameof(T.ChromeBackground), ColorContrast.TextMinimum },
        { nameof(T.TextPrimary), nameof(T.AccentSubtle), ColorContrast.TextMinimum },
        { nameof(T.TextPrimary), nameof(T.InfoBackground), ColorContrast.TextMinimum },
        { nameof(T.TextPrimary), nameof(T.CautionBackground), ColorContrast.TextMinimum },
        { nameof(T.TextSecondary), nameof(T.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(T.TextSecondary), nameof(T.LayerBackground), ColorContrast.TextMinimum },
        { nameof(T.TextSecondary), nameof(T.ChromeBackground), ColorContrast.TextMinimum },
        { nameof(T.TextSecondary), nameof(T.DocumentBackground), ColorContrast.TextMinimum },
        { nameof(T.TextSecondary), nameof(T.AccentSubtle), ColorContrast.TextMinimum },
        { nameof(T.Accent), nameof(T.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(T.Accent), nameof(T.LayerBackground), ColorContrast.TextMinimum },
        { nameof(T.Accent), nameof(T.AccentSubtle), ColorContrast.TextMinimum },
        { nameof(T.TextOnAccent), nameof(T.Accent), ColorContrast.TextMinimum },
        { nameof(T.TextOnAccent), nameof(T.AccentHover), ColorContrast.TextMinimum },
        { nameof(T.TextOnAccent), nameof(T.AccentPressed), ColorContrast.TextMinimum },
        { nameof(T.Critical), nameof(T.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(T.Critical), nameof(T.CriticalBackground), ColorContrast.TextMinimum },
        { nameof(T.Caution), nameof(T.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(T.Caution), nameof(T.ChromeBackground), ColorContrast.TextMinimum },
        { nameof(T.Caution), nameof(T.CautionBackground), ColorContrast.TextMinimum },

        // Borders of check boxes, switches, field underlines, focus rings, the accent as an indicator.
        { nameof(T.ControlStrongStroke), nameof(T.SurfaceBackground), ColorContrast.NonTextMinimum },
        { nameof(T.ControlStrongStroke), nameof(T.LayerBackground), ColorContrast.NonTextMinimum },
        { nameof(T.ControlStrongStroke), nameof(T.ChromeBackground), ColorContrast.NonTextMinimum },
        { nameof(T.Accent), nameof(T.DocumentBackground), ColorContrast.NonTextMinimum },
        { nameof(T.TextPrimary), nameof(T.DocumentBackground), ColorContrast.NonTextMinimum },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Token_pairs_meet_wcag_aa(string foreground, string background, double minimum)
    {
        var ratio = ColorContrast.Ratio(Rgb(Token(foreground)), Rgb(Token(background)));
        Assert.True(ratio >= minimum, $"{foreground} on {background}: {ratio:F2}:1, needs {minimum}:1");
    }

    [Fact]
    public void Text_on_hover_and_pressed_entries_meets_wcag_aa()
    {
        // Translucent hover/pressed fills over the layer (lists, tree, toolbar buttons).
        foreach (var fill in new[] { T.SubtleHover, T.SubtlePressed })
        {
            var background = ColorContrast.Over((fill.A, fill.R, fill.G, fill.B), Rgb(T.LayerBackground));
            Assert.True(ColorContrast.Ratio(Rgb(T.TextPrimary), background) >= ColorContrast.TextMinimum);
            Assert.True(ColorContrast.Ratio(Rgb(T.TextSecondary), background) >= ColorContrast.TextMinimum);
        }
    }

    [Fact]
    public void Search_markers_keep_black_text_readable_and_differ_from_each_other()
    {
        // Multiplied onto the page: white paper becomes the marker color, black text stays black (M1).
        var hit = (T.SearchHit.R, T.SearchHit.G, T.SearchHit.B);
        var current = (T.SearchCurrentHit.R, T.SearchCurrentHit.G, T.SearchCurrentHit.B);
        Assert.True(ColorContrast.Ratio((0, 0, 0), hit) >= 7);
        Assert.True(ColorContrast.Ratio((0, 0, 0), current) >= 7);
        Assert.NotEqual(T.SearchHit, T.SearchCurrentHit);
        Assert.True(Math.Abs(T.SearchHit.G - T.SearchCurrentHit.G) >= 40, "the current hit must be clearly more orange");
    }

    [Fact]
    public void Resources_hold_every_token_key()
    {
        var resources = new System.Windows.ResourceDictionary();
        ThemeResources.Install(resources);
        foreach (var field in typeof(ThemeKeys).GetFields())
        {
            Assert.True(resources.Contains(field.GetValue(null)!), field.Name);
        }
    }

    /// <summary>
    /// Color literals in the app only where they are not part of the surface: document content (paper white, ink, a
    /// form field's own colors, the user's marker colors), the diagnostics overlays and the eraser cursor. A new literal
    /// anywhere else fails here: it belongs into <see cref="DesignTokens"/>.
    /// </summary>
    [Fact]
    public void Surface_colors_come_only_from_the_tokens()
    {
        var app = Path.Combine(RepositoryRoot(), "src", "PdfViewer.App");
        var allowed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Viewing/PdfCanvas.Debug.cs"] = 3, // debug overlay (F12)
            ["Viewing/PdfCanvas.TextDebug.cs"] = 7, // text classification overlay (Shift+F12)
            ["Viewing/AnnotationVisuals.cs"] = 4, // annotation colors of the document, eraser cursor
            ["Viewing/PdfCanvas.Forms.cs"] = 2, // the field's own background and text color
            ["Printing/PrintPreviewControl.cs"] = 1, // the paper
            ["Printing/PrintPreviewRenderer.cs"] = 1, // the paper
            ["MainWindow.Pen.cs"] = 1, // ink sample of a pen width
            ["MainWindow.xaml"] = 3, // initial user colors of the highlighter, pen and text color bars
        };
        var found = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(app, "*.*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, file).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal)
                || relative.StartsWith("Theme/", StringComparison.Ordinal) || relative.StartsWith("Diagnostics/", StringComparison.Ordinal))
            {
                continue;
            }

            var regex = file.EndsWith(".cs", StringComparison.Ordinal) ? CodeColor() : file.EndsWith(".xaml", StringComparison.Ordinal) ? XamlColor() : null;
            if (regex is null)
            {
                continue;
            }

            var count = regex.Count(File.ReadAllText(file));
            if (count > 0)
            {
                found[relative] = count;
            }
        }

        foreach (var (file, count) in found)
        {
            Assert.True(allowed.TryGetValue(file, out var limit) && count <= limit, $"{file}: {count} color literal(s); take the color from DesignTokens");
        }
    }

    private static Color Token(string name) =>
        (Color)typeof(DesignTokens).GetField(name)!.GetValue(null)!;

    private static (byte R, byte G, byte B) Rgb(Color c) => (c.R, c.G, c.B);

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "PdfViewer.App")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("repository root not found");
    }

    [GeneratedRegex(@"Color\.FromRgb\(|Color\.FromArgb\(|\bColors\.(?!Transparent)[A-Z]|\bBrushes\.(?!Transparent)[A-Z]|SystemColors\.")]
    private static partial Regex CodeColor();

    [GeneratedRegex(@"#[0-9A-Fa-f]{6,8}\b|=""(Black|White|Red|Gray|Yellow|Orange|Blue)""|SystemColors")]
    private static partial Regex XamlColor();
}
