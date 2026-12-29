using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Annotations;
using PdfViewer.App.Settings;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Annotation tools in the toolbar: highlighter (split button with colors, Ctrl+H), tool mode state shown on the
/// toggle buttons, Esc back to the select mode, last colors persisted in the settings. The tools themselves live in
/// <see cref="PdfCanvas"/> (and the logic in Core).
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand HighlightSelectionCommand = new("Auswahl markieren", nameof(HighlightSelectionCommand), typeof(MainWindow));

    private ContextMenu? _highlighterMenu;

    private void InitializeAnnotations()
    {
        CommandBindings.Add(new CommandBinding(
            HighlightSelectionCommand,
            (_, _) => HighlightSelectionAsync(Canvas.HighlightColor).Forget("highlight selection"),
            (_, e) => e.CanExecute = CanEdit && !Canvas.Selection.IsEmpty));
        InputBindings.Add(new KeyBinding(HighlightSelectionCommand, Key.H, ModifierKeys.Control));

        Canvas.HighlightColor = AnnotationColor.ParseOrDefault(_settings.HighlightColor, AnnotationPalette.DefaultHighlight);
        Canvas.HighlightColorChosen += (_, color) => RememberHighlightColor(color);
        Canvas.Tools.Changed += (_, _) => UpdateToolButtons();
        Canvas.Selection.Changed += (_, _) => CommandManager.InvalidateRequerySuggested();
        PreviewKeyDown += OnAnnotationPreviewKeyDown;
        InitializePen();
        InitializeComments();
        UpdateToolButtons();
    }

    private async Task HighlightSelectionAsync(AnnotationColor color)
    {
        var count = await Canvas.HighlightSelectionAsync(color);
        if (count == 0 && Canvas.Selection.IsEmpty)
        {
            SetStatus("Zum Markieren zuerst Text auswählen");
        }
    }

    /// <summary>
    /// Main part of the highlighter button: with a text selection it marks it in the current color (the mode does not
    /// change); without one it switches the highlighter mode on or off.
    /// </summary>
    private void OnHighlighterButtonClick(object sender, RoutedEventArgs e)
    {
        if (!Canvas.Selection.IsEmpty && Canvas.Tools.Mode != ToolMode.Highlighter)
        {
            HighlightSelectionAsync(Canvas.HighlightColor).Forget("highlight selection");
        }
        else
        {
            Canvas.Tools.Toggle(ToolMode.Highlighter);
            SetStatus(Canvas.Tools.Mode == ToolMode.Highlighter
                ? "Textmarker-Modus: Text auswählen markiert ihn sofort (Esc beendet)"
                : "Auswahl-Modus");
        }

        UpdateToolButtons();
        Canvas.Focus();
    }

    /// <summary>Arrow of the highlighter: color swatches; a pick also marks an existing selection.</summary>
    private void OnHighlighterMenuButtonClick(object sender, RoutedEventArgs e)
    {
        var menu = _highlighterMenu = new ContextMenu { PlacementTarget = HighlighterSplitButton, Placement = PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = "Textmarkerfarbe", IsEnabled = false });
        menu.Items.Add(ColorSwatches.Create(AnnotationPalette.Highlight, Canvas.HighlightColor, color =>
        {
            menu.IsOpen = false;
            RememberHighlightColor(color);
            if (!Canvas.Selection.IsEmpty)
            {
                HighlightSelectionAsync(color).Forget("highlight selection");
            }
        }));
        menu.IsOpen = true;
    }

    private void RememberHighlightColor(AnnotationColor color)
    {
        Canvas.HighlightColor = color;
        _settings.HighlightColor = color.ToHex();
        SaveSettingsIfAllowed();
        UpdateToolButtons();
    }

    /// <summary>Esc anywhere (except in text boxes) leaves a tool mode.</summary>
    private void OnAnnotationPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Canvas.Tools.Mode != ToolMode.Select && Keyboard.FocusedElement is not TextBox)
        {
            Canvas.Tools.Escape();
            SetStatus("Auswahl-Modus");
            e.Handled = true;
        }
    }

    /// <summary>Toggle states and color indicators of the tool buttons follow the canvas.</summary>
    private void UpdateToolButtons()
    {
        var mode = Canvas.Tools.Mode;
        HighlighterButton.IsChecked = mode == ToolMode.Highlighter;
        HighlighterColorBar.Background = new SolidColorBrush(AnnotationVisuals.ToColor(Canvas.HighlightColor));
        CommentButton.IsChecked = mode == ToolMode.Comment;
        CommentPaneButton.IsChecked = _commentPaneOpen;
        UpdatePenButtons(mode);
    }

    private void SaveSettingsIfAllowed()
    {
        if (PersistSettings)
        {
            SettingsService.Save();
        }
    }

    /// <summary>Highlighter color as if picked in the drop-down (UI test; settings are not written there).</summary>
    internal void SetHighlightColorForTest(AnnotationColor color) => RememberHighlightColor(color);

    /// <summary>Opens the highlighter color drop-down (UI test screenshot).</summary>
    internal ContextMenu OpenHighlighterMenuForTest()
    {
        OnHighlighterMenuButtonClick(HighlighterMenuButton, new RoutedEventArgs());
        return _highlighterMenu!;
    }

    partial void InitializePen();

    partial void UpdatePenButtons(ToolMode mode);
}
