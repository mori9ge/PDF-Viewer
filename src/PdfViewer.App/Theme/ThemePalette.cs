using System.Windows;
using System.Windows.Media;
using PdfViewer.Core.Rendering;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Theme;

/// <summary>
/// The colors of the surface for one theme (decision 160): light (the look since M7), dark, and the colors of the
/// contrast theme of Windows. Everything else (type, spacing, radii) and everything that belongs to the page itself is
/// the same in every theme and stands in <see cref="DesignTokens"/>. The pairs used together are checked against WCAG AA
/// for light and dark by <c>DesignTokenTests</c>.
/// </summary>
internal sealed class ThemePalette
{
    public required EffectiveTheme Theme { get; init; }

    // ---------------------------------------------------------------- neutral surfaces

    /// <summary>Window chrome: header row with the tabs, status bar.</summary>
    public required Color ChromeBackground { get; init; }

    /// <summary>Layer above the chrome: toolbar, active tab, sidebar, dialog footers.</summary>
    public required Color LayerBackground { get; init; }

    /// <summary>Cards, popups, menus, input fields, dialog bodies.</summary>
    public required Color SurfaceBackground { get; init; }

    /// <summary>Behind the pages: main view and print preview.</summary>
    public required Color DocumentBackground { get; init; }

    /// <summary>Hover of subtle (borderless) buttons and list entries.</summary>
    public required Color SubtleHover { get; init; }

    /// <summary>Pressed subtle buttons; checked toggle buttons.</summary>
    public required Color SubtlePressed { get; init; }

    /// <summary>Hover of standard (bordered) buttons.</summary>
    public required Color ControlHover { get; init; }

    /// <summary>Pressed standard buttons.</summary>
    public required Color ControlPressed { get; init; }

    // ---------------------------------------------------------------- strokes

    /// <summary>Dividers, card borders, the edge of the sidebar.</summary>
    public required Color Divider { get; init; }

    /// <summary>Borders of buttons and input fields.</summary>
    public required Color ControlStroke { get; init; }

    /// <summary>Bottom line of input fields, outline of check boxes and switches (non-text contrast ≥ 3:1).</summary>
    public required Color ControlStrongStroke { get; init; }

    // ---------------------------------------------------------------- text

    public required Color TextPrimary { get; init; }

    /// <summary>Descriptions, hints, counters (≥ 4.5:1 on every surface above).</summary>
    public required Color TextSecondary { get; init; }

    /// <summary>Disabled text and icons (exempt from the contrast rule, still recognizable).</summary>
    public required Color TextDisabled { get; init; }

    public required Color TextOnAccent { get; init; }

    // ---------------------------------------------------------------- accent and states

    /// <summary>The one accent: primary buttons, focus, the current page, selected entries, switches.</summary>
    public required Color Accent { get; init; }

    public required Color AccentHover { get; init; }

    public required Color AccentPressed { get; init; }

    /// <summary>Background of a selected list or tree entry.</summary>
    public required Color AccentSubtle { get; init; }

    /// <summary>Selected text in input fields (WPF draws it above the text at 40 % opacity).</summary>
    public required Color FieldSelection { get; init; }

    /// <summary>Errors at a field (text and border).</summary>
    public required Color Critical { get; init; }

    public required Color CriticalBackground { get; init; }

    /// <summary>Warnings and hints that need attention (text).</summary>
    public required Color Caution { get; init; }

    public required Color CautionBackground { get; init; }

    /// <summary>Informational banners (form hint).</summary>
    public required Color InfoBackground { get; init; }

    /// <summary>Shadow color of popups, pages and thumbnails (used with an opacity).</summary>
    public required Color Shadow { get; init; }

    /// <summary>Soft shadow below pages and thumbnails.</summary>
    public required Color PageShadow { get; init; }

    /// <summary>Selected thumbnails (several pages marked in the sidebar).</summary>
    public required Color ThumbnailSelection { get; init; }

    /// <summary>
    /// Outline of colors the user picked where they lie on the surface (pen, marker, swatches): a black pen would vanish on a
    /// dark toolbar. Null: no outline needed.
    /// </summary>
    public Color? UserColorOutline { get; init; }

    /// <summary>The look since M7, modelled on Windows 11 (Fluent).</summary>
    public static ThemePalette Light { get; } = new()
    {
        Theme = EffectiveTheme.Light,
        ChromeBackground = Gray(0xF3),
        LayerBackground = Gray(0xF9),
        SurfaceBackground = Gray(0xFF),
        DocumentBackground = Rgb(0xE4, 0xE5, 0xE7),
        SubtleHover = Argb(0x0F, 0x00, 0x00, 0x00),
        SubtlePressed = Argb(0x1C, 0x00, 0x00, 0x00),
        ControlHover = Gray(0xF6),
        ControlPressed = Gray(0xEC),
        Divider = Gray(0xE1),
        ControlStroke = Gray(0xD0),
        ControlStrongStroke = Gray(0x80),
        TextPrimary = Gray(0x1B),
        TextSecondary = Gray(0x5C),
        TextDisabled = Gray(0xA0),
        TextOnAccent = Gray(0xFF),
        Accent = Rgb(0x00, 0x5F, 0xB8),
        AccentHover = Rgb(0x19, 0x6E, 0xBF),
        AccentPressed = Rgb(0x00, 0x4C, 0x93),
        AccentSubtle = Rgb(0xE6, 0xEF, 0xF8),
        FieldSelection = Rgb(0x00, 0x5F, 0xB8),
        Critical = Rgb(0xC4, 0x2B, 0x1C),
        CriticalBackground = Rgb(0xFD, 0xE7, 0xE9),
        Caution = Rgb(0x8A, 0x50, 0x00),
        CautionBackground = Rgb(0xFF, 0xF4, 0xCE),
        InfoBackground = Rgb(0xEB, 0xF3, 0xFC),
        Shadow = Gray(0x00),
        PageShadow = Argb(0x2C, 0x00, 0x00, 0x00),
        ThumbnailSelection = Argb(0x38, 0x00, 0x5F, 0xB8),
    };

    /// <summary>
    /// Dark gray steps instead of black (higher surfaces are lighter), a light accent with black text on it, as the dark
    /// Fluent theme does.
    /// </summary>
    public static ThemePalette Dark { get; } = new()
    {
        Theme = EffectiveTheme.Dark,
        ChromeBackground = Gray(0x20),
        LayerBackground = Gray(0x28),
        SurfaceBackground = Gray(0x2E),
        DocumentBackground = Gray(0x17),
        SubtleHover = Argb(0x14, 0xFF, 0xFF, 0xFF),
        SubtlePressed = Argb(0x24, 0xFF, 0xFF, 0xFF),
        ControlHover = Gray(0x38),
        ControlPressed = Gray(0x27),
        Divider = Gray(0x40),
        ControlStroke = Gray(0x52),
        ControlStrongStroke = Gray(0x9A),
        TextPrimary = Gray(0xF2),
        TextSecondary = Gray(0xC2),
        TextDisabled = Gray(0x8E),
        TextOnAccent = Gray(0x00),
        Accent = Rgb(0x6C, 0xC4, 0xF5),
        AccentHover = Rgb(0x5E, 0xB4, 0xE4),
        AccentPressed = Rgb(0x50, 0xA0, 0xCE),
        AccentSubtle = Rgb(0x1E, 0x3C, 0x52),
        FieldSelection = Rgb(0x00, 0x78, 0xD4),
        Critical = Rgb(0xFF, 0x9A, 0xA5),
        CriticalBackground = Rgb(0x4A, 0x26, 0x2A),
        Caution = Rgb(0xF5, 0xCB, 0x5C),
        CautionBackground = Rgb(0x46, 0x38, 0x1A),
        InfoBackground = Rgb(0x1E, 0x32, 0x45),
        Shadow = Gray(0x00),
        PageShadow = Argb(0x80, 0x00, 0x00, 0x00),
        ThumbnailSelection = Argb(0x48, 0x6C, 0xC4, 0xF5),
        UserColorOutline = Gray(0x9A),
    };

    public static ThemePalette Of(EffectiveTheme theme) => theme switch
    {
        EffectiveTheme.Dark => Dark,
        EffectiveTheme.HighContrast => FromContrastTheme(),
        _ => Light,
    };

    /// <summary>
    /// The colors of the contrast theme Windows shows right now: only its text and background, its selection as the accent,
    /// and clear lines instead of gray steps. Read again on every change, since the user may switch the contrast theme.
    /// </summary>
    public static ThemePalette FromContrastTheme() =>
        ForContrast(SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor, SystemColors.GrayTextColor);

    internal static ThemePalette ForContrast(Color window, Color text, Color highlight, Color highlightText, Color disabled) => new()
    {
        Theme = EffectiveTheme.HighContrast,
        ChromeBackground = window,
        LayerBackground = window,
        SurfaceBackground = window,
        DocumentBackground = window,
        SubtleHover = Color.FromArgb(0x30, text.R, text.G, text.B),
        SubtlePressed = Color.FromArgb(0x48, text.R, text.G, text.B),
        ControlHover = Mix(window, text, 0.19),
        ControlPressed = Mix(window, text, 0.28),
        Divider = text,
        ControlStroke = text,
        ControlStrongStroke = text,
        TextPrimary = text,
        TextSecondary = text,
        TextDisabled = disabled,
        TextOnAccent = highlightText,
        Accent = highlight,
        AccentHover = highlight,
        AccentPressed = highlight,
        AccentSubtle = SubtleAccent(window, text, highlight),
        FieldSelection = highlight,
        Critical = text,
        CriticalBackground = window,
        Caution = text,
        CautionBackground = window,
        InfoBackground = window,
        Shadow = Colors.Transparent,
        PageShadow = Colors.Transparent,
        ThumbnailSelection = Color.FromArgb(0x60, highlight.R, highlight.G, highlight.B),
        UserColorOutline = text,
    };

    /// <summary>Whether both palettes come from the same contrast theme (all other colors derive from these).</summary>
    public bool HasSameColors(ThemePalette other) =>
        Theme == other.Theme && SurfaceBackground == other.SurfaceBackground && TextPrimary == other.TextPrimary && Accent == other.Accent
        && TextOnAccent == other.TextOnAccent && TextDisabled == other.TextDisabled;

    /// <summary>A tint of the selection color on which text and selection color stay readable; else the background itself.</summary>
    private static Color SubtleAccent(Color window, Color text, Color highlight)
    {
        var tint = Mix(window, highlight, 0.25);
        return Ratio(text, tint) >= ColorContrast.TextMinimum && Ratio(highlight, tint) >= ColorContrast.NonTextMinimum ? tint : window;
    }

    private static double Ratio(Color a, Color b) => ColorContrast.Ratio((a.R, a.G, a.B), (b.R, b.G, b.B));

    private static Color Mix(Color a, Color b, double share) =>
        Rgb((byte)(a.R + ((b.R - a.R) * share)), (byte)(a.G + ((b.G - a.G) * share)), (byte)(a.B + ((b.B - a.B) * share)));

    private static Color Gray(byte v) => Color.FromRgb(v, v, v);

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private static Color Argb(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);
}
