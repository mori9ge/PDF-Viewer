using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using PdfViewer.App.Tabs;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Docking the whole window onto the tab bar of another window (phase J5.5, decision 88): moved with Windows' own move
/// loop (title bar) and released with the pointer over another window's bar, all tabs go there and this window closes.
/// The loop is followed by <see cref="WindowMoveDocking"/>; target and hysteresis come from
/// <see cref="WindowDockPolicy"/>, the hit test is the one of a dragged tab. The move itself is
/// <see cref="MoveAllTabsTo"/>, also used when a torn-off tab's window is dropped onto a bar (decision 85).
/// </summary>
public partial class MainWindow
{
    private WindowMoveDocking? _moveDock;

    /// <summary>The move loop of this window (UI test).</summary>
    internal WindowMoveDocking MoveDock => _moveDock ??= new WindowMoveDocking(this);

    /// <summary>
    /// Docking is blocked: a document of this window is being saved, exported or printed or still opened, or the window
    /// is closing. An empty window is not blocked (it just never docks).
    /// </summary>
    internal bool IsDockBlocked => _tabs.Count > 0 && (_windowClosing || _closeConfirmed || !_tabs.CanDetachAll);

    /// <summary>The placeholder in the target bar: the tab's name for one tab, else "n Tabs".</summary>
    internal string DockPlaceholderText => WindowDockPolicy.PlaceholderText(_tabs.Tabs.Select(t => t.DisplayName).ToList());

    /// <summary>Why docking is blocked ("Speichern läuft, Andocken derzeit nicht möglich"), from the busy documents of this window.</summary>
    internal string DockBlockedText
    {
        get
        {
            var kinds = new HashSet<SessionTaskKind>();
            foreach (var session in _tabs.Sessions)
            {
                kinds.UnionWith(session.Tasks.RunningKinds);
                if (session.IsSaving && session.Tasks.RunningKinds.Count == 0)
                {
                    kinds.Add(SessionTaskKind.Save);
                }
            }

            return WindowDockPolicy.BlockedText(kinds, _tabs.Tabs.Any(t => t.IsLoading));
        }
    }

    /// <summary>Time of the last <see cref="MoveAllTabsTo"/> on the UI thread (UI test, README).</summary>
    internal static double LastDockMilliseconds { get; private set; }

    /// <summary>
    /// Moves ALL tabs of this window into <paramref name="target"/> before <paramref name="index"/> as one block in their
    /// order, this window's active tab active there (<see cref="TabManager{TSession}.TransferAllTo"/>): for both windows a
    /// tab switch, nothing is opened, saved, asked or disposed. Afterwards this window is empty and closes without a
    /// question (<see cref="CloseAfterLastTabLeft"/>); the target is activated and brought to the front. If taking them in
    /// fails half-way (e.g. the target was closed meanwhile), every tab is back here and this window stays.
    /// </summary>
    internal TabTransferResult MoveAllTabsTo(MainWindow target, int index, bool activate)
    {
        if (ReferenceEquals(target, this) || _windowClosing || _closeConfirmed || target.TabDropBar() is null)
        {
            return new TabTransferResult(TabTransferOutcome.Refused, 0, null);
        }

        var sw = Stopwatch.StartNew();
        var names = DockPlaceholderText;
        var result = _tabs.TransferAllTo(target._tabs, index);
        LastDockMilliseconds = sw.Elapsed.TotalMilliseconds;
        switch (result.Outcome)
        {
            case TabTransferOutcome.Moved:
                AppLog.Info(LogCategory.Document, FormattableString.Invariant($"tabs: {names} moved into another window at {index} in {LastDockMilliseconds:F0} ms"));
                if (activate)
                {
                    target.Activate();
                }

                break;
            case TabTransferOutcome.RolledBack:
                AppLog.Warning(LogCategory.Document, $"tabs: moving {names} into another window failed, they stay here: {result.Error}");
                ShowStatus("Die Tabs konnten nicht in das andere Fenster übernommen werden; sie bleiben hier.");
                break;
        }

        return result;
    }

    private void InitializeWindowDock()
    {
        SourceInitialized += (_, _) => MoveDock.Attach(HwndSource.FromHwnd(NativeWindows.Handle(this)));
        _tabs.CloseRequested += (_, _) => CloseAfterLastTabLeft();
        HeaderBar.MouseLeftButtonDown += OnHeaderMouseDown;
    }

    /// <summary>
    /// The empty part of the header row works like the title bar (decision 88): pressing there starts Windows' own move
    /// loop (<see cref="Window.DragMove"/>, SC_MOVE with HTCAPTION, so docking applies as for the title bar, and a
    /// maximized window is restored while dragged); a double click maximizes or restores. Tabs, their close buttons, the
    /// scroll arrows, "Alle Tabs" and the menu button keep their own behavior.
    /// </summary>
    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsWindowDragArea(e.OriginalSource as DependencyObject))
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // the button was released before the loop started: nothing to move
        }
    }

    /// <summary>Whether a press on <paramref name="source"/> is on the empty part of the header row (the window's drag area).</summary>
    private bool IsWindowDragArea(DependencyObject? source) =>
        ReferenceEquals(source, HeaderBar) || source is Grid { Parent: Border header } && ReferenceEquals(header, HeaderBar)
        || (source is not null && TabBar.IsAncestorOf(source) && TabBar.IsEmptyArea(source))
        || ReferenceEquals(source, TabBar);

    /// <summary>Whether a press at a screen point (physical pixels) would move the window (UI test).</summary>
    internal bool IsWindowDragAreaForTest(Core.PointD screen) =>
        Content is UIElement root && IsWindowDragArea(root.InputHitTest(root.PointFromScreen(new Point(screen.X, screen.Y))) as DependencyObject);
}
