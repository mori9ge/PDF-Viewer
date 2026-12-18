using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PdfViewer.App;

/// <summary>
/// Rotating pages: split button "Drehen" in the toolbar (click = selected pages, or the current page, 90° clockwise;
/// the arrow opens left, right, all pages right/left and 180°), Ctrl+R / Ctrl+Shift+R (Ctrl+L stays as before), and
/// the same entries in the sidebar's context menu. Rotation is stored in the page list only (<c>PageRef.Rotation</c>,
/// relative to the page's own /Rotate) and written as /Rotate when saving: pages stay vector and text.
/// </summary>
public partial class MainWindow
{
    /// <summary>Glyphs of the system icon font (Segoe Fluent Icons / Segoe MDL2 Assets): Rotate and ChevronDown.</summary>
    private const string RotateGlyph = "\uE7AD";

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private void InitializeRotation()
    {
        CommandBindings.Add(new CommandBinding(Rotate180Command, (_, _) => RotateTargetPages(180), (_, e) => e.CanExecute = CanEdit));
        CommandBindings.Add(new CommandBinding(RotateAllRightCommand, (_, _) => _session?.Model.RotateAll(90), (_, e) => e.CanExecute = CanEdit));
        CommandBindings.Add(new CommandBinding(RotateAllLeftCommand, (_, _) => _session?.Model.RotateAll(-90), (_, e) => e.CanExecute = CanEdit));
        InputBindings.Add(new KeyBinding(RotateLeftCommand, Key.R, ModifierKeys.Control | ModifierKeys.Shift));
        RotateMenuButton.ContextMenu = CreateRotateMenu(RotateMenuButton);
    }

    /// <summary>The rotate entries (toolbar drop-down and sidebar context menu use the same list).</summary>
    private static IEnumerable<MenuItem> CreateRotateItems(IInputElement commandTarget)
    {
        MenuItem Item(string header, ICommand command, string gesture, bool mirrored = false, string? glyph = RotateGlyph) => new()
        {
            Header = header,
            Command = command,
            CommandTarget = commandTarget,
            InputGestureText = gesture,
            Icon = glyph is null ? null : new TextBlock
            {
                Text = glyph,
                FontFamily = IconFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = mirrored ? new ScaleTransform(-1, 1) : Transform.Identity,
            },
        };

        yield return Item("Links drehen", RotateLeftCommand, "Strg+Umschalt+R", mirrored: true);
        yield return Item("Rechts drehen", RotateRightCommand, "Strg+R");
        yield return Item("Alle Seiten rechts", RotateAllRightCommand, string.Empty);
        yield return Item("Alle Seiten links", RotateAllLeftCommand, string.Empty, mirrored: true);
        yield return Item("180° drehen", Rotate180Command, string.Empty, glyph: null);
    }

    private static ContextMenu CreateRotateMenu(Button owner)
    {
        var menu = new ContextMenu { PlacementTarget = owner, Placement = PlacementMode.Bottom };
        foreach (var item in CreateRotateItems(owner))
        {
            menu.Items.Add(item);
        }

        return menu;
    }

    /// <summary>The arrow part of the split button opens the drop-down below the whole button.</summary>
    private void OnRotateMenuButtonClick(object sender, RoutedEventArgs e)
    {
        var menu = RotateMenuButton.ContextMenu;
        menu.PlacementTarget = RotateSplitButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Opens the drop-down (UI test screenshot).</summary>
    internal ContextMenu OpenRotateMenuForTest()
    {
        OnRotateMenuButtonClick(RotateMenuButton, new RoutedEventArgs());
        return RotateMenuButton.ContextMenu;
    }
}
