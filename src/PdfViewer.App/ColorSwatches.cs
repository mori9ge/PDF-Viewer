using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App;

/// <summary>A row of color buttons (context menus, toolbar drop-downs). The current color gets a frame.</summary>
internal static class ColorSwatches
{
    public static WrapPanel Create(IEnumerable<(string Name, AnnotationColor Color)> colors, AnnotationColor? current, Action<AnnotationColor> pick, double maxWidth = 220)
    {
        var panel = new WrapPanel { Margin = new Thickness(4, 2, 4, 4), MaxWidth = maxWidth };
        foreach (var (name, color) in colors)
        {
            var selected = current == color;
            var button = new Button
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                ToolTip = name,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(selected ? 2 : 1),
                Content = new Border { Background = new SolidColorBrush(AnnotationVisuals.ToColor(color)), Width = 16, Height = 16, CornerRadius = new CornerRadius(3) },
            };
            button.SetResourceReference(Control.BorderBrushProperty, selected ? Theme.ThemeKeys.TextPrimary : Theme.ThemeKeys.ControlStroke);
            var sample = (Border)button.Content;
            sample.SetResourceReference(Border.BorderBrushProperty, Theme.ThemeKeys.UserColorOutline);
            sample.SetResourceReference(Border.BorderThicknessProperty, Theme.ThemeKeys.UserColorStroke);
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => pick(color);
            panel.Children.Add(button);
        }

        return panel;
    }
}
