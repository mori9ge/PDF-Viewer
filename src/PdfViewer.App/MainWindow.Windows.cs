using System.IO;
using System.Windows;
using PdfViewer.App.Settings;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Settings;

namespace PdfViewer.App;

/// <summary>
/// Several windows (decision 64): all in this process (shared caches and limits; sessions are not bound to a window, so
/// tabs could later move between windows), the application ends with the last window. Where new documents open
/// ("Neuem Tab" / "Neuem Fenster"), window position and size, and the files of the last window for the next start.
/// </summary>
public partial class MainWindow
{
    /// <summary>A new window appears this far right and down of the window it was opened from.</summary>
    private const double NewWindowOffset = 30;

    /// <summary>When this window was last activated (files of a second start go to the window used last).</summary>
    internal DateTime LastActivated { get; private set; } = DateTime.UtcNow;

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        LastActivated = DateTime.UtcNow;
    }

    /// <summary>
    /// The window already shows a document and the setting says "Neuem Fenster": one new window with all the files as
    /// tabs (not one window per file). False: open here.
    /// </summary>
    private partial bool TryOpenInNewWindow(IReadOnlyList<string> files)
    {
        if (_settings.OpenNewDocumentsIn != OpenTarget.NewWindow)
        {
            return false;
        }

        var window = OpenNewWindow();
        window.OpenFilesHereAsync(files).Forget("open files in a new window");
        return true;
    }

    /// <summary>Opens an empty new window, slightly offset from this one, with the same size.</summary>
    internal MainWindow OpenNewWindow()
    {
        var window = new MainWindow { PersistSettings = PersistSettings, ShowActivated = PersistSettings };
        window.PlaceNextTo(this);
        window.Show();
        return window;
    }

    /// <summary>Position like the window closed last (if it is still on a screen), else the system's choice.</summary>
    internal void ApplySavedPlacement()
    {
        Width = _settings.WindowWidth;
        Height = _settings.WindowHeight;
        if (!double.IsNaN(_settings.WindowLeft) && !double.IsNaN(_settings.WindowTop)
            && IsOnScreen(new Rect(_settings.WindowLeft, _settings.WindowTop, Width, Height)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = _settings.WindowLeft;
            Top = _settings.WindowTop;
        }

        if (_settings.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Same size as <paramref name="other"/>, offset right and down; back to the top left of the screen if it would leave it.</summary>
    private void PlaceNextTo(Window other)
    {
        var bounds = other.WindowState == WindowState.Normal ? new Rect(other.Left, other.Top, other.ActualWidth, other.ActualHeight) : other.RestoreBounds;
        if (bounds.IsEmpty || double.IsNaN(bounds.Left))
        {
            return;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = bounds.Width;
        Height = bounds.Height;
        var target = new Rect(bounds.Left + NewWindowOffset, bounds.Top + NewWindowOffset, bounds.Width, bounds.Height);
        var area = SystemParameters.WorkArea;
        if (IsOnScreen(bounds) && (target.Right > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth || target.Bottom > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight))
        {
            target.Location = new Point(area.Left + NewWindowOffset, area.Top + NewWindowOffset);
        }

        Left = target.Left;
        Top = target.Top;
    }

    private static bool IsOnScreen(Rect r)
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var visible = Rect.Intersect(screen, r);
        return !visible.IsEmpty && visible.Width >= 100 && visible.Height >= 50;
    }

    /// <summary>
    /// The window is closing: its position and size are remembered; if it is the last window, also its files in tab order
    /// and the active tab (for "Beim Start die zuletzt geöffneten Dateien wieder öffnen"; paths only).
    /// </summary>
    private partial void BeforeWindowTabsClose()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (!bounds.IsEmpty && !double.IsNaN(bounds.Left))
        {
            _settings.WindowLeft = bounds.Left;
            _settings.WindowTop = bounds.Top;
            _settings.WindowWidth = Math.Max(400, bounds.Width);
            _settings.WindowHeight = Math.Max(300, bounds.Height);
        }

        _settings.WindowMaximized = WindowState == WindowState.Maximized;
        // Application.Windows belongs to the application's thread; a window on another dispatcher thread (integration tests
        // run each WPF test on its own STA thread, the Application was created by the first one) sees no other windows.
        var otherWindows = Application.Current is { } app && app.CheckAccess()
            ? app.Windows.OfType<MainWindow>().Count(w => w != this && w.IsLoaded)
            : 0;
        RememberOpenFiles(isLastWindow: otherWindows == 0);
        SettingsService.Save();
    }

    /// <summary>
    /// The files of the last window that closes, for "Beim Start die zuletzt geöffneten Dateien wieder öffnen" (decision
    /// 121): only with that option on (else the list is emptied), never password-protected files; earlier windows leave
    /// the list alone. Separate from closing for the UI test (the test window itself stays open).
    /// </summary>
    internal void RememberOpenFiles(bool isLastWindow)
    {
        if (!isLastWindow)
        {
            return;
        }

        _settings.RememberOpenFiles(FilesToRestore(), _tabs.ActiveTab?.FilePath, ProtectedDocuments.Shared.Contains);
    }

    /// <summary>The files of this window in tab order that a later start may open again: no unsaved or protected documents.</summary>
    internal IReadOnlyList<string> FilesToRestore() => _tabs.Tabs
        .Where(t => t.Session?.HasFile ?? true)
        .Where(t => t.Session is not { IsEncrypted: true })
        .Select(t => t.FilePath)
        .ToList();

    /// <summary>
    /// Start without files and "Beim Start die zuletzt geöffneten Dateien wieder öffnen": the files of the window closed
    /// last as tabs, the active one active again. Files that no longer exist are skipped silently.
    /// </summary>
    internal void RestoreLastFiles()
    {
        var saved = _settings.LastOpenFiles;
        var existing = saved.Where(File.Exists).ToList();
        if (existing.Count == 0)
        {
            return;
        }

        var active = _settings.LastActiveFile >= 0 && _settings.LastActiveFile < saved.Count ? saved[_settings.LastActiveFile] : null;
        OpenFilesHereAsync(existing).Forget("open files");
        if (active is not null && _tabs.Find(active) is { } tab)
        {
            _tabs.Activate(tab);
        }
    }
}
