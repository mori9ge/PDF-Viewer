using PdfViewer.Core.Settings;
using PdfViewer.Core.Theming;

namespace PdfViewer.Tests;

/// <summary>Which theme applies (decision 160): setting, app mode of Windows, high contrast first.</summary>
public class ThemeResolverTests
{
    [Theory]
    [InlineData(AppearanceMode.System, false, EffectiveTheme.Light)]
    [InlineData(AppearanceMode.System, true, EffectiveTheme.Dark)]
    [InlineData(AppearanceMode.Light, false, EffectiveTheme.Light)]
    [InlineData(AppearanceMode.Light, true, EffectiveTheme.Light)]
    [InlineData(AppearanceMode.Dark, false, EffectiveTheme.Dark)]
    [InlineData(AppearanceMode.Dark, true, EffectiveTheme.Dark)]
    [InlineData((AppearanceMode)42, true, EffectiveTheme.Dark)] // unknown: like Windows
    public void Setting_and_windows_mode_decide(AppearanceMode mode, bool windowsDark, EffectiveTheme expected)
    {
        Assert.Equal(expected, ThemeResolver.Resolve(mode, windowsDark, highContrast: false));
        Assert.Equal(EffectiveTheme.HighContrast, ThemeResolver.Resolve(mode, windowsDark, highContrast: true));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(null, false)] // the value is missing
    [InlineData("0", false)] // not a DWORD
    [InlineData(0L, false)]
    public void App_mode_of_windows_from_the_registry_value(object? value, bool dark) =>
        Assert.Equal(dark, ThemeResolver.UsesDarkApps(value));

    [Fact]
    public void Appearance_follows_windows_by_default_and_is_stored()
    {
        Assert.Equal(AppearanceMode.System, new AppSettings().Appearance);
        Assert.Equal(AppearanceMode.System, SettingsStore.Deserialize("""{ "SettingsVersion": 3 }""").Appearance); // a file of an older version

        foreach (var mode in Enum.GetValues<AppearanceMode>())
        {
            Assert.Equal(mode, SettingsStore.Deserialize(SettingsStore.Serialize(new AppSettings { Appearance = mode })).Appearance);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void An_unknown_appearance_is_corrected(int value)
    {
        var settings = new AppSettings { Appearance = (AppearanceMode)value };
        Assert.Contains(nameof(AppSettings.Appearance), settings.Normalize());
        Assert.Equal(AppearanceMode.System, settings.Appearance);
        Assert.Empty(settings.Normalize());
    }

    [Fact]
    public void Reset_of_the_display_page_resets_the_appearance()
    {
        var settings = new AppSettings { Appearance = AppearanceMode.Dark };
        settings.ResetPage(SettingsPages.General);
        Assert.Equal(AppearanceMode.Dark, settings.Appearance);
        settings.ResetPage(SettingsPages.Display);
        Assert.Equal(AppearanceMode.System, settings.Appearance);
    }
}
