using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PdfViewer.Core.Rendering;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Decision 162: looks at the real elements of everything the design scenario shows and compares the color of each text with
/// what lies behind it. Finds what no token test can: a control that still takes a color of the system or of the other theme.
/// </summary>
internal sealed partial class UiTest
{
    private readonly SortedSet<string> _unreadable = new(StringComparer.Ordinal);
    private int _readableTexts;

    /// <summary>Checks all enabled, visible texts and icons below <paramref name="root"/>.</summary>
    private void CheckReadable(DependencyObject root, string where)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false })
            {
                continue;
            }

            if (child is TextBlock { IsEnabled: true, ActualWidth: > 0, Foreground: SolidColorBrush foreground } text && !string.IsNullOrWhiteSpace(text.Text)
                && BackgroundBehind(text) is { } background)
            {
                _readableTexts++;
                var ratio = ColorContrast.Ratio(ColorContrast.Over((foreground.Color.A, foreground.Color.R, foreground.Color.G, foreground.Color.B), background), background);
                var isIcon = text.Text.Length == 1 && text.Text[0] >= 0xE000;
                if (ratio < (isIcon ? ColorContrast.NonTextMinimum : ColorContrast.TextMinimum))
                {
                    _unreadable.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: \"{Shorten(text.Text)}\" {foreground.Color} on #{background.R:X2}{background.G:X2}{background.B:X2} = {ratio:F1}:1"));
                }
            }

            if (child is RichTextBox { Document.Foreground: SolidColorBrush written } field && BackgroundBehind(field) is { } behind)
            {
                _readableTexts++;
                var ratio = ColorContrast.Ratio((written.Color.R, written.Color.G, written.Color.B), behind);
                if (ratio < ColorContrast.TextMinimum)
                {
                    _unreadable.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: rich text {written.Color} = {ratio:F1}:1"));
                }
            }

            CheckReadable(child, where);
        }
    }

    /// <summary>The fills of all ancestors on top of each other, down to the first opaque one; null if there is none.</summary>
    private static (byte R, byte G, byte B)? BackgroundBehind(DependencyObject element)
    {
        var fills = new List<Color>();
        for (var e = element; e is not null; e = VisualTreeHelper.GetParent(e))
        {
            var brush = e switch
            {
                Border border => border.Background,
                Panel panel => panel.Background,
                TextBlock text => text.Background,
                _ => null, // controls paint their background through a border of their template
            };
            if (brush is not SolidColorBrush { Color.A: > 0 } solid)
            {
                continue;
            }

            fills.Add(solid.Color);
            if (solid.Color.A == 255)
            {
                var result = (solid.Color.R, solid.Color.G, solid.Color.B);
                for (var i = fills.Count - 2; i >= 0; i--)
                {
                    result = ColorContrast.Over((fills[i].A, fills[i].R, fills[i].G, fills[i].B), result);
                }

                return result;
            }
        }

        return null;
    }

    private void ReportReadable(string theme, int minimum = 100)
    {
        Log(_unreadable.Count == 0 && _readableTexts > minimum
            ? $"readable texts ({theme}): ok, {_readableTexts} checked"
            : $"readable texts ({theme}): FAILED ({_readableTexts} checked) " + string.Join("; ", _unreadable));
        _unreadable.Clear();
        _readableTexts = 0;
    }
}
