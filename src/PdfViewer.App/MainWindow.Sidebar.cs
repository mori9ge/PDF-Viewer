using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PdfViewer.App.Settings;
using PdfViewer.Core.Settings;

namespace PdfViewer.App;

/// <summary>Page sidebar: visibility (toolbar button, F9), persistent width and thumbnail size.</summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand ToggleSidebarCommand = new("Seitenleiste", nameof(ToggleSidebarCommand), typeof(MainWindow));

    private const double MinSidebarWidth = 80;

    private readonly AppSettings _settings = SettingsService.Current;

    private void InitializeSidebar()
    {
        Thumbnails.SizeStep = _settings.ThumbnailSize;
        Thumbnails.SizeStepChanged += (_, _) =>
        {
            _settings.ThumbnailSize = Thumbnails.SizeStep;
            SettingsService.NotifyChanged(); // other windows follow
        };

        // Sidebar -> main view only on explicit activation; main view -> sidebar only highlights and scrolls the
        // sidebar. Neither direction triggers the other, so there is no feedback loop.
        Thumbnails.PageActivated += (_, page) => Canvas.GoToPage(page);
        Canvas.ViewChanged += (_, _) => Thumbnails.CurrentPage = Canvas.CurrentPage;
        SidebarColumn.Width = new GridLength(Math.Max(MinSidebarWidth, _settings.SidebarWidth));
        SetSidebarVisible(_settings.SidebarVisible);
        Closed += (_, _) =>
        {
            RememberSidebarWidth();
            if (PersistSettings)
            {
                SettingsService.Save();
            }
        };
    }

    /// <summary>False for scripted runs (UI test): settings are used but never written (in the whole process), no message boxes.</summary>
    internal bool PersistSettings
    {
        get => _persistSettings;
        set
        {
            _persistSettings = value;
            SettingsService.PersistenceEnabled &= value;
        }
    }

    private bool _persistSettings = true;

    /// <summary>Shows or hides the sidebar (UI test; users use F9 or the toolbar button).</summary>
    internal void ShowSidebar(bool visible) => SetSidebarVisible(visible);

    private void OnToggleSidebar(object sender, ExecutedRoutedEventArgs e)
    {
        SetSidebarVisible(!_settings.SidebarVisible);
        if (!PersistSettings)
        {
            return;
        }

        SettingsService.Save();
    }

    private void SetSidebarVisible(bool visible)
    {
        if (!visible)
        {
            RememberSidebarWidth();
        }

        _settings.SidebarVisible = visible;
        SidebarToggle.IsChecked = visible;
        PlaceSidebarToggle(visible);
        RefreshSidebarView(); // thumbnails or table of contents (L5)
        SidebarSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        SidebarColumn.MinWidth = visible ? MinSidebarWidth : 0;
        SidebarColumn.Width = new GridLength(visible ? Math.Max(MinSidebarWidth, _settings.SidebarWidth) : 0);
        SplitterColumn.Width = new GridLength(visible ? 5 : 0);
        if (!visible && Thumbnails.IsKeyboardFocusWithin)
        {
            Canvas.Focus();
        }
    }

    private void RememberSidebarWidth()
    {
        if (_settings.SidebarVisible && SidebarColumn.ActualWidth >= MinSidebarWidth)
        {
            _settings.SidebarWidth = Math.Round(SidebarColumn.ActualWidth);
        }
    }

    private void OnSidebarSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        RememberSidebarWidth();
        SettingsService.Save();
    }
}
