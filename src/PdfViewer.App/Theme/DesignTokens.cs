using System.Windows;
using System.Windows.Media;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App.Theme;

/// <summary>
/// The design basis of the whole surface around the document (M7, decision 99), in one place: colors (neutral surfaces,
/// one accent, marker colors), type (Segoe UI Variable, fallback Segoe UI), type sizes, spacing on a 4/8 px grid, corner
/// radii and strokes. Light theme, modelled on Windows 11 (Fluent). Controls take these values only from here: XAML
/// through the resource keys of <see cref="ThemeKeys"/> (installed by <see cref="ThemeResources.Install"/>), code-drawn
/// controls (main view, thumbnails, print preview) through the frozen brushes of this class. A dark theme later is a
/// second set of these values; nothing else has to change.
/// </summary>
internal static class DesignTokens
{
    // ---------------------------------------------------------------- neutral surfaces

    /// <summary>Window chrome: header row with the tabs, status bar.</summary>
    public static readonly Color ChromeBackground = Rgb(0xF3, 0xF3, 0xF3);

    /// <summary>Layer above the chrome: toolbar, active tab, sidebar, dialog footers.</summary>
    public static readonly Color LayerBackground = Rgb(0xF9, 0xF9, 0xF9);

    /// <summary>Cards, popups, menus, input fields, dialog bodies.</summary>
    public static readonly Color SurfaceBackground = Rgb(0xFF, 0xFF, 0xFF);

    /// <summary>Behind the pages: main view and print preview.</summary>
    public static readonly Color DocumentBackground = Rgb(0xE4, 0xE5, 0xE7);

    /// <summary>Hover of subtle (borderless) buttons and list entries.</summary>
    public static readonly Color SubtleHover = Argb(0x0F, 0x00, 0x00, 0x00);

    /// <summary>Pressed subtle buttons; checked toggle buttons.</summary>
    public static readonly Color SubtlePressed = Argb(0x1C, 0x00, 0x00, 0x00);

    /// <summary>Hover of standard (bordered) buttons.</summary>
    public static readonly Color ControlHover = Rgb(0xF6, 0xF6, 0xF6);

    /// <summary>Pressed standard buttons.</summary>
    public static readonly Color ControlPressed = Rgb(0xEC, 0xEC, 0xEC);

    // ---------------------------------------------------------------- strokes

    /// <summary>Dividers, card borders, the edge of the sidebar.</summary>
    public static readonly Color Divider = Rgb(0xE1, 0xE1, 0xE1);

    /// <summary>Borders of buttons and input fields.</summary>
    public static readonly Color ControlStroke = Rgb(0xD0, 0xD0, 0xD0);

    /// <summary>Bottom line of input fields, outline of check boxes and switches (non-text contrast ≥ 3:1 on white).</summary>
    public static readonly Color ControlStrongStroke = Rgb(0x80, 0x80, 0x80);

    // ---------------------------------------------------------------- text

    public static readonly Color TextPrimary = Rgb(0x1B, 0x1B, 0x1B);

    /// <summary>Descriptions, hints, counters (≥ 4.5:1 on every surface above).</summary>
    public static readonly Color TextSecondary = Rgb(0x5C, 0x5C, 0x5C);

    /// <summary>Disabled text and icons (exempt from the contrast rule, still recognizable).</summary>
    public static readonly Color TextDisabled = Rgb(0xA0, 0xA0, 0xA0);

    public static readonly Color TextOnAccent = Rgb(0xFF, 0xFF, 0xFF);

    // ---------------------------------------------------------------- accent and states

    /// <summary>The one accent: primary buttons, focus, the current page, selected entries, switches.</summary>
    public static readonly Color Accent = Rgb(0x00, 0x5F, 0xB8);

    public static readonly Color AccentHover = Rgb(0x19, 0x6E, 0xBF);

    public static readonly Color AccentPressed = Rgb(0x00, 0x4C, 0x93);

    /// <summary>Background of a selected list or tree entry.</summary>
    public static readonly Color AccentSubtle = Rgb(0xE6, 0xEF, 0xF8);

    /// <summary>Errors at a field (text and border).</summary>
    public static readonly Color Critical = Rgb(0xC4, 0x2B, 0x1C);

    public static readonly Color CriticalBackground = Rgb(0xFD, 0xE7, 0xE9);

    /// <summary>Warnings and hints that need attention (text).</summary>
    public static readonly Color Caution = Rgb(0x8A, 0x50, 0x00);

    public static readonly Color CautionBackground = Rgb(0xFF, 0xF4, 0xCE);

    /// <summary>Informational banners (form hint).</summary>
    public static readonly Color InfoBackground = Rgb(0xEB, 0xF3, 0xFC);

    /// <summary>Shadow color of popups, pages and thumbnails (used with an opacity).</summary>
    public static readonly Color Shadow = Rgb(0x00, 0x00, 0x00);

    // ---------------------------------------------------------------- document

    /// <summary>A page that is not rendered yet.</summary>
    public static readonly Color PagePlaceholder = Rgb(0xF4, 0xF4, 0xF4);

    /// <summary>Soft shadow below pages and thumbnails.</summary>
    public static readonly Color PageShadow = Argb(0x2C, 0x00, 0x00, 0x00);

    /// <summary>Selected text in the main view (drawn above the page).</summary>
    public static readonly Color TextSelection = Argb(0x60, 0x33, 0x88, 0xFF);

    /// <summary>Selected text inside a text box being edited.</summary>
    public static readonly Color TextBoxSelection = Argb(0x70, 0x33, 0x88, 0xFF);

    /// <summary>Selected thumbnails (several pages marked in the sidebar).</summary>
    public static readonly Color ThumbnailSelection = Argb(0x38, 0x00, 0x5F, 0xB8);

    /// <summary>Edit chrome on the page: grips, selection frames, focused form fields.</summary>
    public static readonly Color EditChrome = Rgb(0x1E, 0x6F, 0xD9);

    // ---------------------------------------------------------------- markers (multiplied onto the page, M1)

    /// <summary>Search hits: white paper becomes this yellow, black text stays black.</summary>
    public static readonly AnnotationColor SearchHit = new(255, 228, 92);

    /// <summary>The current search hit: differs from the others only by this orange (M2).</summary>
    public static readonly AnnotationColor SearchCurrentHit = new(255, 160, 64);

    // ---------------------------------------------------------------- type

    /// <summary>Segoe UI Variable (Windows 11), fallback Segoe UI (Windows 10); system fonts are not shipped.</summary>
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");

    /// <summary>Segoe Fluent Icons (Windows 11), fallback Segoe MDL2 Assets (Windows 10).</summary>
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    /// <summary>Fixed-width text (license texts laid out with spaces): Cascadia Mono (Windows 11), fallback Consolas.</summary>
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas");

    public const double FontSizeCaption = 12;
    public const double FontSizeBody = 14;
    public const double FontSizeBodyLarge = 16;
    public const double FontSizeSubtitle = 20;
    public const double FontSizeTitle = 28;
    public const double IconSize = 16;
    public const double IconSizeSmall = 12;

    // ---------------------------------------------------------------- spacing (4/8 px grid), sizes, radii

    public const double Space1 = 4;
    public const double Space2 = 8;
    public const double Space3 = 12;
    public const double Space4 = 16;
    public const double Space6 = 24;
    public const double Space8 = 32;

    /// <summary>Height of buttons, fields and toolbar entries.</summary>
    public const double ControlHeight = 32;

    /// <summary>Corner radius of buttons, fields, list entries.</summary>
    public const double RadiusControl = 4;

    /// <summary>Corner radius of popups, menus, cards and dialogs.</summary>
    public const double RadiusOverlay = 8;

    public const double StrokeThickness = 1;

    /// <summary>Width of the keyboard focus ring.</summary>
    public const double FocusThickness = 2;

    // ---------------------------------------------------------------- frozen brushes for code-drawn controls

    public static readonly SolidColorBrush DocumentBackgroundBrush = Frozen(DocumentBackground);
    public static readonly SolidColorBrush LayerBackgroundBrush = Frozen(LayerBackground);
    public static readonly SolidColorBrush SurfaceBrush = Frozen(SurfaceBackground);
    public static readonly SolidColorBrush PagePlaceholderBrush = Frozen(PagePlaceholder);
    public static readonly SolidColorBrush PageShadowBrush = Frozen(PageShadow);
    public static readonly SolidColorBrush TextPrimaryBrush = Frozen(TextPrimary);
    public static readonly SolidColorBrush TextSecondaryBrush = Frozen(TextSecondary);
    public static readonly SolidColorBrush AccentBrush = Frozen(Accent);
    public static readonly SolidColorBrush AccentSubtleBrush = Frozen(AccentSubtle);
    public static readonly SolidColorBrush SubtleHoverBrush = Frozen(SubtleHover);
    public static readonly SolidColorBrush DividerBrush = Frozen(Divider);
    public static readonly SolidColorBrush ControlStrokeBrush = Frozen(ControlStroke);
    public static readonly SolidColorBrush CriticalBrush = Frozen(Critical);
    public static readonly SolidColorBrush CriticalBackgroundBrush = Frozen(CriticalBackground);
    public static readonly SolidColorBrush TextSelectionBrush = Frozen(TextSelection);
    public static readonly SolidColorBrush TextBoxSelectionBrush = Frozen(TextBoxSelection);
    public static readonly SolidColorBrush ThumbnailSelectionBrush = Frozen(ThumbnailSelection);
    public static readonly SolidColorBrush EditChromeBrush = Frozen(EditChrome);

    public static readonly Typeface LabelTypeface = new(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// <summary>A frozen brush of <paramref name="color"/> (also for colors a user picked, e.g. pen colors).</summary>
    public static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>A frozen pen.</summary>
    public static Pen FrozenPen(Color color, double thickness, DashStyle? dashes = null)
    {
        var pen = new Pen(Frozen(color), thickness);
        if (dashes is not null)
        {
            pen.DashStyle = dashes;
        }

        pen.Freeze();
        return pen;
    }

    /// <summary>Color of a marker token for WPF.</summary>
    public static Color ToColor(AnnotationColor c) => Color.FromRgb(c.R, c.G, c.B);

    private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    private static Color Argb(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);
}
