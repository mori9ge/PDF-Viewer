namespace PdfViewer.Core.Theming;

/// <summary>The setting "Erscheinungsbild" (decision 160).</summary>
public enum AppearanceMode
{
    /// <summary>"Wie Windows": follows the app mode of Windows (default).</summary>
    System,

    Light,

    Dark,
}

/// <summary>What the surface looks like in the end.</summary>
public enum EffectiveTheme
{
    Light,

    Dark,

    /// <summary>The colors of the contrast theme of Windows.</summary>
    HighContrast,
}

/// <summary>
/// Decides from the setting and the state of Windows which theme applies (pure logic, decision 160). High contrast comes
/// first: the user needs exactly these colors, whatever the setting says.
/// </summary>
public static class ThemeResolver
{
    /// <summary>Key below HKEY_CURRENT_USER with the app mode ("Standard-App-Modus") of Windows 10 and 11.</summary>
    public const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>DWORD in <see cref="PersonalizeKey"/>: 0 = dark, 1 = light.</summary>
    public const string AppsUseLightThemeValue = "AppsUseLightTheme";

    /// <param name="mode">The setting; an unknown value counts as "Wie Windows".</param>
    /// <param name="windowsUsesDarkApps">See <see cref="UsesDarkApps"/>.</param>
    /// <param name="highContrast">A contrast theme of Windows is on.</param>
    public static EffectiveTheme Resolve(AppearanceMode mode, bool windowsUsesDarkApps, bool highContrast)
    {
        if (highContrast)
        {
            return EffectiveTheme.HighContrast;
        }

        return mode switch
        {
            AppearanceMode.Light => EffectiveTheme.Light,
            AppearanceMode.Dark => EffectiveTheme.Dark,
            _ => windowsUsesDarkApps ? EffectiveTheme.Dark : EffectiveTheme.Light,
        };
    }

    /// <summary>
    /// Whether Windows wants dark apps, from the registry value <see cref="AppsUseLightThemeValue"/>. Missing (Windows 10
    /// before the setting existed) or of another type means light, as Windows itself treats it.
    /// </summary>
    public static bool UsesDarkApps(object? appsUseLightTheme) => appsUseLightTheme is int value && value == 0;
}
