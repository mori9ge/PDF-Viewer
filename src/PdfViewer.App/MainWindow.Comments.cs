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
/// The card that shows a comment in the pane beside the pages, at the height of its place (decisions 184, 185, 188): nothing lies on the
/// page, and scrolling and zooming go on.
/// It has two looks: reading (name, time, text, answers, status, a field for a new answer, "…") and writing (text field with bold, italic and underlined, "Abbrechen",
/// "Kommentar speichern"). Closing it by a click beside it, saving or another tab keeps what was written, Esc drops it. State and
/// rules are in <see cref="Viewing.PdfCanvas"/> and Core; here are the elements, the commands (Ctrl+M, Ctrl+Shift+M) and the keyboard.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand CommentCommand = new("Kommentar hinzufügen", nameof(CommentCommand), typeof(MainWindow));
    public static readonly RoutedUICommand NextCommentCommand = new("Nächster Kommentar", nameof(NextCommentCommand), typeof(MainWindow));

    /// <summary>Room for the end of the line between the edge of the pane and the card.</summary>
    private const double CommentCardIndent = 16;

    /// <summary>The newest answers are shown; hundreds of them would stop the user interface.</summary>
    private const int MaxShownReplies = 100;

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
        CommentCard.PreviewKeyDown += OnCommentCardKeyDown;
        CommentCard.LostKeyboardFocus += OnCommentCardLostFocus;
        InitializeCommentPane();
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
            ShowCommentPaneContent();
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
        CommentInput.MaxHeight = editing ? 220 : double.PositiveInfinity; // while reading, comment and answers scroll together
        CommentInput.Margin = editing ? default : new Thickness(-5, 0, -5, 0); // a rich text field always indents its text by this
        CommentFormatBar.Visibility = If(editing);
        CommentButtons.Visibility = If(editing);
        CommentMenuButton.Visibility = If(open.CanEdit && !editing);
        CommentTitleIcon.Visibility = If(!editing);
        CommentNote.Visibility = If(open.Annotation.IsReadOnly && !editing);
        CommentTitle.Text = !editing ? "Kommentar" : open.ReplyId is not null ? "Antwort bearbeiten" : open.Annotation.CommentContent.Text.Length > 0 ? "Kommentar bearbeiten" : "Kommentar hinzufügen";
        CommentDoneButton.Content = open.ReplyId is not null ? "Antwort speichern" : "Kommentar speichern";
        ShowByline(open);
        ShowThread(open);
        UpdateCommentFormatButtons();
        CommentCard.Visibility = Visibility.Visible;
        ShowCommentPaneContent();
        SetCommentPane(true);
        PlaceCommentCard();
        if (focus)
        {
            FocusCommentInput();
        }
    }

    /// <summary>Who and when: of a comment in the document as its file says, of a new one the name from the settings.</summary>
    private void ShowByline(Viewing.PdfCanvas.CommentEdit open)
    {
        var reply = open.ReplyId is { } id ? open.Annotation.Thread.Find(id) : null;
        var isDraft = reply is null && string.IsNullOrWhiteSpace(open.Annotation.Comment) && open.IsEditing;
        var author = reply?.Author ?? open.Annotation.Author;
        var name = author.Length > 0 ? author : isDraft ? CommentByline.NormalizeName(Settings.SettingsService.Current.CommentAuthor) : string.Empty;
        CommentInitials.Text = CommentByline.Initials(name);
        CommentNoInitials.Visibility = CommentInitials.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CommentAuthorName.Text = name.Length > 0 ? name : NoName;
        CommentAuthorName.ToolTip = name.Length > 0 ? name : isDraft ? "Den Namen für eigene Kommentare legen Sie unter Einstellungen → Allgemein fest" : null;
        CommentTime.Text = isDraft ? "Entwurf" : TimeText(reply is null ? open.Annotation.Modified : reply.Modified);
        CommentTime.Visibility = CommentTime.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private const string NoName = "Ohne Namen";

    private static string TimeText(DateTimeOffset? time) => time is { } t ? CommentByline.Describe(t.ToLocalTime(), DateTimeOffset.Now) : string.Empty;

    // ---------------------------------------------------------------- answers and status (decision 187)

    private void ShowThread(Viewing.PdfCanvas.CommentEdit open)
    {
        var reading = !open.IsEditing;
        var canAnswer = reading && Canvas.CanAnswerComment;
        var (thread, status) = (open.Annotation.Thread, open.Annotation.Thread.Status);
        CommentStatus.Visibility = reading ? Visibility.Visible : Visibility.Collapsed;
        CommentStatusText.Text = status.IsResolved ? "Gelöst" : "Offen";
        CommentStatus.ToolTip = status.Modified is null && status.Author.Length == 0 ? null
            : string.Join(", ", new[] { status.IsResolved ? "Als gelöst markiert" : "Wieder geöffnet", status.Author, TimeText(status.Modified) }.Where(s => s.Length > 0));
        if (CommentReplies.IsKeyboardFocusWithin)
        {
            CommentInput.Focus(); // its elements are replaced; the keyboard must not leave the card, that would close it
        }

        CommentReplies.Children.Clear();
        if (reading)
        {
            var hidden = Math.Max(0, thread.Replies.Length - MaxShownReplies);
            if (hidden > 0)
            {
                CommentReplies.Children.Add(Caption(hidden == 1 ? "1 ältere Antwort wird nicht angezeigt" : $"{hidden} ältere Antworten werden nicht angezeigt", new Thickness(16, 0, 16, 8)));
            }

            foreach (var reply in thread.Replies.Skip(hidden))
            {
                CommentReplies.Children.Add(ReplyElement(reply, canAnswer));
            }
        }

        CommentResolveButton.Visibility = CommentReplyBar.Visibility = canAnswer ? Visibility.Visible : Visibility.Collapsed;
        CommentResolveIcon.Text = status.IsResolved ? "\uE7A7" : "\uE73E";
        CommentResolveText.Text = status.IsResolved ? "Wieder öffnen" : "Als gelöst markieren";
        _showingComment = true;
        if (!CommentReplyInput.Comment.Equals(open.Draft))
        {
            CommentReplyInput.Comment = open.Draft;
        }

        _showingComment = false;
        UpdateReplyField();
    }

    private static TextBlock Caption(string text, Thickness margin)
    {
        var caption = new TextBlock { Text = text, Margin = margin, TextWrapping = TextWrapping.Wrap };
        caption.SetResourceReference(StyleProperty, "CaptionText");
        return caption;
    }

    /// <summary>One answer: indented, with the round picture, name, time, text and "…".</summary>
    private Border ReplyElement(CommentReply reply, bool canChange)
    {
        var initials = CommentByline.Initials(reply.Author);
        var letters = new TextBlock { Text = initials.Length > 0 ? initials : "\uE77B", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
        letters.SetResourceReference(TextBlock.FontSizeProperty, Theme.ThemeKeys.FontSizeCaption);
        letters.SetResourceReference(TextBlock.ForegroundProperty, Theme.ThemeKeys.TextPrimary);
        if (initials.Length == 0)
        {
            letters.SetResourceReference(TextBlock.FontFamilyProperty, Theme.ThemeKeys.IconFont);
        }

        var picture = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top, Child = letters };
        picture.SetResourceReference(Border.BackgroundProperty, Theme.ThemeKeys.AccentSubtle);
        var name = new TextBlock { Text = reply.Author.Length > 0 ? reply.Author : NoName, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        name.ToolTip = reply.Author.Length > 0 ? reply.Author : null;
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heading.Children.Add(name);
        if (reply.Modified is not null)
        {
            heading.Children.Add(Caption(TimeText(reply.Modified), default));
        }

        var top = new DockPanel();
        DockPanel.SetDock(picture, Dock.Left);
        top.Children.Add(picture);
        if (canChange && !reply.IsReadOnly)
        {
            var dots = new TextBlock { Text = "\uE712" };
            dots.SetResourceReference(StyleProperty, "Icon");
            var menu = new Button { Content = dots, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Antwort bearbeiten, löschen" };
            menu.SetResourceReference(StyleProperty, "ToolButton");
            System.Windows.Automation.AutomationProperties.SetName(menu, "Aktionen zur Antwort");
            menu.Click += (_, _) => OpenReplyMenu(reply.Id, menu);
            DockPanel.SetDock(menu, Dock.Right);
            top.Children.Add(menu);
        }

        top.Children.Add(heading);
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (piece, style) in reply.Content.Pieces())
        {
            text.Inlines.Add(CommentEditor.Format(new Run(piece), style));
        }

        var content = new StackPanel();
        content.Children.Add(top);
        content.Children.Add(text);
        var element = new Border { Child = content, Margin = new Thickness(32, 0, 16, 8), Padding = new Thickness(12, 10, 8, 10), BorderThickness = new Thickness(2, 0, 0, 0) };
        element.SetResourceReference(Border.BackgroundProperty, Theme.ThemeKeys.Layer);
        element.SetResourceReference(Border.BorderBrushProperty, Theme.ThemeKeys.ControlStroke);
        return element;
    }

    private ContextMenu? OpenReplyMenu(long id, UIElement? target)
    {
        if (!Canvas.CanAnswerComment || Canvas.OpenComment is not { IsEditing: false } open || open.Annotation.Thread.Find(id) is not { IsReadOnly: false })
        {
            return null;
        }

        var answers = open.Annotation.Thread.WithAnswers(id).Count;
        var menu = new ContextMenu { PlacementTarget = target ?? CommentReplies, Placement = PlacementMode.Bottom };
        menu.Items.Add(CommentMenuItem("Bearbeiten", string.Empty, "\uE70F", () => Canvas.EditReply(id)));
        if (answers > 0)
        {
            menu.Items.Add(CommentMenuItem(answers == 1 ? "Antwort löschen" : $"Antwort und {answers - 1} Antworten darauf löschen", string.Empty, "\uE74D", () => Canvas.DeleteReply(id)));
        }

        menu.IsOpen = true;
        return menu;
    }

    private void OnCommentReplyChanged(object sender, TextChangedEventArgs e)
    {
        if (!_showingComment && Canvas.OpenComment is { IsEditing: false } open)
        {
            open.Draft = CommentReplyInput.Comment;
            UpdateReplyField();
        }
    }

    private void UpdateReplyField()
    {
        CommentReplyHint.Visibility = CommentReplyInput.Comment.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        CommentSendButton.IsEnabled = Canvas.OpenComment is { HasDraft: true };
    }

    private void OnCommentSendClick(object sender, RoutedEventArgs e) => SendCommentReply();

    private void SendCommentReply()
    {
        CommentReplyInput.Focus(); // before the button is disabled: the keyboard must not leave the card
        if (Canvas.SendReply())
        {
            CommentBody.ScrollToEnd();
        }
    }

    private void OnCommentResolveClick(object sender, RoutedEventArgs e) => Canvas.ToggleResolved();

    /// <summary>While reading, the text field takes no part in scrolling: comment and answers move together.</summary>
    private void OnCommentBodyWheel(object sender, MouseWheelEventArgs e)
    {
        if (Canvas.OpenComment is { IsEditing: false })
        {
            CommentBody.ScrollToVerticalOffset(CommentBody.VerticalOffset - (e.Delta / 2.0));
            e.Handled = true;
        }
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
    /// In the pane at the height of the sign, completely visible, with the line to the sign. Called while the view is drawn, so it only
    /// sets positions. A comment that is only read closes when its place has been scrolled away; the list of all comments comes back.
    /// </summary>
    private void PlaceCommentCard()
    {
        if (Canvas.OpenComment is not { } open || Canvas.OpenCommentPlace is not { } place || Canvas.ActualHeight <= 0 || !_commentPaneOpen)
        {
            return;
        }

        var view = new RectD(0, 0, Canvas.ActualWidth, Canvas.ActualHeight);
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

        if (CommentCardHost.ActualHeight <= 0)
        {
            return; // the pane is just opening; its size calls again
        }

        CommentCard.Width = Math.Max(0, CommentCardHost.ActualWidth - CommentCardIndent - CommentGeometry.Gap);
        CommentCard.MaxHeight = Math.Max(0, CommentCardHost.ActualHeight - (2 * CommentGeometry.Gap));
        var host = CommentCardHost.TranslatePoint(default, CommentLayer);
        var height = Math.Min(CommentCard.ActualHeight, CommentCard.MaxHeight);
        var top = Math.Round(CommentGeometry.PlaceCard(place.Sign.Center.Y - host.Y, height, CommentCardHost.ActualHeight));
        System.Windows.Controls.Canvas.SetLeft(CommentCard, CommentCardIndent);
        System.Windows.Controls.Canvas.SetTop(CommentCard, top);
        var card = new RectD(host.X + CommentCardIndent, host.Y + top, CommentCard.Width, height);
        PlaceCommentLine(height > 0 && place.Mark.IntersectsWith(view) ? CommentGeometry.Connector(place.Mark, open.IsNew ? null : place.Sign, view.Right, card) : null);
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

    private void OnCommentDoneClick(object sender, RoutedEventArgs e) => Canvas.FinishEditing();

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

    private static MenuItem CommentMenuItem(string header, string gesture, string glyph, Action run)
    {
        var icon = new TextBlock { Text = glyph };
        icon.SetResourceReference(StyleProperty, "Icon");
        var item = new MenuItem { Header = header, InputGestureText = gesture, Icon = icon };
        item.Click += (_, _) => run();
        return item;
    }

    private ContextMenu? OpenCommentMenu()
    {
        if (Canvas.OpenComment is not { CanEdit: true, IsEditing: false } open)
        {
            return null;
        }

        var menu = new ContextMenu { PlacementTarget = CommentMenuButton, Placement = PlacementMode.Bottom };
        menu.Items.Add(CommentMenuItem("Bearbeiten", "Enter", "\uE70F", Canvas.EditOpenComment));
        var answers = open.Annotation.Thread.Replies.IsEmpty ? string.Empty : " mit allen Antworten";
        menu.Items.Add(CommentMenuItem(CommentPolicy.DeletesMark(open.Annotation) ? $"Kommentar und Markierung{answers} löschen" : $"Kommentar{answers} löschen, die Zeichnung bleibt", string.Empty, "\uE74D", Canvas.DeleteComment));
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
            if (CommentReplyInput.IsKeyboardFocusWithin)
            {
                SendCommentReply();
            }
            else
            {
                Canvas.FinishEditing();
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Canvas.OpenComment is { CanEdit: true, IsEditing: false } && CommentInput.IsKeyboardFocusWithin)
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

    /// <summary>The card in view coordinates (right of the view, in the pane), or null (UI test).</summary>
    internal Rect? CommentCardForTest => CommentCard.IsVisible ? new Rect(CommentCard.TranslatePoint(default, Canvas), CommentCard.RenderSize) : null;

    /// <summary>The line to the card, or null (UI test).</summary>
    internal (Point From, Point To)? CommentLineForTest => CommentLine.IsVisible ? (new Point(CommentLine.X1, CommentLine.Y1), new Point(CommentLine.X2, CommentLine.Y2)) : null;

    internal CommentEditor CommentInputForTest => CommentInput;

    internal Button CommentDoneButtonForTest => CommentDoneButton;

    internal Button CommentCancelButtonForTest => CommentCancelButton;

    internal (ToggleButton Bold, ToggleButton Italic, ToggleButton Underline) CommentFormatButtonsForTest => (CommentBoldButton, CommentItalicButton, CommentUnderlineButton);

    internal (string Title, string Name, string Time, string Initials) CommentBylineForTest => (CommentTitle.Text, CommentAuthorName.Text, CommentTime.Text, CommentInitials.Text);

    internal CommentEditor CommentReplyInputForTest => CommentReplyInput;

    internal Button CommentSendButtonForTest => CommentSendButton;

    internal Button CommentResolveButtonForTest => CommentResolveButton;

    internal (string Status, string Button, int Replies) CommentThreadForTest => (CommentStatusText.Text, CommentResolveText.Text, CommentReplies.Children.Count);

    internal ContextMenu? OpenReplyMenuForTest(long id) => OpenReplyMenu(id, null);

    internal ContextMenu? OpenCommentMenuForTest() => OpenCommentMenu();
}
