using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Sandbox;

namespace PdfViewer.App;

/// <summary>
/// The pane at the right of the pages (decision 188): the open comment (MainWindow.Comments), else the list of all comments of the
/// document. It opens with a comment or by F8, the toolbar or the menu, and stays until it is closed, so the page does not move with
/// every comment that is opened and closed. Pages that were never shown are read in the background while the list is visible.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand CommentPaneCommand = new("Alle Kommentare", nameof(CommentPaneCommand), typeof(MainWindow));

    private const double CommentPaneWidth = 356;
    private const double MinCommentPaneWidth = 328;

    /// <summary>The list is brought up to date this often while pages are read.</summary>
    private static readonly TimeSpan CommentListInterval = TimeSpan.FromMilliseconds(300);

    private bool _commentPaneOpen;
    private bool _commentListQueued;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DocumentSession, ZoomForPane> _zoomForPane = new();
    private (DocumentSession Session, CancellationTokenSource Stop)? _commentReading;
    private bool _commentPagesFailed;
    private MenuItem? _commentPaneItem;

    /// <summary>What a document was zoomed to because of the pane, and from where.</summary>
    private sealed record ZoomForPane(double Before, double Adjusted);

    /// <summary>One line of the list. Never logged: it holds what users wrote.</summary>
    internal sealed class CommentListItem(CommentListEntry entry, DateTimeOffset now)
    {
        public CommentListEntry Entry { get; } = entry;

        public string Place { get; } = $"Seite {entry.Page + 1}";

        public string Name { get; } = entry.Comment.Author.Length > 0 ? entry.Comment.Author : NoName;

        public string Text { get; } = string.IsNullOrWhiteSpace(entry.Comment.Comment) ? "(ohne Text)" : entry.Comment.Comment.Length > 400 ? entry.Comment.Comment[..400] : entry.Comment.Comment;

        public string Info { get; } = string.Join(" · ", new[]
        {
            entry.Comment.Thread.Status.IsResolved ? "Gelöst" : "Offen",
            entry.Comment.Modified is { } time ? CommentByline.Describe(time.ToLocalTime(), now) : string.Empty,
            entry.Comment.Thread.Replies.Length switch { 0 => string.Empty, 1 => "1 Antwort", var n => $"{n} Antworten" },
        }.Where(s => s.Length > 0));

        public string AccessibleName => $"{Place}, {Name}: {Text}. {Info}";

        public override string ToString() => nameof(CommentListItem);
    }

    private void InitializeCommentPane()
    {
        CommandBindings.Add(new CommandBinding(CommentPaneCommand, (_, _) => ToggleCommentPane(), (_, e) => e.CanExecute = _session is not null || _commentPaneOpen));
        InputBindings.Add(new KeyBinding(CommentPaneCommand, Key.F8, ModifierKeys.None));
        ContentGrid.SizeChanged += (_, _) => FitCommentPane();
        CommentPaneBody.SizeChanged += (_, _) => PlaceCommentCard();
        CommentListBox.KeyDown += OnCommentListKeyDown;
        CommentListBox.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnCommentListMouseUp), handledEventsToo: true);
        Closed += (_, _) => StopReadingComments();
        ShowCommentPaneContent();
    }

    // ---------------------------------------------------------------- open, close

    private void ToggleCommentPane()
    {
        SetCommentPane(!_commentPaneOpen);
        if (_commentPaneOpen)
        {
            FocusCommentList();
        }
    }

    private void OnCommentPaneButtonClick(object sender, RoutedEventArgs e)
    {
        ToggleCommentPane();
        UpdateToolButtons(); // the click has toggled the button itself
    }

    private void OnCommentPaneCloseClick(object sender, RoutedEventArgs e) => SetCommentPane(false);

    private void OnCommentPaneBackClick(object sender, RoutedEventArgs e)
    {
        Canvas.CommitComment();
        FocusCommentList();
    }

    /// <summary>Opens or closes the pane.</summary>
    internal void SetCommentPane(bool open)
    {
        if (open == _commentPaneOpen)
        {
            return;
        }

        if (!open)
        {
            Canvas.CommitComment(); // what is being written is kept
        }

        var hadFocus = CommentPane.IsKeyboardFocusWithin;
        _commentPaneOpen = open;
        CommentPane.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        FitCommentPane();
        AdjustZoomToPane();
        if (hadFocus && !open)
        {
            Canvas.Focus();
        }

        UpdateToolButtons();
        ShowCommentPaneContent();
        if (open)
        {
            Canvas.KeepOpenCommentVisible();
        }
    }

    /// <summary>
    /// Pages that were seen as a whole stay so: they become smaller while the pane is open and get their zoom back afterwards, unless the
    /// user has chosen another one meanwhile. Also for a document that is opened or shown again beside the open pane.
    /// </summary>
    /// <param name="previous">The document shown before: one that is opened takes over its zoom, and with it what it was before the pane.</param>
    private void AdjustZoomToPane(DocumentSession? previous = null)
    {
        if (_session is not { } session)
        {
            return;
        }

        var known = _zoomForPane.TryGetValue(session, out var changed);
        if (!known && _commentPaneOpen && previous is not null && !session.View.IsSet && _zoomForPane.TryGetValue(previous, out var taken) && Math.Abs(Canvas.Zoom - taken.Adjusted) < 1e-6)
        {
            _zoomForPane.Add(session, taken);
            return;
        }

        if (_commentPaneOpen && !known)
        {
            ContentGrid.UpdateLayout(); // the width beside the pane, with the scroll bar of this document
            if (Canvas.ZoomBesidePane(CommentPaneColumn.Width.Value) is not { } fits || fits >= Canvas.Zoom)
            {
                return;
            }

            _zoomForPane.Add(session, new ZoomForPane(Canvas.Zoom, fits));
            Canvas.SetZoom(fits);
        }
        else if (!_commentPaneOpen && known)
        {
            _zoomForPane.Remove(session);
            if (Math.Abs(Canvas.Zoom - changed!.Adjusted) < 1e-6)
            {
                Canvas.SetZoom(changed.Before);
            }
        }
    }

    /// <summary>Two fifths of a narrow window, but never so little that the buttons of the card do not fit.</summary>
    private double PaneWidth()
    {
        var available = DocumentArea.ActualWidth + CommentPaneColumn.ActualWidth;
        return Math.Round(Math.Clamp(available * 0.4, MinCommentPaneWidth, CommentPaneWidth));
    }

    private void FitCommentPane()
    {
        var width = _commentPaneOpen ? PaneWidth() : 0;
        if (Math.Abs(CommentPaneColumn.Width.Value - width) >= 1)
        {
            CommentPaneColumn.Width = new GridLength(width);
        }
    }

    // ---------------------------------------------------------------- the list

    /// <summary>The open comment or the list; another document, a comment opened or closed.</summary>
    private void ShowCommentPaneContent()
    {
        var card = Canvas.OpenComment is not null;
        CommentListPanel.Visibility = CommentPaneTitle.Visibility = card ? Visibility.Collapsed : Visibility.Visible;
        CommentCardHost.Visibility = CommentPaneBack.Visibility = card ? Visibility.Visible : Visibility.Collapsed;
        QueueCommentList();
    }

    /// <summary>Several changes in a row (undo, pages being read) fill the list once.</summary>
    private void QueueCommentList()
    {
        if (!_commentPaneOpen)
        {
            StopReadingComments();
            return;
        }

        if (!_commentListQueued)
        {
            _commentListQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                _commentListQueued = false;
                RefreshCommentList();
            });
        }
    }

    private void RefreshCommentList()
    {
        if (!_commentPaneOpen)
        {
            return;
        }

        var session = _session;
        var list = session is null ? CommentList.Empty : CommentList.Build(session.Model.Pages, key => session.Model.GetManagedAnnotations(session.Model.Annotations, key));
        var shown = CommentListBox.ItemsSource as IReadOnlyList<CommentListItem> ?? Array.Empty<CommentListItem>();
        if (!shown.Select(i => i.Entry).SequenceEqual(list.Entries))
        {
            var selected = (CommentListBox.SelectedItem as CommentListItem)?.Entry;
            var scroller = FindScroller(CommentListBox);
            var offset = scroller?.VerticalOffset ?? 0;
            var now = DateTimeOffset.Now;
            var items = list.Entries.Select(e => new CommentListItem(e, now)).ToList();
            CommentListBox.ItemsSource = items;
            CommentListBox.SelectedItem = selected is null ? null : items.Find(i => i.Entry.Page == selected.Page && i.Entry.Comment.Id == selected.Comment.Id);
            scroller?.ScrollToVerticalOffset(offset);
        }

        var pages = session?.Model.Pages.Count ?? 0;
        CommentPaneTitle.Text = list.Entries.Count == 0 ? "Kommentare" : $"Kommentare ({list.Entries.Count})";
        CommentListInfo.Text = session is null ? "Kein Dokument geöffnet"
            : list.Unread.Count > 0 ? _commentPagesFailed ? "Nicht alle Seiten konnten gelesen werden." : $"Weitere Seiten werden gelesen … {100 * Math.Max(0, pages - list.Unread.Count) / Math.Max(1, pages)} %"
            : list.Entries.Count == 0 ? "Dieses Dokument hat keine Kommentare. Text markieren und Strg+M drücken, um einen zu schreiben."
            : string.Empty;
        CommentListInfo.Visibility = CommentListInfo.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (session is null || list.Unread.Count == 0)
        {
            StopReadingComments();
        }
        else if (!ReferenceEquals(_commentReading?.Session, session))
        {
            StopReadingComments();
            _commentReading = (session, new CancellationTokenSource());
            _commentPagesFailed = false;
            ReadCommentsAsync(session, _commentReading.Value.Stop.Token).Forget("read comments of all pages");
        }
    }

    /// <summary>One page after the other until every page was read once; ends with the pane, the tab or the document.</summary>
    private async Task ReadCommentsAsync(DocumentSession session, CancellationToken stop)
    {
        try
        {
            var last = Environment.TickCount64;
            while (CommentList.Build(session.Model.Pages, key => session.Model.GetManagedAnnotations(session.Model.Annotations, key)) is { Unread: { Count: > 0 } unread })
            {
                foreach (var page in unread)
                {
                    await session.ReadAnnotationsAsync(page, stop);
                    stop.ThrowIfCancellationRequested();
                    if (session.Sources.TryGetImported(page) is null)
                    {
                        throw new DocumentUnavailableException(WorkerFailure.InvalidResponse); // never the same page again and again
                    }

                    if (Environment.TickCount64 - last >= CommentListInterval.TotalMilliseconds)
                    {
                        last = Environment.TickCount64;
                        QueueCommentList();
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is DocumentUnavailableException or ObjectDisposedException or InvalidOperationException)
        {
            _commentPagesFailed = true; // said in the list; opened again it tries again
        }

        QueueCommentList();
    }

    private void StopReadingComments()
    {
        _commentReading?.Stop.Cancel();
        _commentReading = null;
    }

    private static ScrollViewer? FindScroller(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as ScrollViewer ?? FindScroller(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void FocusCommentList()
    {
        if (CommentListBox.Items.Count == 0)
        {
            CommentPaneClose.Focus();
            return;
        }

        CommentListBox.UpdateLayout();
        var index = Math.Max(0, CommentListBox.SelectedIndex);
        CommentListBox.ScrollIntoView(CommentListBox.Items[index]);
        CommentListBox.UpdateLayout();
        (CommentListBox.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem ?? (UIElement)CommentListBox).Focus();
    }

    /// <summary>Click and Enter jump to the comment and open it; the arrow keys only move in the list.</summary>
    private void OnCommentListMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(CommentListBox, source) is ListBoxItem { Content: CommentListItem item })
        {
            Canvas.OpenListedComment(item.Entry);
        }
    }

    private void OnCommentListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && CommentListBox.SelectedItem is CommentListItem item)
        {
            Canvas.OpenListedComment(item.Entry);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Canvas.Focus();
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- scripted UI test

    internal bool CommentPaneOpenForTest => _commentPaneOpen;

    internal FrameworkElement CommentPaneForTest => CommentPane;

    internal IReadOnlyList<CommentListItem> CommentListForTest => CommentListBox.ItemsSource as IReadOnlyList<CommentListItem> ?? Array.Empty<CommentListItem>();

    internal bool CommentListVisibleForTest => CommentListBox.IsVisible;

    internal string CommentListInfoForTest => CommentListInfo.Text;

    internal bool ReadingCommentsForTest => _commentReading is not null && !_commentPagesFailed || _commentListQueued;

    internal Button CommentPaneBackForTest => CommentPaneBack;

    internal void OpenListedCommentForTest(int index) => Canvas.OpenListedComment(CommentListForTest[index].Entry);
}
