using System.Windows;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Tabs leaving and joining windows (decision 85). The window only hands sessions out and takes them in through its
/// <see cref="TabManager{TSession}"/> (<c>Detach</c>/<c>Attach</c>): the session (pages, annotations, form values, undo,
/// dirty flag, view state, kept search) moves as it is, nothing is opened, saved or disposed. Leaving a window is a tab
/// switch there (the view state is captured, the session's render, thumbnail and text jobs are canceled, its index
/// pauses); joining one is a tab switch there (the view is restored, the visible tiles come from the shared cache, the
/// index continues). The gesture itself is <see cref="TabDragOperation"/>.
/// </summary>
public partial class MainWindow
{
    /// <summary>Where the time of the last tear-off went (UI test, README).</summary>
    internal static string LastTearOffBreakdown { get; private set; } = string.Empty;

    /// <summary>Whether the tab may leave this window now (loaded, nothing of it being saved, exported or printed, window not closing).</summary>
    internal bool CanDetachTab(DocumentTab<DocumentSession> tab) => !_windowClosing && !_closeConfirmed && _tabs.CanDetach(tab);

    /// <summary>The hint shown (once per gesture) when a tab is pulled out that may not leave the window.</summary>
    internal static string DetachBlockedMessage(DocumentTab<DocumentSession> tab)
    {
        var kinds = tab.Session?.Tasks.RunningKinds ?? Array.Empty<SessionTaskKind>();
        var what = tab.IsLoading ? "wird noch geöffnet"
            : kinds.Contains(SessionTaskKind.Print) ? "wird gerade gedruckt"
            : kinds.Contains(SessionTaskKind.Export) ? "wird gerade exportiert"
            : "wird gerade gespeichert";
        return $"„{tab.DisplayName}“ {what} – der Tab lässt sich erst danach in ein eigenes Fenster ziehen.";
    }

    /// <summary>
    /// Tears a tab off into a new window of this window's size (the restored size if this one is maximized), shown
    /// without activation (this window keeps the mouse capture and the keyboard for Esc). <paramref name="placeBeforeShown"/>
    /// positions it while its handle exists but before it becomes visible. The tab's session moves into it; this window
    /// activates the right neighbor (else the left one). Null if the tab could not leave.
    /// </summary>
    internal MainWindow? TearOffTab(DocumentTab<DocumentSession> tab, Action<MainWindow> placeBeforeShown)
    {
        if (!CanDetachTab(tab))
        {
            return null;
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        var window = new MainWindow
        {
            PersistSettings = PersistSettings,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        var created = sw.Elapsed.TotalMilliseconds;
        if (!bounds.IsEmpty && !double.IsNaN(bounds.Left))
        {
            window.Width = bounds.Width;
            window.Height = bounds.Height;
            window.Left = bounds.Left;
            window.Top = bounds.Top;
        }

        window.AdoptSearch(this);
        window.SourceInitialized += (_, _) => placeBeforeShown(window);
        window.Show();
        var shown = sw.Elapsed.TotalMilliseconds;
        if (_tabs.Detach(tab) is not { } session)
        {
            window.CloseAfterLastTabLeft();
            return null;
        }

        var detached = sw.Elapsed.TotalMilliseconds;
        window._tabs.Attach(session, 0);
        window.UpdateLayout();
        LastTearOffBreakdown = FormattableString.Invariant(
            $"constructor {created:F0} ms, show {shown - created:F0} ms, leave here {detached - shown:F0} ms, attach and layout {sw.Elapsed.TotalMilliseconds - detached:F0} ms");
        AppLog.Info(LogCategory.General, "tabs: tear-off window: " + LastTearOffBreakdown);
        return window;
    }

    /// <summary>Takes the session's tab out of this window without disposing it (it goes to another window). Null if it is not here.</summary>
    internal DocumentSession? ReleaseTab(DocumentSession session) =>
        _tabs.FindTab(session) is { } tab ? _tabs.Detach(tab) : null;

    /// <summary>A session from another window joins this one at <paramref name="index"/> and becomes the active tab.</summary>
    internal void AcceptTab(DocumentSession session, int index) => _tabs.Attach(session, index);

    /// <summary>
    /// The window's last tab went to another window: it closes without questions (nothing left to ask about) and without
    /// remembering its placement or files (it only carried a tab). Nothing happens while it still has tabs.
    /// </summary>
    internal void CloseAfterLastTabLeft()
    {
        if (_tabs.Count > 0 || _closeConfirmed)
        {
            return;
        }

        _closeConfirmed = true;
        Dispatcher.BeginInvoke(Close);
    }

    /// <summary>
    /// The bar of this window as a drop target for a dragged tab, or null when the window does not take tabs now (closing,
    /// hidden, minimized, or disabled by a modal dialog).
    /// </summary>
    internal TabBarGeometry? TabDropBar()
    {
        if (_windowClosing || _closeConfirmed || !IsVisible || WindowState == WindowState.Minimized)
        {
            return null;
        }

        var hwnd = NativeWindows.Handle(this);
        return hwnd != IntPtr.Zero && NativeWindows.IsEnabled(hwnd) ? TabBar.GetGeometry() : null;
    }

    /// <summary>
    /// A torn-off window searches like the window it came from (query, case option, popup open or not), so the tab's kept
    /// hits appear at once in its view. The popup itself becomes visible only when the drag ends
    /// (<see cref="ShowAdoptedSearchPopup"/>): showing its text field in a new window costs about 100 ms (measured), which
    /// would stall the window under the pointer at the moment of tearing off.
    /// </summary>
    private void AdoptSearch(MainWindow source)
    {
        _search.CopyQueryFrom(source._search);
        SetSearchInput(_search.Query);
        SearchMatchCase.IsChecked = _search.MatchCase;
    }

    /// <summary>The drag that created this window ended with the window staying: an adopted open search shows its popup.</summary>
    internal void ShowAdoptedSearchPopup()
    {
        if (_search.IsOpen && SearchPopup.Visibility != Visibility.Visible)
        {
            SearchPopup.Visibility = Visibility.Visible;
            PlaceSearchPopup();
        }
    }

    /// <summary>
    /// The drop targets at or near the pointer in z order (topmost first; frames within <see cref="TabBarHitTest.SearchMargin"/>
    /// pixels, so the tolerance around a bar works at a window's edge): windows of this application with their tab bar if
    /// they take tabs now, any other window as a cover. Shared by dragging a tab and moving a whole window (decision 88).
    /// </summary>
    internal static IReadOnlyList<TabDropWindow> TabDropWindowsAt(PointD pointer)
    {
        var ours = WindowsByHandle();
        var result = new List<TabDropWindow>();
        foreach (var (hwnd, bounds) in NativeWindows.WindowsAt(pointer, max: 8, TabBarHitTest.SearchMargin))
        {
            result.Add(ours.TryGetValue(hwnd, out var window)
                ? new TabDropWindow(window, bounds, window.TabDropBar())
                : new TabDropWindow(hwnd, bounds, null));
        }

        return result;
    }

    /// <summary>
    /// Every window the user sees right now with its frame, keyed like <see cref="TabDropWindowsAt"/> (the window object
    /// for windows of this app, the handle otherwise): the covers at the start of a window move (decision 88).
    /// </summary>
    internal static IReadOnlyDictionary<object, RectD> VisibleWindowsSnapshot()
    {
        var ours = WindowsByHandle();
        var result = new Dictionary<object, RectD>();
        foreach (var (hwnd, bounds) in NativeWindows.VisibleWindows())
        {
            result[ours.TryGetValue(hwnd, out var window) ? window : hwnd] = bounds;
        }

        return result;
    }

    private static Dictionary<IntPtr, MainWindow> WindowsByHandle()
    {
        var ours = new Dictionary<IntPtr, MainWindow>();
        foreach (var window in Application.Current.Windows.OfType<MainWindow>())
        {
            var hwnd = NativeWindows.Handle(window);
            if (hwnd != IntPtr.Zero)
            {
                ours[hwnd] = window;
            }
        }

        return ours;
    }
}
