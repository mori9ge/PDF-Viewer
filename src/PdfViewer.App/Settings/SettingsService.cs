using PdfViewer.Core.Settings;

namespace PdfViewer.App.Settings;

/// <summary>
/// The settings of the process (decision 63): ONE <see cref="AppSettings"/> instance shared by all windows, loaded once
/// from <c>%APPDATA%\PdfViewer\settings.json</c>. A change made anywhere (settings window, toolbar, print dialog) is
/// announced with <see cref="NotifyChanged"/>, and every window applies it at once. Writing goes through
/// <see cref="SettingsStore"/> (atomic; with several instances the last writer wins). UI thread only.
/// </summary>
internal static class SettingsService
{
    private static readonly SettingsStore Store = new(SettingsStore.DefaultPath);
    private static AppSettings? _current;

    /// <summary>Raised after settings changed that windows apply live (scroll speed, field highlight, thumbnail size, …).</summary>
    public static event EventHandler? Changed;

    public static AppSettings Current => _current ??= Store.Load();

    /// <summary>False for scripted runs (UI test): settings are used but never written.</summary>
    public static bool PersistenceEnabled { get; set; } = true;

    public static string FilePath => Store.FilePath;

    /// <summary>Writes the settings (if persistence is enabled). Errors are logged by the store.</summary>
    public static void Save()
    {
        if (PersistenceEnabled)
        {
            Store.Save(Current);
        }
    }

    /// <summary>Tells every window to apply the current settings.</summary>
    public static void NotifyChanged() => Changed?.Invoke(null, EventArgs.Empty);
}
