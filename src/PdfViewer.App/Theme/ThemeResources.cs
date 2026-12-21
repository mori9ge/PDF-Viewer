using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App.Theme;

/// <summary>
/// Resource keys of the design tokens. XAML uses the same strings (<c>{DynamicResource Brush.Accent}</c>); code uses
/// these constants with <c>SetResourceReference</c>. Dynamic references are what makes the theme switch work: a value read
/// once stays in the old theme.
/// </summary>
internal static class ThemeKeys
{
    public const string Chrome = "Brush.Chrome";
    public const string Layer = "Brush.Layer";
    public const string Surface = "Brush.Surface";
    public const string Document = "Brush.Document";
    public const string SubtleHover = "Brush.SubtleHover";
    public const string SubtlePressed = "Brush.SubtlePressed";
    public const string ControlHover = "Brush.ControlHover";
    public const string ControlPressed = "Brush.ControlPressed";
    public const string Divider = "Brush.Divider";
    public const string ControlStroke = "Brush.ControlStroke";
    public const string ControlStrongStroke = "Brush.ControlStrongStroke";
    public const string TextPrimary = "Brush.TextPrimary";
    public const string TextSecondary = "Brush.TextSecondary";
    public const string TextDisabled = "Brush.TextDisabled";
    public const string TextOnAccent = "Brush.TextOnAccent";
    public const string Accent = "Brush.Accent";
    public const string AccentHover = "Brush.AccentHover";
    public const string AccentPressed = "Brush.AccentPressed";
    public const string AccentSubtle = "Brush.AccentSubtle";
    public const string FieldSelection = "Brush.FieldSelection";
    public const string Critical = "Brush.Critical";
    public const string CriticalBackground = "Brush.CriticalBackground";
    public const string Caution = "Brush.Caution";
    public const string CautionBackground = "Brush.CautionBackground";
    public const string InfoBackground = "Brush.InfoBackground";
    public const string ShadowColor = "Color.Shadow";

    /// <summary>Outline of user colors on the surface (<see cref="ThemePalette.UserColorOutline"/>): color, thickness, and the height of a color bar with it.</summary>
    public const string UserColorOutline = "Brush.UserColorOutline";
    public const string UserColorStroke = "Stroke.UserColor";
    public const string ColorBarHeight = "Size.ColorBar";
    public const string Font = "Font.Text";
    public const string IconFont = "Font.Icon";
    public const string MonoFont = "Font.Mono";
    public const string FontSizeCaption = "FontSize.Caption";
    public const string FontSizeBody = "FontSize.Body";
    public const string FontSizeBodyLarge = "FontSize.BodyLarge";
    public const string FontSizeSubtitle = "FontSize.Subtitle";
    public const string FontSizeTitle = "FontSize.Title";
    public const string IconSize = "Size.Icon";
    public const string IconSizeSmall = "Size.IconSmall";
    public const string ControlHeight = "Size.Control";
    public const string RadiusControl = "Radius.Control";
    public const string RadiusOverlay = "Radius.Overlay";
    public const string RadiusTab = "Radius.Tab";
    public const string PaddingControl = "Padding.Control";
    public const string PaddingDialog = "Padding.Dialog";
    public const string PaddingCard = "Padding.Card";

    /// <summary>The current <see cref="ThemePalette"/>: a reference to it tells elements that the theme changed (<see cref="ThemeResources.Follow"/>).</summary>
    public const string Palette = "Theme.Palette";
}

/// <summary>A control that draws with the brushes of <see cref="DesignTokens"/> itself (see <see cref="ThemeResources.Follow"/>).</summary>
internal interface IThemedDrawing
{
    /// <summary>The theme changed (UI thread): draw again, drop what was drawn with the old colors.</summary>
    void OnThemeChanged();
}

/// <summary>Puts the design tokens into a resource dictionary under <see cref="ThemeKeys"/>, and gives windows the base look.</summary>
internal static class ThemeResources
{
    /// <summary>
    /// Installs the tokens (application start, before the first window; also the UI test and integration tests). The colors
    /// form a merged dictionary of their own, so a theme change replaces them in one step.
    /// </summary>
    public static void Install(ResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        resources[ThemeKeys.Font] = T.Font;
        resources[ThemeKeys.IconFont] = T.IconFont;
        resources[ThemeKeys.MonoFont] = T.MonoFont;
        resources[ThemeKeys.FontSizeCaption] = T.FontSizeCaption;
        resources[ThemeKeys.FontSizeBody] = T.FontSizeBody;
        resources[ThemeKeys.FontSizeBodyLarge] = T.FontSizeBodyLarge;
        resources[ThemeKeys.FontSizeSubtitle] = T.FontSizeSubtitle;
        resources[ThemeKeys.FontSizeTitle] = T.FontSizeTitle;
        resources[ThemeKeys.IconSize] = T.IconSize;
        resources[ThemeKeys.IconSizeSmall] = T.IconSizeSmall;
        resources[ThemeKeys.ControlHeight] = T.ControlHeight;
        resources[ThemeKeys.RadiusControl] = new CornerRadius(T.RadiusControl);
        resources[ThemeKeys.RadiusOverlay] = new CornerRadius(T.RadiusOverlay);
        resources[ThemeKeys.RadiusTab] = new CornerRadius(T.RadiusOverlay, T.RadiusOverlay, 0, 0);
        resources[ThemeKeys.PaddingControl] = new Thickness(T.Space3, 5, T.Space3, 6); // 32 DIP high with 14 pt text and the border
        resources[ThemeKeys.PaddingDialog] = new Thickness(T.Space6);
        resources[ThemeKeys.PaddingCard] = new Thickness(T.Space4);
        ReplaceColors(resources, T.Palette);
    }

    /// <summary>
    /// Switches the whole surface to <paramref name="palette"/>: the brushes of code-drawn controls and, in one step, the
    /// color resources of the application. Every element with a dynamic reference follows by itself, in all windows, also
    /// elements created or shown again later; nothing subscribes to an event, so nothing is kept alive (decision 159).
    /// </summary>
    public static void Apply(ThemePalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        T.Use(palette);
        if (Application.Current is { } app && app.Resources.Contains(ThemeKeys.Accent))
        {
            ReplaceColors(app.Resources, palette);
        }
    }

    private static void ReplaceColors(ResourceDictionary resources, ThemePalette palette)
    {
        var colors = Colors(palette);
        var merged = resources.MergedDictionaries;
        for (var i = 0; i < merged.Count; i++)
        {
            if (merged[i].Contains(ThemeKeys.Palette))
            {
                merged[i] = colors;
                return;
            }
        }

        merged.Add(colors);
    }

    /// <summary>The color resources of a palette.</summary>
    private static ResourceDictionary Colors(ThemePalette p) => new()
    {
        [ThemeKeys.Palette] = p,
        [ThemeKeys.Chrome] = T.Frozen(p.ChromeBackground),
        [ThemeKeys.Layer] = T.Frozen(p.LayerBackground),
        [ThemeKeys.Surface] = T.Frozen(p.SurfaceBackground),
        [ThemeKeys.Document] = T.Frozen(p.DocumentBackground),
        [ThemeKeys.SubtleHover] = T.Frozen(p.SubtleHover),
        [ThemeKeys.SubtlePressed] = T.Frozen(p.SubtlePressed),
        [ThemeKeys.ControlHover] = T.Frozen(p.ControlHover),
        [ThemeKeys.ControlPressed] = T.Frozen(p.ControlPressed),
        [ThemeKeys.Divider] = T.Frozen(p.Divider),
        [ThemeKeys.ControlStroke] = T.Frozen(p.ControlStroke),
        [ThemeKeys.ControlStrongStroke] = T.Frozen(p.ControlStrongStroke),
        [ThemeKeys.TextPrimary] = T.Frozen(p.TextPrimary),
        [ThemeKeys.TextSecondary] = T.Frozen(p.TextSecondary),
        [ThemeKeys.TextDisabled] = T.Frozen(p.TextDisabled),
        [ThemeKeys.TextOnAccent] = T.Frozen(p.TextOnAccent),
        [ThemeKeys.Accent] = T.Frozen(p.Accent),
        [ThemeKeys.AccentHover] = T.Frozen(p.AccentHover),
        [ThemeKeys.AccentPressed] = T.Frozen(p.AccentPressed),
        [ThemeKeys.AccentSubtle] = T.Frozen(p.AccentSubtle),
        [ThemeKeys.FieldSelection] = T.Frozen(p.FieldSelection),
        [ThemeKeys.Critical] = T.Frozen(p.Critical),
        [ThemeKeys.CriticalBackground] = T.Frozen(p.CriticalBackground),
        [ThemeKeys.Caution] = T.Frozen(p.Caution),
        [ThemeKeys.CautionBackground] = T.Frozen(p.CautionBackground),
        [ThemeKeys.InfoBackground] = T.Frozen(p.InfoBackground),
        [ThemeKeys.ShadowColor] = p.Shadow,
        [ThemeKeys.UserColorOutline] = T.Frozen(p.UserColorOutline ?? System.Windows.Media.Colors.Transparent),
        [ThemeKeys.UserColorStroke] = new Thickness(p.UserColorOutline is null ? 0 : 1),
        [ThemeKeys.ColorBarHeight] = p.UserColorOutline is null ? 3.0 : 5.0,
    };

    // ---------------------------------------------------------------- elements that draw or do more than bind a brush

    /// <summary>Holds the palette of an element that follows the theme; set only by <see cref="Follow"/>.</summary>
    private static readonly DependencyProperty PaletteProperty = DependencyProperty.RegisterAttached(
        "Palette", typeof(object), typeof(ThemeResources), new PropertyMetadata(null, OnPaletteChanged));

    /// <summary>
    /// Lets a code-drawn control redraw itself after a theme change: it gets a dynamic reference to the palette. Call once in
    /// its constructor.
    /// </summary>
    public static void Follow<T>(T element)
        where T : FrameworkElement, IThemedDrawing
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetResourceReference(PaletteProperty, ThemeKeys.Palette);
    }

    private static void OnPaletteChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Window window)
        {
            TitleBar.Apply(window);
        }

        (d as IThemedDrawing)?.OnThemeChanged();
    }

    /// <summary>The title bar of <paramref name="window"/> follows the theme from its creation on.</summary>
    public static void FollowTitleBar(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.SourceInitialized += (_, _) => TitleBar.Apply(window);
        window.SetResourceReference(PaletteProperty, ThemeKeys.Palette);
    }

    /// <summary>
    /// Installs the tokens and the control styles (<c>Theme/Controls.xaml</c>) into the application, once. Windows created
    /// without an <see cref="Application"/> object (integration tests) get the styles through their own resources.
    /// </summary>
    public static void EnsureInstalled()
    {
        if (Application.Current is { } app && !app.Resources.Contains(ThemeKeys.Accent))
        {
            Install(app.Resources);
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PdfViewer;component/Theme/Controls.xaml", UriKind.Absolute),
            });
        }
    }

    /// <summary>The frame of a small popup built in code (pen settings, text color): surface, border, rounded corners.</summary>
    public static Border PopupFrame(UIElement child, double padding = 0)
    {
        var frame = new Border { BorderThickness = new Thickness(T.StrokeThickness), Padding = new Thickness(padding), Child = child };
        frame.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Surface);
        frame.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);
        frame.SetResourceReference(Border.CornerRadiusProperty, ThemeKeys.RadiusOverlay);
        return frame;
    }

    /// <summary>
    /// Empty implicit styles for the input controls below <paramref name="resources"/>' owner: they keep WPF's own look
    /// instead of the app's control styles (form field and text box editors on the page, which must match the field).
    /// </summary>
    public static void UsePlainControls(ResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        foreach (var type in PlainTypes)
        {
            resources[type] = new Style(type);
        }
    }

    private static readonly Type[] PlainTypes =
    {
        typeof(TextBox), typeof(PasswordBox), typeof(ComboBox), typeof(ComboBoxItem), typeof(ListBox), typeof(ListBoxItem),
        typeof(System.Windows.Controls.Primitives.ScrollBar), typeof(System.Windows.Controls.Primitives.RepeatButton),
        typeof(ScrollViewer),
    };

    /// <summary>Base look of a window built in code: font, size, background, crisp layout, title bar.</summary>
    public static void ApplyWindow(Window window, string background = ThemeKeys.Surface)
    {
        ArgumentNullException.ThrowIfNull(window);
        EnsureInstalled();
        window.UseLayoutRounding = true;
        FollowTitleBar(window);
        window.SetResourceReference(Control.FontFamilyProperty, ThemeKeys.Font);
        window.SetResourceReference(Control.FontSizeProperty, ThemeKeys.FontSizeBody);
        window.SetResourceReference(Control.ForegroundProperty, ThemeKeys.TextPrimary);
        window.SetResourceReference(Control.BackgroundProperty, background);
    }
}
