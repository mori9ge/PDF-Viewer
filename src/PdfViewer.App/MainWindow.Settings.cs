using System.Windows.Input;
using PdfViewer.App.Settings;

namespace PdfViewer.App;

/// <summary>
/// Settings (decision 63): "Menü > Einstellungen" and the gear in the toolbar open the settings window. The settings
/// are one instance per process (<see cref="SettingsService"/>); every window applies a change at once (wheel speed of
/// both views, wheel easing, field highlight of all its documents, thumbnail size), wherever it was made.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand SettingsCommand = new("Einstellungen", nameof(SettingsCommand), typeof(MainWindow));

    /// <summary>"Menü > Über PDF-Viewer": name, version, copyright and licenses (decision 105).</summary>
    public static readonly RoutedUICommand AboutCommand = new("Über PDF-Viewer", nameof(AboutCommand), typeof(MainWindow));

    private void InitializeSettings()
    {
        CommandBindings.Add(new CommandBinding(SettingsCommand, (_, _) => ShowSettings()));
        CommandBindings.Add(new CommandBinding(AboutCommand, (_, _) => AboutDialog.ShowFor(this)));
        SettingsService.Changed += OnSettingsChanged;
        Closed += (_, _) => SettingsService.Changed -= OnSettingsChanged;
        ApplyScrollSettings();
    }

    private void ShowSettings() => SettingsWindow.ShowFor(this);

    /// <summary>A setting changed (in this or another window): apply it here.</summary>
    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        ApplyScrollSettings();
        foreach (var session in _tabs.Sessions)
        {
            session.HighlightFormFields = _settings.HighlightFormFields;
        }

        if (Thumbnails.SizeStep != _settings.ThumbnailSize)
        {
            Thumbnails.SizeStep = _settings.ThumbnailSize;
        }

        UpdateFormUi();
    }

    /// <summary>Pushes the wheel settings into both views (called for every slider movement: live effect).</summary>
    private void ApplyScrollSettings()
    {
        Canvas.WheelSpeedPercent = _settings.MainScrollSpeedPercent;
        Canvas.SmoothScrolling = _settings.SmoothScrolling;
        Thumbnails.WheelSpeedPercent = _settings.SidebarScrollSpeedPercent;
        Thumbnails.SmoothScrolling = _settings.SmoothScrolling;
    }

    /// <summary>Wheel settings for the scripted UI test (never saved there).</summary>
    internal void SetScrollSettingsForTest(double mainPercent, double sidebarPercent, bool smooth)
    {
        _settings.MainScrollSpeedPercent = mainPercent;
        _settings.SidebarScrollSpeedPercent = sidebarPercent;
        _settings.SmoothScrolling = smooth;
        SettingsService.NotifyChanged();
    }
}
