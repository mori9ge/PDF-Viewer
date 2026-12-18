using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App.Tabs;

/// <summary>Files dropped onto the tab bar, with the tab slot (0..Count) at the drop position.</summary>
internal sealed class TabFilesDroppedEventArgs(IReadOnlyList<string> files, int index) : EventArgs
{
    public IReadOnlyList<string> Files { get; } = files;

    public int Index { get; } = index;
}

/// <summary>A tab is to be moved to another position (released after dragging it in the bar).</summary>
internal sealed class TabMoveEventArgs(DocumentTab<DocumentSession> tab, int index) : EventArgs
{
    public DocumentTab<DocumentSession> Tab { get; } = tab;

    public int Index { get; } = index;
}

/// <summary>
/// The tab bar of a window (decision 61): an own lightweight control instead of a WPF <see cref="TabControl"/>, which would
/// create content per tab. One header per tab with name (trimmed, full path as tooltip), dirty marker, loading
/// indicator and close button (on the active tab and on hover); middle click closes. Tabs are 100–220 DIP wide; when
/// even 100 DIP do not fit, the bar scrolls horizontally with arrow buttons and offers "Alle Tabs" as a drop-down, and
/// the active tab is always scrolled into view. Dragging a tab is in <c>TabStrip.Drag</c> (decision 84). Files dragged
/// onto the bar are offered with an insertion marker. All colors are system colors, so high contrast works; sizes are
/// DIPs, so every DPI scaling stays crisp (layout rounding).
/// </summary>
internal sealed partial class TabStrip : Grid
{
    public const double MaxTabWidth = 220;
    public const double MinTabWidth = 100;
    private const double OverflowButtonsWidth = 72;
    private const double HeaderGap = 1;

    // Icons of "Segoe Fluent Icons" / "Segoe MDL2 Assets" (Private Use Area). Written as escapes: an editor or tool that
    // rewrites the file must not drop them (since J5.1 they were empty strings, so the × of the tabs was invisible).
    private const string CloseGlyph = "\uE711";
    private const string ChevronLeftGlyph = "\uE76B";
    private const string ChevronRightGlyph = "\uE76C";
    private const string ChevronDownGlyph = "\uE70D";

    private readonly StackPanel _panel = new() { Orientation = Orientation.Horizontal };
    private readonly ScrollViewer _scroller;
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Rectangle _dropMarker = new() { Width = 2, Visibility = Visibility.Collapsed };
    private readonly RepeatButton _scrollLeft;
    private readonly RepeatButton _scrollRight;
    private readonly Button _allTabs;
    private readonly Dictionary<DocumentTab<DocumentSession>, TabHeader> _headers = new();
    private IReadOnlyList<DocumentTab<DocumentSession>> _tabs = Array.Empty<DocumentTab<DocumentSession>>();
    private DocumentTab<DocumentSession>? _active;
    private double _tabWidth = MaxTabWidth;
    private bool _overflow;

    public TabStrip()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ClipToBounds = true;
        AllowDrop = true;
        Focusable = false;
        AutomationProperties.SetName(this, "Geöffnete Dokumente");

        _scrollLeft = MakeArrow(ChevronLeftGlyph, "Tabs nach links scrollen", -1);
        _scrollRight = MakeArrow(ChevronRightGlyph, "Tabs nach rechts scrollen", +1);
        _allTabs = new Button
        {
            Content = Glyph(ChevronDownGlyph, 10),
            Width = 26,
            Focusable = true,
            ToolTip = "Alle Tabs",
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _allTabs.SetResourceReference(StyleProperty, ToolBar.ButtonStyleKey);
        AutomationProperties.SetName(_allTabs, "Alle Tabs");
        _allTabs.Click += (_, _) => OpenAllTabsMenu();

        var content = new Grid();
        content.Children.Add(_panel);
        _overlay.Children.Add(_dropMarker);
        content.Children.Add(_overlay);
        _dropMarker.SetResourceReference(Shape.FillProperty, Theme.ThemeKeys.Accent);
        _scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false,
            Focusable = false,
            Content = content,
        };
        SetColumn(_scrollLeft, 0);
        SetColumn(_scroller, 1);
        SetColumn(_scrollRight, 2);
        SetColumn(_allTabs, 3);
        Children.Add(_scrollLeft);
        Children.Add(_scroller);
        Children.Add(_scrollRight);
        Children.Add(_allTabs);

        SizeChanged += (_, _) => UpdateWidths();
        PreviewMouseWheel += OnPreviewMouseWheel;
        DragEnter += OnFileDragOver;
        DragOver += OnFileDragOver;
        DragLeave += (_, _) => HideDropMarker();
        Drop += OnFileDrop;
        InitializeDragging();
    }

    /// <summary>A tab was clicked (or chosen in "Alle Tabs").</summary>
    public event EventHandler<DocumentTab<DocumentSession>>? ActivateRequested;

    /// <summary>The close button or a middle click on a tab.</summary>
    public event EventHandler<DocumentTab<DocumentSession>>? CloseRequested;

    /// <summary>A tab was dragged to another position and released there.</summary>
    public event EventHandler<TabMoveEventArgs>? MoveRequested;

    /// <summary>Files were dropped onto the bar (opened as tabs at that position).</summary>
    public event EventHandler<TabFilesDroppedEventArgs>? FilesDropped;

    /// <summary>Builds the context menu of a tab (Schließen, Andere schließen, …).</summary>
    public Func<DocumentTab<DocumentSession>, ContextMenu>? ContextMenuFor { get; set; }

    /// <summary>Whether dropped data contains files the bar accepts (PDFs and images).</summary>
    public Func<IReadOnlyList<string>, bool>? AcceptsFiles { get; set; }

    /// <summary>Current tab width (UI test).</summary>
    internal double TabWidth => _tabWidth;

    /// <summary>Scroll offset, extent and viewport of the bar (UI test).</summary>
    internal string ScrollStateForTest => FormattableString.Invariant($"offset {_scroller.HorizontalOffset:F0}, extent {_scroller.ExtentWidth:F0}, viewport {_scroller.ViewportWidth:F0}");

    /// <summary>The bar scrolls (UI test).</summary>
    internal bool IsOverflowing => _overflow;

    /// <summary>The tabs in the order shown.</summary>
    internal IReadOnlyList<DocumentTab<DocumentSession>> Tabs => _tabs;

    /// <summary>Whether the header of a tab lies fully inside the visible part of the bar (UI test).</summary>
    internal bool IsTabVisible(DocumentTab<DocumentSession> tab)
    {
        if (!_headers.TryGetValue(tab, out var header) || !header.IsVisible)
        {
            return false;
        }

        var left = header.TransformToAncestor(_scroller).Transform(new Point(0, 0)).X;
        return left >= -0.5 && left + header.ActualWidth <= _scroller.ViewportWidth + 0.5;
    }

    /// <summary>Shows the tabs in this order with <paramref name="active"/> highlighted; headers are reused.</summary>
    public void Update(IReadOnlyList<DocumentTab<DocumentSession>> tabs, DocumentTab<DocumentSession>? active)
    {
        _tabs = tabs.ToList();
        _active = active;
        foreach (var gone in _headers.Keys.Where(t => !_tabs.Contains(t)).ToList())
        {
            _panel.Children.Remove(_headers[gone]);
            _headers.Remove(gone);
        }

        for (var i = 0; i < _tabs.Count; i++)
        {
            var tab = _tabs[i];
            if (!_headers.TryGetValue(tab, out var header))
            {
                header = new TabHeader(this, tab);
                _headers[tab] = header;
            }

            var at = _panel.Children.IndexOf(header);
            if (at != i)
            {
                if (at >= 0)
                {
                    _panel.Children.RemoveAt(at);
                }

                _panel.Children.Insert(i, header);
            }

            header.Refresh(tab == active);
        }

        UpdateWidths();
        ScrollActiveIntoView();
    }

    /// <summary>Name, dirty marker or loading state of one tab changed.</summary>
    public void RefreshTab(DocumentTab<DocumentSession> tab)
    {
        if (_headers.TryGetValue(tab, out var header))
        {
            header.Refresh(tab == _active);
        }
    }

    /// <summary>Moves keyboard focus to the active tab's header (keyboard users after Ctrl+Tab, F6).</summary>
    public void FocusActiveTab()
    {
        if (_active is not null && _headers.TryGetValue(_active, out var header))
        {
            header.Focus();
        }
    }

    // ---------------------------------------------------------------- widths and overflow

    private void UpdateWidths()
    {
        var count = _tabs.Count;
        var total = ActualWidth;
        if (count == 0 || total <= 0)
        {
            SetOverflow(false);
            return;
        }

        var overflow = count * MinTabWidth > total;
        var available = overflow ? total - OverflowButtonsWidth : total;
        _tabWidth = overflow ? MinTabWidth : Math.Floor(Math.Clamp(available / count, MinTabWidth, MaxTabWidth));
        foreach (var header in _headers.Values)
        {
            header.Width = _tabWidth - HeaderGap; // slot = width + right margin, so slot math is index * _tabWidth
        }

        SetOverflow(overflow);
    }

    private void SetOverflow(bool overflow)
    {
        _overflow = overflow;
        var visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
        _scrollLeft.Visibility = visibility;
        _scrollRight.Visibility = visibility;
        _allTabs.Visibility = visibility;
        if (!overflow)
        {
            _scroller.ScrollToHorizontalOffset(0);
        }
    }

    private void ScrollActiveIntoView()
    {
        if (_active is not null && _headers.TryGetValue(_active, out var header))
        {
            // After layout: the header's position and width must be known.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (header.Parent is null)
                {
                    return;
                }

                _scroller.UpdateLayout(); // the extent must include new tabs before scrolling to them
                var left = _panel.Children.IndexOf(header) * _tabWidth;
                var offset = _scroller.HorizontalOffset;
                if (left < offset)
                {
                    _scroller.ScrollToHorizontalOffset(left);
                }
                else if (left + _tabWidth > offset + _scroller.ViewportWidth)
                {
                    _scroller.ScrollToHorizontalOffset(left + _tabWidth - _scroller.ViewportWidth);
                }
            });
        }
    }

    private RepeatButton MakeArrow(string glyph, string name, int direction)
    {
        var button = new RepeatButton
        {
            Content = Glyph(glyph, 10),
            Width = 22,
            Focusable = false,
            ToolTip = name,
            Visibility = Visibility.Collapsed,
            Delay = 300,
            Interval = 80,
        };
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset + (direction * _tabWidth));
        return button;
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_overflow)
        {
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset - (e.Delta / 120.0 * _tabWidth / 2));
            e.Handled = true;
        }
    }

    private void OpenAllTabsMenu()
    {
        var menu = new ContextMenu { PlacementTarget = _allTabs, Placement = PlacementMode.Bottom };
        foreach (var tab in _tabs)
        {
            var item = new MenuItem
            {
                Header = (tab.IsDirty ? "● " : string.Empty) + tab.DisplayName,
                IsCheckable = false,
                IsChecked = tab == _active,
                ToolTip = tab.FilePath,
            };
            var target = tab;
            item.Click += (_, _) => ActivateRequested?.Invoke(this, target);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    /// <summary>"Alle Tabs" drop-down (UI test screenshot).</summary>
    internal ContextMenu OpenAllTabsMenuForTest()
    {
        OpenAllTabsMenu();
        return (ContextMenu)ContextMenuService.GetContextMenu(_allTabs) ?? FindOpenMenu();
    }

    private static ContextMenu FindOpenMenu() => new();

    internal int IndexOf(DocumentTab<DocumentSession> tab)
    {
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (_tabs[i] == tab)
            {
                return i;
            }
        }

        return -1;
    }

    // ---------------------------------------------------------------- files dropped onto the bar

    private static string[]? DroppedFiles(DragEventArgs e) =>
        !e.Data.GetDataPresent(PageDragData.Format) ? DroppedData.ReadFileDrop(e.Data) : null;

    /// <summary>Tab slot (0..Count) for a drop at <paramref name="x"/> (panel coordinates).</summary>
    internal int SlotAt(double x) => Math.Clamp((int)Math.Round(x / _tabWidth), 0, _tabs.Count);

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        var files = DroppedFiles(e);
        if (files is null || AcceptsFiles?.Invoke(files) == false)
        {
            e.Effects = DragDropEffects.None;
            HideDropMarker();
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Copy;
        ShowDropMarker(SlotAt(e.GetPosition(_panel).X));
        e.Handled = true;
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        HideDropMarker();
        if (DroppedFiles(e) is { Length: > 0 } files)
        {
            var slot = SlotAt(e.GetPosition(_panel).X);
            e.Handled = true;

            // After the drop completes, so the source application is not blocked by dialogs.
            Dispatcher.BeginInvoke(() => FilesDropped?.Invoke(this, new TabFilesDroppedEventArgs(files, slot)));
        }
    }

    /// <summary>The insertion marker between tabs before slot <paramref name="slot"/> (0..Count): dropped files, a tab from another window.</summary>
    private void ShowDropMarker(int slot)
    {
        Canvas.SetLeft(_dropMarker, Math.Max(0, (slot * _tabWidth) - 1));
        _dropMarker.Height = Math.Max(0, ActualHeight - 4);
        Canvas.SetTop(_dropMarker, 2);
        _dropMarker.Visibility = Visibility.Visible;
    }

    private void HideDropMarker() => _dropMarker.Visibility = Visibility.Collapsed;

    /// <summary>A tab dragged from another window would be inserted before <paramref name="index"/> (0..Count) (decision 85).</summary>
    internal void ShowTabInsertionMarker(int index) => ShowDropMarker(Math.Clamp(index, 0, _tabs.Count));

    /// <summary>The dragged tab left this bar again, or was dropped.</summary>
    internal void HideTabInsertionMarker() => HideDropMarker();

    /// <summary>Where the insertion marker is drawn (UI test): its slot, or -1 when hidden.</summary>
    internal int InsertionMarkerSlotForTest =>
        _dropMarker.Visibility == Visibility.Visible ? (int)Math.Round((Canvas.GetLeft(_dropMarker) + 1) / _tabWidth) : -1;

    // ---------------------------------------------------------------- helpers

    private static TextBlock Glyph(string glyph, double size) => new()
    {
        Text = glyph,
        FontFamily = Theme.DesignTokens.IconFont,
        FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>One tab: indicator (loading spinner or dirty dot), name, close button.</summary>
    private sealed class TabHeader : Border
    {
        private readonly TabStrip _owner;
        private readonly TextBlock _title = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 2, 0) };
        private readonly TextBlock _dirty = new() { Text = "●", FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        private readonly System.Windows.Shapes.Path _spinner;
        private readonly Button _close;
        private bool _isActive;

        public TabHeader(TabStrip owner, DocumentTab<DocumentSession> tab)
        {
            _owner = owner;
            Tab = tab;
            Focusable = true;
            FocusVisualStyle = null;
            Margin = new Thickness(0, 3, HeaderGap, 0);
            Padding = new Thickness(8, 0, 2, 0);
            SetResourceReference(CornerRadiusProperty, Theme.ThemeKeys.RadiusTab);
            BorderThickness = new Thickness(0, 2, 0, 0);
            SnapsToDevicePixels = true;
            RenderTransform = Shift;
            KeyboardNavigation.SetIsTabStop(this, true);

            _spinner = CreateSpinner();
            _close = new Button
            {
                Content = Glyph(CloseGlyph, 9),
                Width = 20,
                Height = 20,
                Padding = new Thickness(0),
                Margin = new Thickness(2, 0, 2, 0),
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Schließen (Strg+W, Mittelklick)",
            };
            _close.SetResourceReference(StyleProperty, ToolBar.ButtonStyleKey);
            AutomationProperties.SetName(_close, "Tab schließen");
            _close.Click += (_, e) =>
            {
                e.Handled = true;
                owner.CloseRequested?.Invoke(owner, Tab);
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var indicator = new Grid { VerticalAlignment = VerticalAlignment.Center };
            indicator.Children.Add(_dirty);
            indicator.Children.Add(_spinner);
            SetColumn(indicator, 0);
            SetColumn(_title, 1);
            SetColumn(_close, 2);
            grid.Children.Add(indicator);
            grid.Children.Add(_title);
            grid.Children.Add(_close);
            Child = grid;

            MouseEnter += (_, _) => Refresh(_isActive);
            MouseLeave += (_, _) => Refresh(_isActive);
            PreviewMouseLeftButtonDown += OnLeftDown;
            MouseUp += OnMouseUp;
            KeyDown += OnKeyDown;
            ContextMenuOpening += OnContextMenuOpening;
            ContextMenu = new ContextMenu(); // replaced when opening
        }

        public DocumentTab<DocumentSession> Tab { get; }

        /// <summary>Horizontal displacement while tabs are dragged (DIP): the dragged tab follows the pointer, the others make room.</summary>
        public TranslateTransform Shift { get; } = new();

        /// <summary>Where <see cref="Shift"/> is heading (the end value of its animation).</summary>
        public double ShiftTarget { get; set; }

        public void Refresh(bool active)
        {
            _isActive = active;
            _title.Text = Tab.DisplayName;
            ToolTip = Tab.IsLoading ? $"{Tab.FilePath}\nwird geöffnet …" : Tab.FilePath + (Tab.IsDirty ? "\nungespeicherte Änderungen" : string.Empty);
            AutomationProperties.SetName(this, Tab.DisplayName + (Tab.IsDirty ? ", geändert" : string.Empty) + (Tab.IsLoading ? ", wird geöffnet" : string.Empty) + (active ? ", aktiv" : string.Empty));
            _dirty.Visibility = Tab.IsDirty && !Tab.IsLoading ? Visibility.Visible : Visibility.Collapsed;
            _spinner.Visibility = Tab.IsLoading ? Visibility.Visible : Visibility.Collapsed;
            _close.Visibility = active || IsMouseOver || IsKeyboardFocused ? Visibility.Visible : Visibility.Hidden;
            _title.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            if (active)
            {
                SetResourceReference(BackgroundProperty, Theme.ThemeKeys.Layer); // merges into the toolbar below (M7)
                SetResourceReference(BorderBrushProperty, Theme.ThemeKeys.Accent);
                _title.SetResourceReference(TextBlock.ForegroundProperty, Theme.ThemeKeys.TextPrimary);
            }
            else
            {
                SetResourceReference(BackgroundProperty, IsMouseOver ? Theme.ThemeKeys.SubtleHover : Theme.ThemeKeys.Chrome);
                SetResourceReference(BorderBrushProperty, IsMouseOver ? Theme.ThemeKeys.SubtleHover : Theme.ThemeKeys.Chrome);
                _title.SetResourceReference(TextBlock.ForegroundProperty, Theme.ThemeKeys.TextSecondary);
            }

            _dirty.SetResourceReference(TextBlock.ForegroundProperty, Theme.ThemeKeys.Accent);
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            Refresh(_isActive);
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            Refresh(_isActive);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (IsKeyboardFocused)
            {
                // Own focus rectangle (system color, visible in high contrast).
                var pen = Theme.DesignTokens.FrozenPen(Theme.DesignTokens.TextPrimary, 1, DashStyles.Dot);
                drawingContext.DrawRectangle(null, pen, new Rect(2.5, 1.5, Math.Max(0, ActualWidth - 5), Math.Max(0, ActualHeight - 4)));
            }
        }

        private void OnLeftDown(object sender, MouseButtonEventArgs e)
        {
            if (IsOverClose(e))
            {
                return;
            }

            _owner.ActivateRequested?.Invoke(_owner, Tab);
            _owner.OnHeaderPressed(Tab);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                _owner.CloseRequested?.Invoke(_owner, Tab);
                e.Handled = true;
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter or Key.Space:
                    _owner.ActivateRequested?.Invoke(_owner, Tab);
                    e.Handled = true;
                    break;
                case Key.Delete:
                    _owner.CloseRequested?.Invoke(_owner, Tab);
                    e.Handled = true;
                    break;
                case Key.Left or Key.Right:
                    var index = _owner._panel.Children.IndexOf(this) + (e.Key == Key.Left ? -1 : 1);
                    if (index >= 0 && index < _owner._panel.Children.Count)
                    {
                        ((UIElement)_owner._panel.Children[index]).Focus();
                    }

                    e.Handled = true;
                    break;
            }
        }

        private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (_owner.ContextMenuFor?.Invoke(Tab) is { } menu)
            {
                menu.PlacementTarget = this;
                ContextMenu = menu;
            }
            else
            {
                e.Handled = true;
            }
        }

        private bool IsOverClose(MouseEventArgs e)
        {
            var p = e.GetPosition(_close);
            return _close.IsVisible && p.X >= 0 && p.Y >= 0 && p.X <= _close.ActualWidth && p.Y <= _close.ActualHeight;
        }

        /// <summary>A small rotating arc (loading indicator), drawn in the system highlight color.</summary>
        private static System.Windows.Shapes.Path CreateSpinner()
        {
            var arc = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 6,1 A 5,5 0 1 1 1,6"),
                StrokeThickness = 1.6,
                Width = 12,
                Height = 12,
                Margin = new Thickness(0, 0, 4, 0),
                RenderTransformOrigin = new Point(0.5, 0.5),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
            };
            arc.SetResourceReference(Shape.StrokeProperty, Theme.ThemeKeys.Accent);
            var rotate = new RotateTransform();
            arc.RenderTransform = rotate;
            var spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(0.9))) { RepeatBehavior = RepeatBehavior.Forever };
            arc.IsVisibleChanged += (_, e) => rotate.BeginAnimation(RotateTransform.AngleProperty, (bool)e.NewValue ? spin : null);
            AutomationProperties.SetName(arc, "wird geöffnet");
            return arc;
        }
    }
}
