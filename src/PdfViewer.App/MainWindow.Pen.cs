using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Annotations;

namespace PdfViewer.App;

/// <summary>
/// Pen and eraser in the toolbar. The pen pop-up offers the pen colors (black and eight colors), four preset widths,
/// a slider from 0.5 to 20 pt and an opacity slider (marker pen); every change applies at once, switches to the pen
/// mode and is saved. Pen, eraser and highlighter are exclusive modes (<see cref="ToolModeState"/>).
/// </summary>
public partial class MainWindow
{
    private Popup? _penPopup;
    private Slider? _penWidthSlider;
    private Slider? _penOpacitySlider;

    partial void InitializePen()
    {
        Canvas.PenColor = AnnotationColor.ParseOrDefault(_settings.PenColor, AnnotationPalette.DefaultPen);
        Canvas.PenWidth = AnnotationPalette.ClampPenWidth(_settings.PenWidth);
        Canvas.PenOpacity = AnnotationPalette.ClampOpacity(_settings.PenOpacity);
    }

    partial void UpdatePenButtons(ToolMode mode)
    {
        PenButton.IsChecked = mode == ToolMode.Pen;
        EraserButton.IsChecked = mode == ToolMode.Eraser;
        PenColorBar.Background = new SolidColorBrush(AnnotationVisuals.ToColor(Canvas.PenColor, (byte)Math.Round(Canvas.PenOpacity * 255)));
    }

    private void OnPenButtonClick(object sender, RoutedEventArgs e) => ToggleTool(ToolMode.Pen, "Stift: auf der Seite zeichnen (Esc beendet)");

    private void OnEraserButtonClick(object sender, RoutedEventArgs e) => ToggleTool(ToolMode.Eraser, "Radieren: Striche anklicken oder überfahren (Esc beendet)");

    private void ToggleTool(ToolMode mode, string message)
    {
        Canvas.Tools.Toggle(mode);
        SetStatus(Canvas.Tools.Mode == mode ? message : "Auswahl-Modus");
        UpdateToolButtons();
        Canvas.Focus();
    }

    private void OnPenMenuButtonClick(object sender, RoutedEventArgs e)
    {
        _penPopup ??= CreatePenPopup();
        _penPopup.IsOpen = !_penPopup.IsOpen;
    }

    private Popup CreatePenPopup()
    {
        var panel = new StackPanel { Margin = new Thickness(10), Width = 250 };
        panel.Children.Add(Caption("Farbe"));
        var swatchHost = new ContentControl();
        void RefreshSwatches() => swatchHost.Content = ColorSwatches.Create(AnnotationPalette.Pen, Canvas.PenColor, color =>
        {
            Canvas.PenColor = color;
            PenSettingsChanged();
            RefreshSwatches();
        }, maxWidth: 250);
        RefreshSwatches();
        panel.Children.Add(swatchHost);

        panel.Children.Add(Caption("Strichstärke"));
        var presets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
        foreach (var width in AnnotationPalette.PenWidths)
        {
            var w = width;
            var button = new Button
            {
                Width = 52,
                Height = 34,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = string.Create(CultureInfo.CurrentCulture, $"{w:0.#} pt"),
                Content = new StackPanel
                {
                    Children =
                    {
                        new Rectangle { Width = 34, Height = Math.Max(1, w * 96 / 72 * 0.8), Fill = Brushes.Black, RadiusX = 1, RadiusY = 1 },
                        new TextBlock { Text = string.Create(CultureInfo.CurrentCulture, $"{w:0.#} pt"), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center },
                    },
                },
            };
            button.Click += (_, _) => _penWidthSlider!.Value = w;
            presets.Children.Add(button);
        }

        panel.Children.Add(presets);
        _penWidthSlider = AddPenSlider(panel, AnnotationPalette.MinPenWidth, AnnotationPalette.MaxPenWidth, Canvas.PenWidth, 0.5, v => string.Create(CultureInfo.CurrentCulture, $"{v:0.0} pt"), v =>
        {
            Canvas.PenWidth = AnnotationPalette.ClampPenWidth(v);
            PenSettingsChanged();
        });

        panel.Children.Add(Caption("Deckkraft (unter 100 % wie ein Marker)"));
        _penOpacitySlider = AddPenSlider(panel, 10, 100, Canvas.PenOpacity * 100, 5, v => string.Create(CultureInfo.CurrentCulture, $"{v:0} %"), v =>
        {
            Canvas.PenOpacity = AnnotationPalette.ClampOpacity(v / 100);
            PenSettingsChanged();
        });

        var popup = new Popup
        {
            PlacementTarget = PenSplitButton,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            Child = new Border
            {
                Background = Theme.DesignTokens.SurfaceBrush,
                BorderBrush = Theme.DesignTokens.DividerBrush,
                CornerRadius = new CornerRadius(Theme.DesignTokens.RadiusOverlay),
                BorderThickness = new Thickness(1),
                Child = panel,
            },
        };
        popup.Closed += (_, _) => SaveSettingsIfAllowed();
        return popup;
    }

    private static TextBlock Caption(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) };

    private static Slider AddPenSlider(Panel panel, double min, double max, double value, double step, Func<double, string> format, Action<double> changed)
    {
        var label = new TextBlock { Width = 50, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 4, Value = Math.Clamp(value, min, max), VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, _) =>
        {
            var v = Math.Round(slider.Value / step) * step;
            label.Text = format(v);
            changed(v);
        };
        label.Text = format(slider.Value);
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(label, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(slider);
        panel.Children.Add(row);
        return slider;
    }

    /// <summary>A pen setting changed: remember it and switch to the pen (the user wants to draw with it).</summary>
    private void PenSettingsChanged()
    {
        _settings.PenColor = Canvas.PenColor.ToHex();
        _settings.PenWidth = Canvas.PenWidth;
        _settings.PenOpacity = Canvas.PenOpacity;
        Canvas.Tools.Set(ToolMode.Pen);
        UpdateToolButtons();
    }

    /// <summary>Pen settings without the pop-up (UI test; settings are not written there).</summary>
    internal void SetPenForTest(AnnotationColor color, double width, double opacity)
    {
        Canvas.PenColor = color;
        Canvas.PenWidth = width;
        Canvas.PenOpacity = opacity;
        UpdateToolButtons();
    }

    /// <summary>Opens the pen pop-up (UI test screenshot).</summary>
    internal FrameworkElement OpenPenPopupForTest()
    {
        _penPopup ??= CreatePenPopup();
        _penPopup.IsOpen = true;
        return (FrameworkElement)_penPopup.Child;
    }

    internal void ClosePenPopupForTest()
    {
        if (_penPopup is not null)
        {
            _penPopup.IsOpen = false;
        }
    }
}
