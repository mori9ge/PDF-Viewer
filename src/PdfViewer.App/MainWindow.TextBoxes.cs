using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Text;

namespace PdfViewer.App;

/// <summary>
/// Text box tool in the toolbar (an exclusive tool mode like pen and highlighter) and its format area: font size (field
/// with arrows and list, 6..96 pt), color (black and eight colors), bold, italic, alignment. The area is visible while
/// the tool is active or a text box is selected or edited; changes apply to that box (one undo step) and become the
/// defaults for new boxes (persisted). The boxes themselves are handled by <see cref="PdfCanvas"/>.
/// </summary>
public partial class MainWindow
{
    private Popup? _textBoxColorPopup;
    private bool _updatingTextBoxFormat;

    private void InitializeTextBoxes()
    {
        Canvas.TextBoxFontSize = TextBoxAnnotation.ClampFontSize(_settings.TextBoxFontSize);
        Canvas.TextBoxColor = AnnotationColor.ParseOrDefault(_settings.TextBoxColor, AnnotationPalette.DefaultPen);
        Canvas.TextBoxFont = StandardFontMetrics.FontOf(_settings.TextBoxBold, _settings.TextBoxItalic);
        Canvas.TextBoxAlignment = (TextBoxAlignment)Math.Clamp(_settings.TextBoxAlignment, 0, 2);
        Canvas.KeepsTextBoxEditing = IsTextBoxFormatElement;
        Canvas.TextBoxFormatTargetChanged += (_, _) => UpdateTextBoxFormatPanel();
        Canvas.SelectedAnnotationChanged += (_, _) => UpdateTextBoxFormatPanel();
        Canvas.TextBoxDefaultsChanged += (_, _) => RememberTextBoxDefaults();
        Canvas.Tools.Changed += (_, _) => UpdateTextBoxFormatPanel();
        TextBoxSizeBox.ItemsSource = PdfCanvas.TextBoxFontSizes.Select(s => s.ToString("0.#", CultureInfo.CurrentCulture)).ToList();
        UpdateTextBoxFormatPanel();
    }

    private void OnTextBoxButtonClick(object sender, RoutedEventArgs e) =>
        ToggleTool(ToolMode.TextBox, "Textfeld: Rechteck aufziehen oder klicken, dann tippen (Klick daneben oder Esc bestätigt, erneut Esc beendet)");

    /// <summary>Elements that may take the keyboard without ending the text box editing.</summary>
    private bool IsTextBoxFormatElement(DependencyObject d)
    {
        for (var e = d; e is not null; e = e is Visual ? VisualTreeHelper.GetParent(e) ?? LogicalTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
        {
            if (ReferenceEquals(e, TextBoxFormatPanel) || ReferenceEquals(e, _textBoxColorPopup?.Child) || ReferenceEquals(e, _textBoxColorPopup))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Shows the format area for the tool or the selected/edited box, with that box's values.</summary>
    private void UpdateTextBoxFormatPanel()
    {
        var target = Canvas.TextBoxFormatTarget;
        var visible = Canvas.Tools.Mode == ToolMode.TextBox || target is not null;
        TextBoxButton.IsChecked = Canvas.Tools.Mode == ToolMode.TextBox;
        var visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (TextBoxFormatPanel.Visibility != visibility)
        {
            TextBoxFormatPanel.Visibility = visibility;
            UpdateToolbarOverflow(); // a contextual group appeared or vanished (O2.6)
        }

        if (!visible)
        {
            return;
        }

        _updatingTextBoxFormat = true;
        try
        {
            // The format at the caret or of the selection while editing, else of the box (or the defaults).
            var style = Canvas.CurrentTextStyle;
            var size = style.FontSize;
            var font = style.Font;
            var alignment = target?.Alignment ?? Canvas.TextBoxAlignment;
            if (!TextBoxSizeBox.IsKeyboardFocusWithin)
            {
                TextBoxSizeBox.Text = size.ToString("0.#", CultureInfo.CurrentCulture);
            }

            TextBoxColorBar.Background = new SolidColorBrush(AnnotationVisuals.ToColor(style.Color));
            TextBoxBoldButton.IsChecked = StandardFontMetrics.IsBold(font);
            TextBoxItalicButton.IsChecked = StandardFontMetrics.IsItalic(font);
            TextBoxAlignLeft.IsChecked = alignment == TextBoxAlignment.Left;
            TextBoxAlignCenter.IsChecked = alignment == TextBoxAlignment.Center;
            TextBoxAlignRight.IsChecked = alignment == TextBoxAlignment.Right;
        }
        finally
        {
            _updatingTextBoxFormat = false;
        }
    }

    private void RememberTextBoxDefaults()
    {
        _settings.TextBoxFontSize = Canvas.TextBoxFontSize;
        _settings.TextBoxColor = Canvas.TextBoxColor.ToHex();
        _settings.TextBoxBold = StandardFontMetrics.IsBold(Canvas.TextBoxFont);
        _settings.TextBoxItalic = StandardFontMetrics.IsItalic(Canvas.TextBoxFont);
        _settings.TextBoxAlignment = (int)Canvas.TextBoxAlignment;
        SaveSettingsIfAllowed();
    }

    // ---------------------------------------------------------------- size

    private void ApplyTextBoxSize(double size)
    {
        Canvas.ApplyTextBoxFormat(fontSize: size);
        UpdateTextBoxFormatPanel();
        Canvas.ResumeTextBoxEditing();
    }

    private void ApplyTextBoxSizeText()
    {
        if (double.TryParse(TextBoxSizeBox.Text.Replace("pt", string.Empty, StringComparison.OrdinalIgnoreCase).Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var size) && size > 0)
        {
            ApplyTextBoxSize(size);
        }
        else
        {
            SetStatus("Schriftgröße: bitte eine Zahl von 6 bis 96 eingeben");
            UpdateTextBoxFormatPanel();
        }
    }

    private void OnTextBoxSizeSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_updatingTextBoxFormat && TextBoxSizeBox.SelectedIndex >= 0)
        {
            ApplyTextBoxSize(PdfCanvas.TextBoxFontSizes[TextBoxSizeBox.SelectedIndex]);
        }
    }

    private void OnTextBoxSizeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyTextBoxSizeText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            UpdateTextBoxFormatPanel();
            Canvas.ResumeTextBoxEditing();
            e.Handled = true;
        }
    }

    private void OnTextBoxSizeLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_updatingTextBoxFormat && !TextBoxSizeBox.IsKeyboardFocusWithin)
        {
            ApplyTextBoxSizeText();
        }
    }

    private void OnTextBoxSizeUp(object sender, RoutedEventArgs e) => StepTextBoxSize(+1);

    private void OnTextBoxSizeDown(object sender, RoutedEventArgs e) => StepTextBoxSize(-1);

    /// <summary>Arrows: the next size of the list (sizes in between go to the neighbour in that direction).</summary>
    private void StepTextBoxSize(int direction)
    {
        var current = Canvas.CurrentTextStyle.FontSize;
        var sizes = PdfCanvas.TextBoxFontSizes;
        var next = direction > 0 ? sizes.FirstOrDefault(s => s > current + 0.01, sizes[^1]) : sizes.LastOrDefault(s => s < current - 0.01, sizes[0]);
        ApplyTextBoxSize(next);
    }

    // ---------------------------------------------------------------- color, style, alignment

    private void OnTextBoxColorButtonClick(object sender, RoutedEventArgs e)
    {
        _textBoxColorPopup ??= new Popup { PlacementTarget = TextBoxColorButton, Placement = PlacementMode.Bottom, StaysOpen = false };
        var current = Canvas.CurrentTextStyle.Color;
        _textBoxColorPopup.Child = new Border
        {
            Background = Theme.DesignTokens.SurfaceBrush,
            BorderBrush = Theme.DesignTokens.DividerBrush,
            CornerRadius = new CornerRadius(Theme.DesignTokens.RadiusOverlay),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            Child = ColorSwatches.Create(AnnotationPalette.Pen, current, color =>
            {
                _textBoxColorPopup.IsOpen = false;
                Canvas.ApplyTextBoxFormat(color: color);
                UpdateTextBoxFormatPanel();
                Canvas.ResumeTextBoxEditing();
            }, maxWidth: 250),
        };
        _textBoxColorPopup.IsOpen = true;
    }

    private void OnTextBoxStyleClick(object sender, RoutedEventArgs e)
    {
        if (_updatingTextBoxFormat)
        {
            return;
        }

        // Only the clicked attribute changes (a passage keeps its other formats).
        if (ReferenceEquals(sender, TextBoxBoldButton))
        {
            Canvas.ApplyTextBoxFormat(bold: TextBoxBoldButton.IsChecked == true);
        }
        else
        {
            Canvas.ApplyTextBoxFormat(italic: TextBoxItalicButton.IsChecked == true);
        }
        UpdateTextBoxFormatPanel();
        Canvas.ResumeTextBoxEditing();
    }

    private void OnTextBoxAlignClick(object sender, RoutedEventArgs e)
    {
        if (_updatingTextBoxFormat || sender is not FrameworkElement { Tag: string tag })
        {
            return;
        }

        Canvas.ApplyTextBoxFormat(alignment: (TextBoxAlignment)int.Parse(tag, CultureInfo.InvariantCulture));
        UpdateTextBoxFormatPanel();
        Canvas.ResumeTextBoxEditing();
    }

    /// <summary>Defaults for new boxes without the toolbar (UI test; settings are not written there).</summary>
    internal void SetTextBoxDefaultsForTest(double size, AnnotationColor color)
    {
        Canvas.TextBoxFontSize = size;
        Canvas.TextBoxColor = color;
        UpdateTextBoxFormatPanel();
    }

    /// <summary>Format area state (scripted UI test).</summary>
    internal bool TextBoxFormatVisibleForTest => TextBoxFormatPanel.Visibility == Visibility.Visible;
}
