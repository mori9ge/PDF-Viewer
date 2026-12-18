using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App.Theme;

/// <summary>
/// Resource keys of the design tokens. XAML uses the same strings (<c>{DynamicResource Brush.Accent}</c>); code uses
/// these constants with <c>SetResourceReference</c>. Dynamic references keep a later theme switch possible.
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
    public const string Critical = "Brush.Critical";
    public const string CriticalBackground = "Brush.CriticalBackground";
    public const string Caution = "Brush.Caution";
    public const string CautionBackground = "Brush.CautionBackground";
    public const string InfoBackground = "Brush.InfoBackground";
    public const string ShadowColor = "Color.Shadow";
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
}

/// <summary>Puts the design tokens into a resource dictionary under <see cref="ThemeKeys"/>, and gives windows the base look.</summary>
internal static class ThemeResources
{
    /// <summary>Installs the tokens (application start, before the first window; also the UI test and integration tests).</summary>
    public static void Install(ResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        resources[ThemeKeys.Chrome] = T.Frozen(T.ChromeBackground);
        resources[ThemeKeys.Layer] = T.Frozen(T.LayerBackground);
        resources[ThemeKeys.Surface] = T.Frozen(T.SurfaceBackground);
        resources[ThemeKeys.Document] = T.Frozen(T.DocumentBackground);
        resources[ThemeKeys.SubtleHover] = T.Frozen(T.SubtleHover);
        resources[ThemeKeys.SubtlePressed] = T.Frozen(T.SubtlePressed);
        resources[ThemeKeys.ControlHover] = T.Frozen(T.ControlHover);
        resources[ThemeKeys.ControlPressed] = T.Frozen(T.ControlPressed);
        resources[ThemeKeys.Divider] = T.Frozen(T.Divider);
        resources[ThemeKeys.ControlStroke] = T.Frozen(T.ControlStroke);
        resources[ThemeKeys.ControlStrongStroke] = T.Frozen(T.ControlStrongStroke);
        resources[ThemeKeys.TextPrimary] = T.Frozen(T.TextPrimary);
        resources[ThemeKeys.TextSecondary] = T.Frozen(T.TextSecondary);
        resources[ThemeKeys.TextDisabled] = T.Frozen(T.TextDisabled);
        resources[ThemeKeys.TextOnAccent] = T.Frozen(T.TextOnAccent);
        resources[ThemeKeys.Accent] = T.Frozen(T.Accent);
        resources[ThemeKeys.AccentHover] = T.Frozen(T.AccentHover);
        resources[ThemeKeys.AccentPressed] = T.Frozen(T.AccentPressed);
        resources[ThemeKeys.AccentSubtle] = T.Frozen(T.AccentSubtle);
        resources[ThemeKeys.Critical] = T.Frozen(T.Critical);
        resources[ThemeKeys.CriticalBackground] = T.Frozen(T.CriticalBackground);
        resources[ThemeKeys.Caution] = T.Frozen(T.Caution);
        resources[ThemeKeys.CautionBackground] = T.Frozen(T.CautionBackground);
        resources[ThemeKeys.InfoBackground] = T.Frozen(T.InfoBackground);
        resources[ThemeKeys.ShadowColor] = T.Shadow;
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

    /// <summary>Base look of a window built in code: font, size, background, crisp layout.</summary>
    public static void ApplyWindow(Window window, string background = ThemeKeys.Surface)
    {
        ArgumentNullException.ThrowIfNull(window);
        EnsureInstalled();
        window.UseLayoutRounding = true;
        window.SetResourceReference(Control.FontFamilyProperty, ThemeKeys.Font);
        window.SetResourceReference(Control.FontSizeProperty, ThemeKeys.FontSizeBody);
        window.SetResourceReference(Control.ForegroundProperty, ThemeKeys.TextPrimary);
        window.SetResourceReference(Control.BackgroundProperty, background);
    }
}
