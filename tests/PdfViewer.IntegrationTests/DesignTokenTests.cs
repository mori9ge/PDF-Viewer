using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using PdfViewer.App.Theme;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Theming;
using P = PdfViewer.App.Theme.ThemePalette;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.IntegrationTests;

/// <summary>
/// M7, decision 158: the colors of the light and the dark theme meet WCAG AA (text 4.5:1, icons and control borders 3:1) on every surface they are used on,
/// and the surface around the document takes its colors only from the tokens (no color literals scattered in the code).
/// </summary>
public partial class DesignTokenTests
{
    public static TheoryData<string, string, double> Pairs() => new()
    {
        // Text on the surfaces.
        { nameof(P.TextPrimary), nameof(P.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.LayerBackground), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.ChromeBackground), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.AccentSubtle), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.InfoBackground), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.CautionBackground), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.CriticalBackground), ColorContrast.TextMinimum },
        { nameof(P.TextPrimary), nameof(P.ControlHover), ColorContrast.TextMinimum },
        { nameof(P.TextSecondary), nameof(P.ControlPressed), ColorContrast.TextMinimum },
        { nameof(P.TextSecondary), nameof(P.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(P.TextSecondary), nameof(P.LayerBackground), ColorContrast.TextMinimum },
        { nameof(P.TextSecondary), nameof(P.ChromeBackground), ColorContrast.TextMinimum },
        { nameof(P.TextSecondary), nameof(P.DocumentBackground), ColorContrast.TextMinimum },
        { nameof(P.TextSecondary), nameof(P.AccentSubtle), ColorContrast.TextMinimum },
        { nameof(P.Accent), nameof(P.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(P.Accent), nameof(P.LayerBackground), ColorContrast.TextMinimum },
        { nameof(P.Accent), nameof(P.AccentSubtle), ColorContrast.TextMinimum },
        { nameof(P.TextOnAccent), nameof(P.Accent), ColorContrast.TextMinimum },
        { nameof(P.TextOnAccent), nameof(P.AccentHover), ColorContrast.TextMinimum },
        { nameof(P.TextOnAccent), nameof(P.AccentPressed), ColorContrast.TextMinimum },
        { nameof(P.Critical), nameof(P.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(P.Critical), nameof(P.CriticalBackground), ColorContrast.TextMinimum },
        { nameof(P.Caution), nameof(P.SurfaceBackground), ColorContrast.TextMinimum },
        { nameof(P.Caution), nameof(P.ChromeBackground), ColorContrast.TextMinimum },
        { nameof(P.Caution), nameof(P.CautionBackground), ColorContrast.TextMinimum },

        // Borders of check boxes, switches, field underlines, focus rings, the accent as an indicator.
        { nameof(P.ControlStrongStroke), nameof(P.SurfaceBackground), ColorContrast.NonTextMinimum },
        { nameof(P.ControlStrongStroke), nameof(P.LayerBackground), ColorContrast.NonTextMinimum },
        { nameof(P.ControlStrongStroke), nameof(P.ChromeBackground), ColorContrast.NonTextMinimum },
        { nameof(P.Accent), nameof(P.DocumentBackground), ColorContrast.NonTextMinimum },
        { nameof(P.TextPrimary), nameof(P.DocumentBackground), ColorContrast.NonTextMinimum },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Token_pairs_meet_wcag_aa(string foreground, string background, double minimum)
    {
        foreach (var palette in new[] { P.Light, P.Dark })
        {
            var ratio = ColorContrast.Ratio(Rgb(Token(palette, foreground)), Rgb(Token(palette, background)));
            Assert.True(ratio >= minimum, $"{palette.Theme}: {foreground} on {background}: {ratio:F2}:1, needs {minimum}:1");
        }
    }

    /// <summary>
    /// The contrast themes of Windows 11 (window, text, highlight, highlighted text, disabled text): every pair stays
    /// readable with the palette derived from them, whichever the user has chosen.
    /// </summary>
    [Theory]
    [InlineData("#202020", "#FFFFFF", "#8EE3F0", "#263B50", "#A6A6A6")] // Wasser
    [InlineData("#FFFAEF", "#3D3D3D", "#903909", "#FFF5E3", "#676767")] // Wüste
    [InlineData("#2D3236", "#FFFFFF", "#A1BFDE", "#212D3B", "#A6A6A6")] // Dämmerung
    [InlineData("#000000", "#FFFFFF", "#D6B4FD", "#2B2B2B", "#A6A6A6")] // Nachthimmel
    public void Contrast_themes_stay_readable(string window, string text, string highlight, string highlightText, string disabled)
    {
        var palette = P.ForContrast(Parse(window), Parse(text), Parse(highlight), Parse(highlightText), Parse(disabled));
        Assert.Equal(EffectiveTheme.HighContrast, palette.Theme);
        Assert.Equal(Parse(window), palette.SurfaceBackground);
        Assert.Equal(Parse(text), palette.TextPrimary);
        foreach (var row in Pairs())
        {
            var (foreground, background, minimum) = ((string)row[0], (string)row[1], (double)row[2]);
            var ratio = ColorContrast.Ratio(Rgb(Token(palette, foreground)), Rgb(Token(palette, background)));

            // The selection color as text or line needs 3:1; Windows itself guarantees no more for it.
            minimum = foreground == nameof(P.Accent) ? ColorContrast.NonTextMinimum : minimum;
            Assert.True(ratio >= minimum, $"{foreground} on {background}: {ratio:F2}:1, needs {minimum}:1");
        }
    }

    [Fact]
    public void Disabled_text_and_icons_stay_recognizable_in_the_dark_theme()
    {
        foreach (var background in new[] { P.Dark.SurfaceBackground, P.Dark.LayerBackground, P.Dark.ChromeBackground, P.Dark.Divider })
        {
            Assert.True(ColorContrast.Ratio(Rgb(P.Dark.TextDisabled), Rgb(background)) >= ColorContrast.NonTextMinimum);
        }
    }

    [Fact]
    public void Text_on_hover_and_pressed_entries_meets_wcag_aa()
    {
        // Translucent hover/pressed fills over every surface (lists, tree, menus, toolbar buttons).
        foreach (var p in new[] { P.Light, P.Dark })
        {
            foreach (var fill in new[] { p.SubtleHover, p.SubtlePressed })
            {
                foreach (var surface in new[] { p.LayerBackground, p.SurfaceBackground })
                {
                    var background = ColorContrast.Over((fill.A, fill.R, fill.G, fill.B), Rgb(surface));
                    Assert.True(ColorContrast.Ratio(Rgb(p.TextPrimary), background) >= ColorContrast.TextMinimum);
                    Assert.True(ColorContrast.Ratio(Rgb(p.TextSecondary), background) >= ColorContrast.TextMinimum);
                }
            }
        }
    }

    [Fact]
    public void Selected_text_in_fields_stays_readable()
    {
        // WPF draws the selection brush above the text with 40 % opacity: it tints text and background.
        foreach (var p in new[] { P.Light, P.Dark })
        {
            var tint = ((byte)102, p.FieldSelection.R, p.FieldSelection.G, p.FieldSelection.B);
            var text = ColorContrast.Over(tint, Rgb(p.TextPrimary));
            var background = ColorContrast.Over(tint, Rgb(p.SurfaceBackground));
            var ratio = ColorContrast.Ratio(text, background);
            Assert.True(ratio >= ColorContrast.TextMinimum, $"{p.Theme}: {ratio:F2}:1");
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
            ["Printing/PrintPreviewRenderer.cs"] = 1, // the paper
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

    /// <summary>
    /// A brush of the current theme kept in a field stays in the old theme after a switch, and a message box of Windows knows no
    /// dark theme (decisions 159, 160).
    /// </summary>
    [Fact]
    public void Theme_brushes_are_not_kept_and_messages_use_the_own_dialog()
    {
        var themed = typeof(DesignTokens).GetProperties().Where(p => typeof(Brush).IsAssignableFrom(p.PropertyType) || p.PropertyType == typeof(Pen)).Select(p => p.Name).ToList();
        Assert.Contains(nameof(DesignTokens.AccentBrush), themed);
        var kept = new Regex(@"\breadonly\b[^;=]*=[^;>]*DesignTokens\.(" + string.Join('|', themed) + @")\b");
        var app = Path.Combine(RepositoryRoot(), "src", "PdfViewer.App");
        foreach (var file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, file).Replace('\\', '/');
            if (relative.StartsWith("obj/", StringComparison.Ordinal) || relative.StartsWith("bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var code = File.ReadAllText(file);
            Assert.False(kept.IsMatch(code), $"{relative}: a brush or pen of the current theme is kept in a field ({kept.Match(code).Value})");
            Assert.True(relative == "App.xaml.cs" || !code.Contains("MessageBox.Show(", StringComparison.Ordinal), $"{relative}: use MessageDialog or ConfirmDialog");
        }
    }

    private static Color Token(P palette, string name) => (Color)typeof(P).GetProperty(name)!.GetValue(palette)!;

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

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
