using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// The card that shows a comment beside its place (decisions 184, 185), no dialog and no separate window, so scrolling and zooming go on.
/// It has two looks: reading (name, time, text, "…") and writing (text field with bold, italic and underlined, "Abbrechen",
/// "Kommentar speichern"). Closing it by a click beside it, saving or another tab keeps what was written, Esc drops it. State and
/// rules are in <see cref="Viewing.PdfCanvas"/> and Core; here are the elements, the commands (Ctrl+M, Ctrl+Shift+M) and the keyboard.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand CommentCommand = new("Kommentar hinzufügen", nameof(CommentCommand), typeof(MainWindow));
    public static readonly RoutedUICommand NextCommentCommand = new("Nächster Kommentar", nameof(NextCommentCommand), typeof(MainWindow));

    private const double CommentCardWidth = 340;
    private const double CommentCardHeight = 440;

    private bool _showingComment;

    private void InitializeComments()
    {
        CommandBindings.Add(new CommandBinding(CommentCommand, (_, _) => StartComment(), (_, e) => e.CanExecute = CanEdit));
        InputBindings.Add(new KeyBinding(CommentCommand, Key.M, ModifierKeys.Control));
        CommandBindings.Add(new CommandBinding(NextCommentCommand, (_, _) => NextCommentAsync().Forget("next comment"), (_, e) => e.CanExecute = _session is not null));
        InputBindings.Add(new KeyBinding(NextCommentCommand, Key.M, ModifierKeys.Control | ModifierKeys.Shift));

        Canvas.OpenCommentChanged += (_, focus) => ShowOpenComment(focus);
        Canvas.OpenCommentMoved += (_, _) => PlaceCommentCard();
        CommentCard.SizeChanged += (_, _) => PlaceCommentCard();
        SearchPopup.IsVisibleChanged += (_, _) => PlaceCommentCard();
        CommentCard.PreviewKeyDown += OnCommentCardKeyDown;
        CommentCard.LostKeyboardFocus += OnCommentCardLostFocus;
    }

    private void StartComment()
    {
        Canvas.CommentAsync().Forget("comment");
        UpdateToolButtons();
    }

    private void OnCommentButtonClick(object sender, RoutedEventArgs e)
    {
        if (CanEdit)
        {
            StartComment();
        }

        UpdateToolButtons(); // the click has toggled the button itself
    }

    private async Task NextCommentAsync()
    {
        if (!await Canvas.GoToNextCommentAsync() && Canvas.OpenComment is null)
        {
            SetStatus("Keine Kommentare gefunden");
        }
    }

    // ---------------------------------------------------------------- the card

    private void ShowOpenComment(bool focus)
    {
        if (Canvas.OpenComment is not { } open)
        {
            var hadFocus = CommentCard.IsKeyboardFocusWithin;
            CommentCard.Visibility = CommentLine.Visibility = CommentLineStart.Visibility = Visibility.Collapsed;
            if (hadFocus)
            {
                Canvas.Focus();
            }

            return;
        }

        static Visibility If(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
        var editing = open.IsEditing;
        CommentInput.IsReadOnly = !editing;
        CommentInput.IsUndoEnabled = editing;
        _showingComment = true;
        CommentInput.Comment = open.Content;
        _showingComment = false;
        CommentField.BorderThickness = new Thickness(editing ? 1 : 0);
        CommentInput.Padding = editing ? new Thickness(8, 8, 8, 4) : new Thickness(0);
        CommentInput.MinHeight = editing ? 72 : 0;
        CommentInput.Margin = editing ? default : new Thickness(-5, 0, -5, 0); // a rich text field always indents its text by this
        CommentFormatBar.Visibility = If(editing);
        CommentButtons.Visibility = If(editing);
        CommentMenuButton.Visibility = If(open.CanEdit && !editing);
        CommentTitleIcon.Visibility = If(!editing);
        CommentNote.Visibility = If(open.Annotation.IsReadOnly);
        CommentTitle.Text = !editing ? "Kommentar" : open.Annotation.HasComment ? "Kommentar bearbeiten" : "Kommentar hinzufügen";
        ShowByline(open);
        UpdateCommentFormatButtons();
        CommentCard.Visibility = Visibility.Visible;
        PlaceCommentCard();
        if (focus)
        {
            FocusCommentInput();
        }
    }

    /// <summary>Who and when: of a comment in the document as its file says, of a new one the name from the settings.</summary>
    private void ShowByline(Viewing.PdfCanvas.CommentEdit open)
    {
        var isDraft = !open.Annotation.HasComment;
        var name = open.Annotation.Author.Length > 0 ? open.Annotation.Author : isDraft ? CommentByline.NormalizeName(Settings.SettingsService.Current.CommentAuthor) : string.Empty;
        CommentInitials.Text = CommentByline.Initials(name);
        CommentNoInitials.Visibility = CommentInitials.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CommentAuthorName.Text = name.Length > 0 ? name : "Ohne Namen";
        CommentAuthorName.ToolTip = name.Length > 0 ? name : isDraft ? "Den Namen für eigene Kommentare legen Sie unter Einstellungen → Allgemein fest" : null;
        CommentTime.Text = isDraft ? "Entwurf" : open.Annotation.Modified is { } time ? CommentByline.Describe(time.ToLocalTime(), DateTimeOffset.Now) : string.Empty;
        CommentTime.Visibility = CommentTime.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The keyboard goes into the text, also right after the card appeared.</summary>
    private void FocusCommentInput()
    {
        CommentInput.CaretPosition = CommentInput.Document.ContentEnd;
        CommentInput.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (Canvas.OpenComment is not null && !CommentCard.IsKeyboardFocusWithin)
            {
                CommentInput.Focus();
            }
        });
    }

    /// <summary>
    /// Beside the place, below the search popup, completely in the view, with the line to the sign. Called while the view is drawn, so it
    /// only sets positions. A comment that is only read closes when its place has been scrolled away.
    /// </summary>
    private void PlaceCommentCard()
    {
        if (Canvas.OpenComment is not { } open || Canvas.OpenCommentPlace is not { } place || Canvas.ActualHeight <= 0)
        {
            return;
        }

        var top = SearchPopup.IsVisible ? SearchPopup.Margin.Top + SearchPopup.ActualHeight : 0;
        var view = new RectD(0, 0, Canvas.ActualWidth, Canvas.ActualHeight);
        var area = new RectD(0, top, Canvas.ActualWidth, Math.Max(0, Canvas.ActualHeight - top));
        if (!place.Mark.IntersectsWith(view) && !place.Sign.IntersectsWith(view) && !open.IsNew && !open.IsChanged && !CommentCard.IsKeyboardFocusWithin)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                if (ReferenceEquals(Canvas.OpenComment, open))
                {
                    Canvas.CancelComment();
                }
            });
            return;
        }

        var most = CommentGeometry.Fit(new SizeD(CommentCardWidth, CommentCardHeight), area);
        CommentCard.Width = most.Width;
        CommentCard.MaxHeight = most.Height;
        var size = new SizeD(most.Width, Math.Min(CommentCard.ActualHeight, most.Height));
        var at = CommentGeometry.PlaceCard(place.Mark, place.Sign, size, area);
        var card = new RectD(Math.Round(at.X), Math.Round(at.Y), size.Width, size.Height);
        System.Windows.Controls.Canvas.SetLeft(CommentCard, card.X);
        System.Windows.Controls.Canvas.SetTop(CommentCard, card.Y);
        PlaceCommentLine(size.Height > 0 && place.Mark.IntersectsWith(view) ? CommentGeometry.Connector(place.Mark, open.IsNew ? null : place.Sign, card) : null);
    }

    private void PlaceCommentLine((PointD From, PointD To)? line)
    {
        CommentLine.Visibility = CommentLineStart.Visibility = line is null ? Visibility.Collapsed : Visibility.Visible;
        if (line is { } l)
        {
            (CommentLine.X1, CommentLine.Y1, CommentLine.X2, CommentLine.Y2) = (l.From.X, l.From.Y, l.To.X, l.To.Y);
            System.Windows.Controls.Canvas.SetLeft(CommentLineStart, l.From.X - (CommentLineStart.Width / 2));
            System.Windows.Controls.Canvas.SetTop(CommentLineStart, l.From.Y - (CommentLineStart.Height / 2));
        }
    }

    // ---------------------------------------------------------------- writing

    private void OnCommentTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_showingComment && Canvas.OpenComment is { IsEditing: true } open)
        {
            open.Content = CommentInput.Comment;
            UpdateCommentFormatButtons();
        }
    }

    private void OnCommentSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (!_showingComment)
        {
            UpdateCommentFormatButtons();
        }
    }

    private void UpdateCommentFormatButtons()
    {
        if (Canvas.OpenComment is { IsEditing: true })
        {
            var style = CommentInput.SelectedStyle;
            CommentBoldButton.IsChecked = style.HasFlag(CommentStyle.Bold);
            CommentItalicButton.IsChecked = style.HasFlag(CommentStyle.Italic);
            CommentUnderlineButton.IsChecked = style.HasFlag(CommentStyle.Underline);
        }
    }

    /// <summary>The selected text, or what is typed next. The keyboard goes back into the text.</summary>
    private void OnCommentFormatClick(object sender, RoutedEventArgs e)
    {
        CommentInput.Focus();
        var command = ReferenceEquals(sender, CommentBoldButton) ? EditingCommands.ToggleBold : ReferenceEquals(sender, CommentItalicButton) ? EditingCommands.ToggleItalic : EditingCommands.ToggleUnderline;
        command.Execute(null, CommentInput);
        UpdateCommentFormatButtons(); // the click has toggled the button itself
    }

    private void OnCommentDoneClick(object sender, RoutedEventArgs e) => Canvas.CommitComment();

    private void OnCommentCancelClick(object sender, RoutedEventArgs e) => Canvas.CancelComment();

    // ---------------------------------------------------------------- reading

    private void OnCommentDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Canvas.OpenComment is { CanEdit: true, IsEditing: false })
        {
            Canvas.EditOpenComment();
            e.Handled = true;
        }
    }

    private void OnCommentMenuClick(object sender, RoutedEventArgs e) => OpenCommentMenu();

    private ContextMenu? OpenCommentMenu()
    {
        if (Canvas.OpenComment is not { CanEdit: true, IsEditing: false } open)
        {
            return null;
        }

        static MenuItem Item(string header, string gesture, string glyph, Action run)
        {
            var icon = new TextBlock { Text = glyph };
            icon.SetResourceReference(StyleProperty, "Icon");
            var item = new MenuItem { Header = header, InputGestureText = gesture, Icon = icon };
            item.Click += (_, _) => run();
            return item;
        }

        var menu = new ContextMenu { PlacementTarget = CommentMenuButton, Placement = PlacementMode.Bottom };
        menu.Items.Add(Item("Bearbeiten", "Enter", "\uE70F", Canvas.EditOpenComment));
        menu.Items.Add(Item(CommentPolicy.DeletesMark(open.Annotation) ? "Kommentar und Markierung löschen" : "Kommentar löschen, die Zeichnung bleibt", string.Empty, "\uE74D", Canvas.DeleteComment));
        menu.IsOpen = true;
        return menu;
    }

    // ---------------------------------------------------------------- keyboard

    private void OnCommentCardKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Canvas.CancelComment();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Canvas.CommitComment();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Canvas.OpenComment is { CanEdit: true, IsEditing: false } && !CommentMenuButton.IsKeyboardFocused)
        {
            Canvas.EditOpenComment();
            e.Handled = true;
        }
    }

    /// <summary>The keyboard moved to another part of the window: the comment is finished. Not for another program or the menus of the card.</summary>
    private void OnCommentCardLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is not Visual target || e.NewFocus is System.Windows.Controls.ContextMenu or MenuItem || CommentCard.IsAncestorOf(target))
        {
            return;
        }

        Canvas.CommitComment();
    }

    // ---------------------------------------------------------------- scripted UI test

    /// <summary>The card in view coordinates, or null (UI test).</summary>
    internal Rect? CommentCardForTest => CommentCard.IsVisible
        ? new Rect(System.Windows.Controls.Canvas.GetLeft(CommentCard), System.Windows.Controls.Canvas.GetTop(CommentCard), CommentCard.ActualWidth, CommentCard.ActualHeight)
        : null;

    /// <summary>The line to the card, or null (UI test).</summary>
    internal (Point From, Point To)? CommentLineForTest => CommentLine.IsVisible ? (new Point(CommentLine.X1, CommentLine.Y1), new Point(CommentLine.X2, CommentLine.Y2)) : null;

    internal CommentEditor CommentInputForTest => CommentInput;

    internal Button CommentDoneButtonForTest => CommentDoneButton;

    internal Button CommentCancelButtonForTest => CommentCancelButton;

    internal (ToggleButton Bold, ToggleButton Italic, ToggleButton Underline) CommentFormatButtonsForTest => (CommentBoldButton, CommentItalicButton, CommentUnderlineButton);

    internal (string Title, string Name, string Time, string Initials) CommentBylineForTest => (CommentTitle.Text, CommentAuthorName.Text, CommentTime.Text, CommentInitials.Text);

    internal ContextMenu? OpenCommentMenuForTest() => OpenCommentMenu();
}
