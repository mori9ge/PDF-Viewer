using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PdfViewer.Core;

namespace PdfViewer.App.Tabs;

/// <summary>
/// Feedback while a whole window is moved (phase J5.5, decision 88). On the target bar: the insertion marker at the
/// pointer with a placeholder next to it (the tab's name for one tab, "3 Tabs" for several). On the moved window's own
/// bar, right below the title bar the user holds: the hint while docking is blocked (the target bar lies under the
/// opaque moved window there). Both are elements of the bar's overlay: no tab moves aside, nothing is laid out again,
/// no window is created (a popup would cost a window handle, measured about 40 ms the first time). System colors (high
/// contrast); updated only when something changes (no flicker).
/// </summary>
internal sealed partial class TabStrip
{
    /// <summary>Gap between the marker and the placeholder (DIP).</summary>
    private const double PlaceholderGap = 4;

    private Border? _dockPlaceholder;
    private TextBlock? _dockPlaceholderText;
    private Border? _dockHint;
    private TextBlock? _dockHintText;
    private int _dockSlot = -1;

    /// <summary>
    /// Whether a press on <paramref name="source"/> (an element of this bar) is on its empty part: not on a tab, its close
    /// button, the scroll arrows or "Alle Tabs". The window treats such a press like one on its title bar (decision 88).
    /// </summary>
    internal bool IsEmptyArea(DependencyObject? source)
    {
        for (var d = source; d is not null && !ReferenceEquals(d, this); d = ParentOf(d))
        {
            if (d is TabHeader or System.Windows.Controls.Primitives.ButtonBase)
            {
                return false;
            }
        }

        return source is not null;
    }

    private static DependencyObject? ParentOf(DependencyObject d) =>
        d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    /// <summary>The placeholder shown while a window would dock here (UI test), or null.</summary>
    internal string? DockPlaceholderForTest => _dockPlaceholder?.Visibility == Visibility.Visible ? _dockPlaceholderText?.Text : null;

    /// <summary>The hint shown while docking is blocked (UI test), or null.</summary>
    internal string? DockHintForTest => _dockHint?.Visibility == Visibility.Visible ? _dockHintText?.Text : null;

    /// <summary>The tabs of a moved window would be inserted before <paramref name="index"/> (0..Count): marker and placeholder.</summary>
    internal void ShowDockPlaceholder(int index, string text)
    {
        HideDockHint();
        var slot = Math.Clamp(index, 0, _tabs.Count);
        if (_dockPlaceholder is null || _dockPlaceholderText is null)
        {
            (_dockPlaceholder, _dockPlaceholderText) = CreateLabel(Theme.ThemeKeys.Accent, Theme.ThemeKeys.TextOnAccent, null, "Einfügestelle");
            _dockPlaceholderText.FontWeight = FontWeights.SemiBold;
            _dockPlaceholder.MaxWidth = MaxTabWidth;
            _overlay.Children.Add(_dockPlaceholder);
        }

        var height = Math.Max(0, ActualHeight - 12);
        if (slot == _dockSlot && _dockPlaceholder.Visibility == Visibility.Visible && _dockPlaceholderText.Text == text
            && Math.Abs(_dockPlaceholder.Height - height) < 0.5)
        {
            return; // unchanged: nothing is touched
        }

        _dockSlot = slot;
        ShowDropMarker(slot);
        _dockPlaceholderText.Text = text;
        _dockPlaceholder.Height = height;
        _dockPlaceholder.Visibility = Visibility.Visible;
        var width = MeasureWidth(_dockPlaceholder);

        // Right of the marker; left of it where the visible part of the bar ends (last place of a full bar).
        var marker = Math.Max(0, (slot * _tabWidth) - 1);
        var left = marker + PlaceholderGap;
        var visibleRight = _scroller.HorizontalOffset + _scroller.ViewportWidth;
        if (left + width > visibleRight)
        {
            left = Math.Max(_scroller.HorizontalOffset, marker - PlaceholderGap - width);
        }

        Canvas.SetLeft(_dockPlaceholder, left);
        Canvas.SetTop(_dockPlaceholder, 6);
    }

    /// <summary>Docking is blocked: a short hint in this bar, centered under the pointer (screen pixels), inside the visible part.</summary>
    internal void ShowDockHint(string text, PointD pointer)
    {
        if (_dockHint is null || _dockHintText is null)
        {
            (_dockHint, _dockHintText) = CreateLabel(Theme.ThemeKeys.Surface, Theme.ThemeKeys.TextPrimary, Theme.ThemeKeys.Divider, "Hinweis");
            Panel.SetZIndex(_dockHint, 1);
            _overlay.Children.Add(_dockHint);
        }

        var changed = _dockHintText.Text != text || _dockHint.Visibility != Visibility.Visible;
        _dockHintText.Text = text;
        _dockHint.Height = Math.Max(0, ActualHeight - 10);
        _dockHint.Visibility = Visibility.Visible;
        var width = changed || _dockHint.DesiredSize.Width <= 0 ? MeasureWidth(_dockHint) : _dockHint.DesiredSize.Width;
        var x = PresentationSource.FromVisual(_panel) is null || double.IsNaN(pointer.X)
            ? _scroller.HorizontalOffset
            : _panel.PointFromScreen(new Point(pointer.X, pointer.Y)).X;
        var min = _scroller.HorizontalOffset;
        var max = Math.Max(min, _scroller.HorizontalOffset + _scroller.ViewportWidth - width);
        var left = Math.Clamp(x - (width / 2), min, max);
        if (changed || Math.Abs(Canvas.GetLeft(_dockHint) - left) >= 1)
        {
            Canvas.SetLeft(_dockHint, left);
            Canvas.SetTop(_dockHint, 5);
        }
    }

    /// <summary>The moved window left this bar, was released or the move was canceled: marker and placeholder disappear.</summary>
    internal void HideDockPlaceholder()
    {
        if (_dockSlot >= 0 || _dockPlaceholder?.Visibility == Visibility.Visible)
        {
            HideDropMarker();
        }

        _dockSlot = -1;
        if (_dockPlaceholder is not null)
        {
            _dockPlaceholder.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>The pointer left the target bar, or the move ended: the hint disappears.</summary>
    internal void HideDockHint()
    {
        if (_dockHint is not null)
        {
            _dockHint.Visibility = Visibility.Collapsed;
        }
    }

    private static double MeasureWidth(FrameworkElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return element.DesiredSize.Width;
    }

    private static (Border, TextBlock) CreateLabel(object background, object foreground, object? border, string name)
    {
        var text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, foreground);
        var label = new Border
        {
            Child = text,
            Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(border is null ? 0 : 1),
            Visibility = Visibility.Collapsed,
            SnapsToDevicePixels = true,
        };
        label.SetResourceReference(Border.BackgroundProperty, background);
        if (border is not null)
        {
            label.SetResourceReference(Border.BorderBrushProperty, border);
        }

        AutomationProperties.SetName(label, name);
        return (label, text);
    }
}
