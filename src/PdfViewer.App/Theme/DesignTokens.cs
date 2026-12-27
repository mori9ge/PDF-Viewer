using System.Windows;
using System.Windows.Media;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App.Theme;

/// <summary>
/// The design basis of the whole surface around the document (M7, decision 99), in one place: type (Segoe UI Variable,
/// fallback Segoe UI), type sizes, spacing on a 4/8 px grid, corner radii, strokes, the colors that belong to the page, and
/// the colors of the current theme (<see cref="ThemePalette"/>: light, dark, high contrast; decision 160). Controls take
/// these values only from here: XAML through the resource keys of <see cref="ThemeKeys"/> (installed by
/// <see cref="ThemeResources.Install"/>), code-drawn controls (main view, thumbnails, print preview) through the frozen
/// brushes of this class. Those follow the theme: read them when drawing, never keep them in a field, and redraw through
/// <see cref="IThemedDrawing"/>.
/// </summary>
internal static class DesignTokens
{
    private static ThemeBrushes _brushes = new(ThemePalette.Light);

    /// <summary>Colors of the current theme.</summary>
    public static ThemePalette Palette => _brushes.Palette;

    /// <summary>Changes the current theme; only <see cref="ThemeResources"/> calls this, together with the resources.</summary>
    internal static void Use(ThemePalette palette) => _brushes = new ThemeBrushes(palette);

    // ---------------------------------------------------------------- document (the same in every theme)

    /// <summary>The paper: pages stay light in every theme.</summary>
    public static readonly Color Paper = Rgb(0xFF, 0xFF, 0xFF);

    /// <summary>Lines printed on the paper (frames of several pages per sheet).</summary>
    public static readonly Color PrintedLine = Rgb(0x1B, 0x1B, 0x1B);

    /// <summary>A page that is not rendered yet.</summary>
    public static readonly Color PagePlaceholder = Rgb(0xF4, 0xF4, 0xF4);

    /// <summary>Selected text in the main view (drawn above the page).</summary>
    public static readonly Color TextSelection = Argb(0x60, 0x33, 0x88, 0xFF);

    /// <summary>Selected text inside a text box being edited.</summary>
    public static readonly Color TextBoxSelection = Argb(0x70, 0x33, 0x88, 0xFF);

    /// <summary>Edit chrome on the page: grips, selection frames, focused form fields.</summary>
    public static readonly Color EditChrome = Rgb(0x1E, 0x6F, 0xD9);

    /// <summary>The sign of a comment: the darker brother of the marker yellow, at least 3:1 on the paper.</summary>
    public static readonly Color CommentSign = Rgb(0xC7, 0x74, 0x00);

    /// <summary>The sign of a settled comment: steps back, still at least 3:1 on the paper.</summary>
    public static readonly Color ResolvedCommentSign = Rgb(0x76, 0x76, 0x76);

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

    // ---------------------------------------------------------------- frozen brushes and pens for code-drawn controls

    public static readonly SolidColorBrush PaperBrush = Frozen(Paper);
    public static readonly SolidColorBrush PagePlaceholderBrush = Frozen(PagePlaceholder);
    public static readonly SolidColorBrush TextSelectionBrush = Frozen(TextSelection);
    public static readonly SolidColorBrush TextBoxSelectionBrush = Frozen(TextBoxSelection);
    public static readonly SolidColorBrush EditChromeBrush = Frozen(EditChrome);

    // Those of the current theme.
    public static SolidColorBrush DocumentBackgroundBrush => _brushes.DocumentBackground;
    public static SolidColorBrush LayerBackgroundBrush => _brushes.LayerBackground;
    public static SolidColorBrush PageShadowBrush => _brushes.PageShadow;
    public static SolidColorBrush TextSecondaryBrush => _brushes.TextSecondary;
    public static SolidColorBrush AccentBrush => _brushes.Accent;
    public static SolidColorBrush AccentSubtleBrush => _brushes.AccentSubtle;
    public static SolidColorBrush ThumbnailSelectionBrush => _brushes.ThumbnailSelection;

    /// <summary>Insertion marker between thumbnails.</summary>
    public static Pen InsertionPen => _brushes.InsertionPen;

    /// <summary>Frame of the current page in the sidebar.</summary>
    public static Pen CurrentPagePen => _brushes.CurrentPagePen;

    /// <summary>Keyboard focus of a tab.</summary>
    public static Pen TabFocusPen => _brushes.TabFocusPen;

    /// <summary>Outline of pages and thumbnails; null where the background sets them off (only a contrast theme needs it).</summary>
    public static Pen? PageEdgePen => _brushes.PageEdgePen;

    /// <summary>Edge of the paper in the print preview.</summary>
    public static Pen PaperEdgePen => _brushes.PaperEdgePen;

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

    /// <summary>The frozen brushes and pens of one palette, made once per theme change (render paths only read them).</summary>
    private sealed class ThemeBrushes(ThemePalette p)
    {
        public ThemePalette Palette { get; } = p;

        public SolidColorBrush DocumentBackground { get; } = Frozen(p.DocumentBackground);

        public SolidColorBrush LayerBackground { get; } = Frozen(p.LayerBackground);

        public SolidColorBrush PageShadow { get; } = Frozen(p.PageShadow);

        public SolidColorBrush TextSecondary { get; } = Frozen(p.TextSecondary);

        public SolidColorBrush Accent { get; } = Frozen(p.Accent);

        public SolidColorBrush AccentSubtle { get; } = Frozen(p.AccentSubtle);

        public SolidColorBrush ThumbnailSelection { get; } = Frozen(p.ThumbnailSelection);

        public Pen InsertionPen { get; } = FrozenPen(p.Accent, 3);

        public Pen CurrentPagePen { get; } = FrozenPen(p.Accent, 2);

        public Pen TabFocusPen { get; } = FrozenPen(p.TextPrimary, 1, DashStyles.Dot);

        public Pen? PageEdgePen { get; } = p.Theme == Core.Theming.EffectiveTheme.HighContrast ? FrozenPen(p.TextPrimary, 1) : null;

        public Pen PaperEdgePen { get; } = FrozenPen(p.ControlStroke, 1);
    }
}
