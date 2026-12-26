using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// The card that shows a comment beside its place (decision 184): one text field that is read and edited, no dialog and no separate
/// window, so scrolling and zooming go on. Closing it (a click beside it, "Fertig", Ctrl+Enter, saving, another tab) keeps the text,
/// Esc drops the change. State and rules are in <see cref="Viewing.PdfCanvas"/> and Core; here are the elements, the commands
/// (Ctrl+M, Ctrl+Shift+M) and the keyboard.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand CommentCommand = new("Kommentar hinzufügen", nameof(CommentCommand), typeof(MainWindow));
    public static readonly RoutedUICommand NextCommentCommand = new("Nächster Kommentar", nameof(NextCommentCommand), typeof(MainWindow));

    private const double CommentCardWidth = 300;
    private const double CommentCardHeight = 400;

    private bool _showingComment;

    private void InitializeComments()
    {
        CommandBindings.Add(new CommandBinding(CommentCommand, (_, _) => StartComment(), (_, e) => e.CanExecute = CanEdit));
        InputBindings.Add(new KeyBinding(CommentCommand, Key.M, ModifierKeys.Control));
        CommandBindings.Add(new CommandBinding(NextCommentCommand, (_, _) => NextCommentAsync().Forget("next comment"), (_, e) => e.CanExecute = _session is not null));
        InputBindings.Add(new KeyBinding(NextCommentCommand, Key.M, ModifierKeys.Control | ModifierKeys.Shift));

        CommentInput.MaxLength = CommentText.MaxLength;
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
            CommentCard.Visibility = Visibility.Collapsed;
            if (hadFocus)
            {
                Canvas.Focus();
            }

            return;
        }

        _showingComment = true;
        CommentInput.Text = open.Text;
        _showingComment = false;
        CommentInput.IsReadOnly = !open.CanEdit;
        CommentInput.IsUndoEnabled = false; // the undo of the comment shown before must not come back
        CommentInput.IsUndoEnabled = open.CanEdit;
        CommentTitle.Text = open.IsNew ? "Neuer Kommentar" : "Kommentar";
        CommentNote.Visibility = open.Annotation.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        CommentButtons.Visibility = open.CanEdit ? Visibility.Visible : Visibility.Collapsed;
        CommentDoneButton.Content = open.IsNew ? "Hinzufügen" : "Fertig";
        CommentDoneButton.ToolTip = "Strg+Enter";
        CommentDeleteButton.Content = open.IsNew ? "Abbrechen" : "Löschen";
        CommentDeleteButton.ToolTip = open.IsNew ? "Esc" : CommentPolicy.DeletesMark(open.Annotation) ? "Kommentar und Markierung löschen" : "Kommentar löschen, die Zeichnung bleibt";
        CommentCloseButton.ToolTip = open.CanEdit ? "Schließen, der Text wird übernommen (Esc verwirft Änderungen)" : "Schließen (Esc)";
        CommentCard.Visibility = Visibility.Visible;
        PlaceCommentCard();
        if (focus)
        {
            FocusCommentInput();
        }
    }

    /// <summary>The keyboard goes into the text, also right after the card appeared.</summary>
    private void FocusCommentInput()
    {
        CommentInput.CaretIndex = CommentInput.Text.Length;
        CommentInput.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (Canvas.OpenComment is not null)
            {
                CommentInput.Focus();
            }
        });
    }

    /// <summary>
    /// Beside the place, below the search popup, completely in the view. Called while the view is drawn, so it only sets positions. A
    /// comment that is only read closes when its place has been scrolled away.
    /// </summary>
    private void PlaceCommentCard()
    {
        if (Canvas.OpenComment is not { } open || Canvas.OpenCommentAnchor is not { } anchor || Canvas.ActualHeight <= 0)
        {
            return;
        }

        var top = SearchPopup.IsVisible ? SearchPopup.Margin.Top + SearchPopup.ActualHeight : 0;
        var area = new RectD(0, top, Canvas.ActualWidth, Math.Max(0, Canvas.ActualHeight - top));
        if (!anchor.IntersectsWith(new RectD(0, 0, Canvas.ActualWidth, Canvas.ActualHeight)) && !open.IsNew && !open.IsChanged && !CommentCard.IsKeyboardFocusWithin)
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
        var at = CommentGeometry.PlaceCard(anchor, new SizeD(most.Width, Math.Min(CommentCard.ActualHeight, most.Height)), area);
        System.Windows.Controls.Canvas.SetLeft(CommentCard, Math.Round(at.X));
        System.Windows.Controls.Canvas.SetTop(CommentCard, Math.Round(at.Y));
    }

    private void OnCommentTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_showingComment && Canvas.OpenComment is { } open)
        {
            open.Text = CommentInput.Text;
        }
    }

    private void OnCommentDoneClick(object sender, RoutedEventArgs e) => Canvas.CommitComment();

    private void OnCommentDeleteClick(object sender, RoutedEventArgs e)
    {
        if (Canvas.OpenComment is { IsNew: true })
        {
            Canvas.CancelComment();
        }
        else
        {
            Canvas.DeleteComment();
        }
    }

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
    }

    /// <summary>The keyboard moved to another part of the window: the comment is finished. Not for another program or the field's own menu.</summary>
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

    internal TextBox CommentInputForTest => CommentInput;

    internal Button CommentDoneButtonForTest => CommentDoneButton;

    internal Button CommentDeleteButtonForTest => CommentDeleteButton;

    internal FrameworkElement CommentCardElementForTest => CommentCard;
}
