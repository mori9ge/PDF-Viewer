using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Toolbar;

namespace PdfViewer.App;

/// <summary>
/// Main toolbar (phase O2, decision 101): icons only, names and tooltips from <see cref="ToolbarConfiguration"/> (Core),
/// groups in a fixed order with a fine divider between them. When the window is narrow, <see cref="ToolbarOverflow"/>
/// (Core) decides which groups move into the "…" menu at the right end of the left part; the groups themselves move
/// (not copies), so split buttons, fields and their states keep working there. The sidebar switch is one button that
/// sits at the left of the toolbar while the sidebar is hidden and in the sidebar's header while it is shown. Undo and
/// redo act on the active document's central history only (never on a text field's own undo).
/// </summary>
public partial class MainWindow
{
    /// <summary>Width reserved for the "…" button (32 DIP plus its margin).</summary>
    private const double MoreButtonWidth = 36;

    private readonly Dictionary<ToolbarGroup, FrameworkElement> _toolbarGroups = new();

    /// <summary>Strong reference: <see cref="CommandManager.RequerySuggested"/> holds its handlers weakly.</summary>
    private EventHandler? _historyRequery;

    private ToolbarOverflowResult _toolbarOverflow = new(Array.Empty<ToolbarGroup>(), Array.Empty<ToolbarGroup>());

    private void InitializeToolbar()
    {
        foreach (var item in ToolbarConfiguration.Items)
        {
            if (FindName(item.ElementName) is FrameworkElement element)
            {
                AutomationProperties.SetName(element, item.Name);
                element.ToolTip = item.ToolTip;
                if (item.IsButton)
                {
                    AutomationProperties.SetHelpText(element, item.ToolTip);
                }
            }
        }

        foreach (var spec in ToolbarConfiguration.Groups)
        {
            _toolbarGroups[spec.Group] = (FrameworkElement)FindName(spec.ElementName);
        }

        foreach (var button in new[] { UndoButton, RedoButton })
        {
            ToolTipService.SetShowOnDisabled(button, true);
        }

        ToolbarBar.SizeChanged += (_, _) => UpdateToolbarOverflow();
        Loaded += (_, _) => UpdateToolbarOverflow();
        ToolbarMorePopup.Opened += (_, _) => UpdateToolbarDividers();
        _historyRequery = (_, _) => UpdateHistoryButtons();
        CommandManager.RequerySuggested += _historyRequery;
        Closed += (_, _) => CommandManager.RequerySuggested -= _historyRequery;
        UpdateHistoryButtons();
    }

    // ---------------------------------------------------------------- undo / redo

    private void OnUndoButtonClick(object sender, RoutedEventArgs e)
    {
        if (CanEdit)
        {
            _session!.Model.Undo();
        }

        UpdateHistoryButtons();
    }

    private void OnRedoButtonClick(object sender, RoutedEventArgs e)
    {
        if (CanEdit)
        {
            _session!.Model.Redo();
        }

        UpdateHistoryButtons();
    }

    private void OnActiveHistoryChanged(object? sender, EventArgs e) => UpdateHistoryButtons();

    /// <summary>Enabled state and tooltips (with the action's name) of undo and redo, from the active document.</summary>
    private void UpdateHistoryButtons()
    {
        var state = UndoRedoState.From(_session?.Model, CanEdit);
        UndoButton.IsEnabled = state.CanUndo;
        RedoButton.IsEnabled = state.CanRedo;
        UndoButton.ToolTip = state.UndoToolTip;
        RedoButton.ToolTip = state.RedoToolTip;
    }

    /// <summary>State of the undo and redo buttons (UI test).</summary>
    internal (bool Undo, bool Redo, string UndoTip, string RedoTip) HistoryButtonsForTest =>
        (UndoButton.IsEnabled, RedoButton.IsEnabled, (string)UndoButton.ToolTip, (string)RedoButton.ToolTip);

    internal Button UndoButtonForTest => UndoButton;

    internal Button RedoButtonForTest => RedoButton;

    // ---------------------------------------------------------------- sidebar switch

    /// <summary>
    /// The one sidebar switch: at the left of the toolbar while the sidebar is hidden, in the sidebar's header while it is
    /// shown. Moving the element keeps its command, state and keyboard focus.
    /// </summary>
    private void PlaceSidebarToggle(bool sidebarVisible)
    {
        var target = sidebarVisible ? SidebarHeaderToggleHost : SidebarToggleHost;
        SidebarToggleHost.Visibility = sidebarVisible ? Visibility.Collapsed : Visibility.Visible;
        if (!ReferenceEquals(SidebarToggle.Parent, target))
        {
            var hadFocus = SidebarToggle.IsKeyboardFocused;
            ((Border)SidebarToggle.Parent).Child = null;
            target.Child = SidebarToggle;
            if (hadFocus)
            {
                Dispatcher.BeginInvoke(() => SidebarToggle.Focus());
            }
        }

        UpdateToolbarOverflow();
    }

    /// <summary>Where the sidebar switch is now: true in the sidebar's header (UI test).</summary>
    internal bool SidebarToggleInHeaderForTest => ReferenceEquals(SidebarToggle.Parent, SidebarHeaderToggleHost);

    // ---------------------------------------------------------------- narrow window

    /// <summary>Puts every group into the toolbar or the "…" menu for the toolbar's current width (O2.6).</summary>
    private void UpdateToolbarOverflow()
    {
        if (_toolbarGroups.Count == 0)
        {
            return;
        }

        var widths = new List<ToolbarGroupWidth>();
        foreach (var spec in ToolbarConfiguration.Groups)
        {
            var group = _toolbarGroups[spec.Group];
            var visible = IsGroupNeeded(group);
            group.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            widths.Add(new ToolbarGroupWidth(spec.Group, visible ? NaturalWidth(group) : 0, visible));
        }

        // The border's inner width: the grid itself is arranged as wide as its content when that does not fit.
        var available = ToolbarBar.ActualWidth - ToolbarBar.Padding.Left - ToolbarBar.Padding.Right - ToolbarBar.BorderThickness.Left - ToolbarBar.BorderThickness.Right;
        if (available <= 0)
        {
            return;
        }

        _toolbarOverflow = ToolbarOverflow.Compute(widths, available, MoreButtonWidth);
        ToolbarMeasureForTest = string.Join(", ", widths.Where(w => w.Visible).Select(w => FormattableString.Invariant($"{w.Group} {w.Width:F0}"))) + FormattableString.Invariant($" of {available:F0}");
        foreach (var spec in ToolbarConfiguration.Groups)
        {
            Panel host = _toolbarOverflow.Overflow.Contains(spec.Group) ? ToolbarOverflowPanel : spec.Side == ToolbarSide.Left ? ToolbarLeft : ToolbarRight;
            MoveGroup(spec.Group, host);
        }

        ToolbarMoreButton.Visibility = _toolbarOverflow.HasOverflow ? Visibility.Visible : Visibility.Collapsed;
        if (!_toolbarOverflow.HasOverflow)
        {
            ToolbarMoreButton.IsChecked = false;
        }

        UpdateToolbarDividers();
    }

    /// <summary>A group is shown when any of its parts (after the divider) is; contextual groups hide their whole panel.</summary>
    private static bool IsGroupNeeded(FrameworkElement group) => group switch
    {
        Panel panel => panel.Children.OfType<UIElement>().Skip(1).Any(c => c.Visibility == Visibility.Visible),
        Border border => border.Child is not null,
        _ => true,
    };

    /// <summary>Width of a group on one line, wherever it is now (toolbar or overflow menu).</summary>
    private static double NaturalWidth(FrameworkElement group)
    {
        if (group is Panel panel)
        {
            var width = 0.0;
            foreach (UIElement child in panel.Children)
            {
                child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                width += child.DesiredSize.Width;
            }

            return width + group.Margin.Left + group.Margin.Right;
        }

        group.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return group.DesiredSize.Width;
    }

    /// <summary>Moves a group into <paramref name="host"/> at its place in toolbar order (no-op if it is there).</summary>
    private void MoveGroup(ToolbarGroup group, Panel host)
    {
        var element = _toolbarGroups[group];
        if (!ReferenceEquals(element.Parent, host))
        {
            if (element.IsKeyboardFocusWithin)
            {
                Canvas.Focus(); // the focused element must not vanish into a closed popup
            }

            ((Panel)element.Parent).Children.Remove(element);
            var order = ToolbarConfiguration.Groups.Select(g => g.Group).ToList();
            var index = host.Children.OfType<FrameworkElement>()
                .Count(c => _toolbarGroups.FirstOrDefault(p => ReferenceEquals(p.Value, c)) is { Value: not null } entry && order.IndexOf(entry.Key) < order.IndexOf(group));
            host.Children.Insert(index, element);
        }
    }

    /// <summary>The first shown group of each part (and of the menu) has no divider in front of it.</summary>
    private void UpdateToolbarDividers()
    {
        foreach (var host in new Panel[] { ToolbarLeft, ToolbarRight, ToolbarOverflowPanel })
        {
            var first = true;
            foreach (var group in host.Children.OfType<FrameworkElement>())
            {
                if (group.Visibility != Visibility.Visible)
                {
                    continue;
                }

                if (group is Panel { Children.Count: > 0 } panel && panel.Children[0] is Border divider)
                {
                    divider.Visibility = first ? Visibility.Collapsed : Visibility.Visible;
                }

                first = false;
            }
        }
    }

    /// <summary>The widths of the last overflow decision (UI test).</summary>
    internal string ToolbarMeasureForTest { get; private set; } = string.Empty;

    /// <summary>Which groups are in the "…" menu now (UI test).</summary>
    internal IReadOnlyList<ToolbarGroup> ToolbarOverflowForTest => _toolbarOverflow.Overflow;

    /// <summary>
    /// The automation names of the toolbar's visible elements from left to right (UI test, O2.8): the left part, the "…"
    /// button, the right part; only elements named in the configuration.
    /// </summary>
    internal IReadOnlyList<string> ToolbarOrderForTest()
    {
        var names = new List<string>();
        void Collect(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is UIElement { Visibility: not Visibility.Visible })
                {
                    continue;
                }

                if (child is FrameworkElement fe && ToolbarConfiguration.Items.Any(i => i.ElementName == fe.Name) || ReferenceEquals(child, ToolbarMoreButton))
                {
                    names.Add(AutomationProperties.GetName(child));
                }

                Collect(child);
            }
        }

        Collect(ToolbarLeft);
        if (ToolbarMoreButton.Visibility == Visibility.Visible)
        {
            names.Add(AutomationProperties.GetName(ToolbarMoreButton));
        }

        Collect(ToolbarRight);
        return names;
    }

    /// <summary>Left edge of the toolbar in window coordinates (UI test: it moves with the sidebar).</summary>
    internal double ToolbarLeftEdgeForTest => ToolbarBar.TranslatePoint(new Point(0, 0), this).X;

    /// <summary>Whether a settings button exists anywhere in the toolbar (UI test: it must not).</summary>
    internal bool ToolbarHasSettingsButtonForTest()
    {
        bool Find(DependencyObject root) => LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()
            .Any(c => (c is FrameworkElement fe && (fe.Name.Contains("Settings", StringComparison.Ordinal) || AutomationProperties.GetName(fe).Contains("Einstellungen", StringComparison.Ordinal))) || Find(c));
        return Find(ToolbarBar) || Find(ToolbarOverflowPanel);
    }

    /// <summary>Elements of the toolbar row that are visible but not entirely inside it (UI test: nothing may be cut off).</summary>
    internal IReadOnlyList<string> ToolbarClippedElementsForTest()
    {
        var clipped = new List<string>();
        var width = ToolbarBar.ActualWidth;
        foreach (var item in ToolbarConfiguration.Items)
        {
            if (FindName(item.ElementName) is FrameworkElement { IsVisible: true } element && element.IsDescendantOf(ToolbarBar))
            {
                var left = element.TranslatePoint(new Point(0, 0), ToolbarBar).X;
                if (left < -0.5 || left + element.ActualWidth > width + 0.5)
                {
                    clipped.Add(item.Name);
                }
            }
        }

        return clipped;
    }

    /// <summary>
    /// Search popup relative to the toolbar (UI test, O3): gap between the toolbar's bottom and the popup's top, and
    /// between the popup's right edge and the toolbar's right edge (the vertical scroll bar's width plus margin).
    /// </summary>
    internal (double Top, double Right) SearchPopupGapForTest
    {
        get
        {
            var origin = SearchPopup.TranslatePoint(new Point(0, 0), ToolbarBar);
            return (origin.Y - ToolbarBar.ActualHeight, ToolbarBar.ActualWidth - (origin.X + SearchPopup.ActualWidth));
        }
    }

    /// <summary>
    /// Where the drop-downs of rotate, pen and highlighter open (UI test, O3): placement mode and whether their target is
    /// the visible split button inside the toolbar, opened once each.
    /// </summary>
    internal IReadOnlyList<string> DropDownPlacementsForTest()
    {
        var result = new List<string>();
        string Describe(string name, UIElement? target, PlacementMode mode, FrameworkElement owner) =>
            $"{name}: {mode} of {(target as FrameworkElement)?.Name} ({(ReferenceEquals(target, owner) && owner.IsVisible && owner.IsDescendantOf(ToolbarBar) ? "split button in the toolbar" : "WRONG TARGET")})";

        var rotate = OpenRotateMenuForTest();
        result.Add(Describe("Drehen", rotate.PlacementTarget, rotate.Placement, RotateSplitButton));
        rotate.IsOpen = false;
        var highlighter = OpenHighlighterMenuForTest();
        result.Add(Describe("Textmarker", highlighter.PlacementTarget, highlighter.Placement, HighlighterSplitButton));
        highlighter.IsOpen = false;
        OpenPenPopupForTest();
        result.Add(Describe("Stift", _penPopup!.PlacementTarget, _penPopup.Placement, PenSplitButton));
        ClosePenPopupForTest();
        return result;
    }

    /// <summary>Opens the "…" menu and returns its content (UI test screenshot).</summary>
    internal FrameworkElement OpenToolbarMoreForTest()
    {
        ToolbarMoreButton.IsChecked = true;
        return (FrameworkElement)ToolbarMorePopup.Child;
    }

    internal void CloseToolbarMoreForTest() => ToolbarMoreButton.IsChecked = false;

    /// <summary>
    /// The toolbar's elements in keyboard order (UI test, O2.7): Tab from the first focusable element of the toolbar until
    /// focus leaves it; names of configured elements only.
    /// </summary>
    internal IReadOnlyList<string> ToolbarTabOrderForTest()
    {
        var names = new List<string>();
        var start = ToolbarConfiguration.Items.Select(i => FindName(i.ElementName)).OfType<UIElement>()
            .FirstOrDefault(e => e.IsVisible && e.Focusable && e.IsEnabled && e.IsDescendantOf(ToolbarBar));
        if (start is null || !start.Focus())
        {
            return names;
        }

        for (var i = 0; i < 60 && Keyboard.FocusedElement is FrameworkElement focused && focused.IsDescendantOf(ToolbarBar); i++)
        {
            var name = AutomationProperties.GetName(focused);
            if (ToolbarConfiguration.Items.Any(item => item.ElementName == focused.Name) && !names.Contains(name))
            {
                names.Add(name);
            }

            if (!focused.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)))
            {
                break;
            }
        }

        Canvas.Focus();
        return names;
    }
}
