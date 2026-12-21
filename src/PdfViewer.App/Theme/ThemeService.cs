using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using PdfViewer.App.Settings;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Theming;

namespace PdfViewer.App.Theme;

/// <summary>
/// Keeps the theme of the process current (decision 159): reads the setting and the state of Windows, lets
/// <see cref="ThemeResolver"/> decide and applies the palette to all windows at once. It looks again after every change of
/// the settings and whenever Windows reports a change (app mode, contrast theme, colors).
/// <para>
/// <see cref="SystemEvents"/> and <see cref="SettingsService.Changed"/> are static events that keep their subscribers alive.
/// Only this static class subscribes, once per process, and <see cref="Stop"/> ends it; windows and controls follow
/// through dynamic resources and never subscribe. UI thread only, except <see cref="OnSystemChanged"/>.
/// </para>
/// </summary>
internal static class ThemeService
{
    private static Dispatcher? _dispatcher;
    private static int _queued;

    /// <summary>What Windows says (tests replace it).</summary>
    internal static Func<(bool DarkApps, bool HighContrast)> ReadSystem { get; set; } = ReadWindows;

    /// <summary>The theme shown right now.</summary>
    public static EffectiveTheme Current => DesignTokens.Palette.Theme;

    /// <summary>Applies the theme and starts following changes. Call before the first window; a second call does nothing.</summary>
    public static void Start(Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = dispatcher;
        SettingsService.Changed += OnSettingsChanged;
        SystemEvents.UserPreferenceChanged += OnSystemChanged;
        Refresh();
    }

    /// <summary>Ends following (end of the process, tests).</summary>
    public static void Stop()
    {
        SettingsService.Changed -= OnSettingsChanged;
        SystemEvents.UserPreferenceChanged -= OnSystemChanged;
        _dispatcher = null;
    }

    /// <summary>Applies the theme that setting and Windows ask for, if it differs from the current one.</summary>
    public static void Refresh()
    {
        var (dark, contrast) = ReadSystem();
        var theme = ThemeResolver.Resolve(SettingsService.Current.Appearance, dark, contrast);
        if (theme == Current && theme != EffectiveTheme.HighContrast)
        {
            return; // most settings and most messages of Windows have nothing to do with the theme
        }

        var palette = ThemePalette.Of(theme);
        if (theme == Current && palette.HasSameColors(DesignTokens.Palette))
        {
            return;
        }

        ThemeResources.Apply(palette);
        AppLog.Info(LogCategory.General, $"theme: {theme}");
    }

    private static void OnSettingsChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>
    /// Windows changed a preference, on any thread, often several times in a row. Looked at once afterwards, when WPF has
    /// taken over the new system colors, too.
    /// </summary>
    private static void OnSystemChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility or UserPreferenceCategory.VisualStyle
            && _dispatcher is { } dispatcher && Interlocked.Exchange(ref _queued, 1) == 0)
        {
            dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                Interlocked.Exchange(ref _queued, 0);
                if (_dispatcher is not null)
                {
                    Refresh();
                }
            });
        }
    }

    private static (bool DarkApps, bool HighContrast) ReadWindows()
    {
        object? value = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(ThemeResolver.PersonalizeKey);
            value = key?.GetValue(ThemeResolver.AppsUseLightThemeValue);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            AppLog.Warning(LogCategory.General, $"theme: app mode of Windows not readable ({ex.GetType().Name})");
        }

        return (ThemeResolver.UsesDarkApps(value), SystemParameters.HighContrast);
    }
}
