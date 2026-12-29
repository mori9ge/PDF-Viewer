using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PdfViewer.App.Settings;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Links;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Table of contents in the sidebar (L5, decision 95). Menü → „Anzeige“ switches between „Miniaturen“ and
/// „Inhaltsverzeichnis“ (exclusive, with check marks); the choice is a setting (<see cref="AppSettings.SidebarView"/>) for
/// every document that has an outline. Without one the entry is disabled and the sidebar shows the thumbnails, while
/// the choice stays. The thumbnails are hidden meanwhile, which stops their rendering (the panel cancels its requests
/// when it becomes invisible). The outline is read once per document in the background; the tree creates the items of a
/// branch only when it is expanded. Click or Enter jumps (with position, Alt+← back), arrows move, ←/→ collapse/expand;
/// entries without a valid target are grey and do nothing.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand ShowThumbnailsCommand = new("Miniaturen", nameof(ShowThumbnailsCommand), typeof(MainWindow));
    public static readonly RoutedUICommand ShowOutlineCommand = new("Inhaltsverzeichnis", nameof(ShowOutlineCommand), typeof(MainWindow));

    /// <summary>The outline shown in the tree (null: none built).</summary>
    private DocumentOutline? _shownOutline;
    private MenuItem? _thumbnailsItem;
    private MenuItem? _outlineItem;

    private void InitializeOutline()
    {
        CommandBindings.Add(new CommandBinding(ShowThumbnailsCommand, (_, _) => SetSidebarView(SidebarView.Thumbnails)));
        CommandBindings.Add(new CommandBinding(ShowOutlineCommand, (_, _) => SetSidebarView(SidebarView.Outline), (_, e) => e.CanExecute = CurrentOutline is { HasEntries: true }));
        OutlineTree.KeyDown += OnOutlineKeyDown;
        OutlineTree.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler(OnOutlineMouseUp), handledEventsToo: true);
        SettingsService.Changed += OnSidebarViewSettingChanged;
        Closed += (_, _) => SettingsService.Changed -= OnSidebarViewSettingChanged;
    }

    /// <summary>The outline of the active document if it is loaded.</summary>
    private DocumentOutline? CurrentOutline => _session?.LoadedOutline;

    /// <summary>The sidebar shows the outline now (UI test).</summary>
    internal bool OutlineShownForTest => OutlineTree.Visibility == Visibility.Visible;

    /// <summary>The entries of the tree in order (UI test).</summary>
    internal IReadOnlyList<OutlineItem> OutlineItemsForTest => OutlineTree.ItemsSource as IReadOnlyList<OutlineItem> ?? Array.Empty<OutlineItem>();

    /// <summary>The thumbnails are hidden (UI test).</summary>
    internal bool ThumbnailsHiddenForTest => ThumbnailScroller.Visibility != Visibility.Visible;

    /// <summary>Selects a top-level entry of the tree like the keyboard does and returns its item (UI test).</summary>
    internal TreeViewItem? SelectOutlineItemForTest(int index)
    {
        OutlineTree.UpdateLayout();
        if (OutlineTree.ItemContainerGenerator.ContainerFromIndex(index) is not TreeViewItem item)
        {
            return null;
        }

        item.IsSelected = true;
        item.Focus();
        return item;
    }

    /// <summary>Expands the first top-level entry and its first child (UI test screenshots show the levels).</summary>
    internal void ExpandOutlineForTest()
    {
        OutlineTree.UpdateLayout();
        if (OutlineTree.ItemContainerGenerator.ContainerFromIndex(0) is TreeViewItem first)
        {
            first.IsExpanded = true;
            first.UpdateLayout();
            if (first.ItemContainerGenerator.ContainerFromIndex(0) is TreeViewItem child)
            {
                child.IsExpanded = true;
            }
        }
    }

    /// <summary>Menü → „Anzeige“: the two exclusive entries, check marks set when the menu opens.</summary>
    private MenuItem CreateViewMenu()
    {
        var view = new MenuItem { Header = "_Anzeige" };
        _thumbnailsItem = new MenuItem { Header = "_Miniaturen", Command = ShowThumbnailsCommand, CommandTarget = this };
        _outlineItem = new MenuItem { Header = "_Inhaltsverzeichnis", Command = ShowOutlineCommand, CommandTarget = this };
        view.Items.Add(_thumbnailsItem);
        view.Items.Add(_outlineItem);
        _commentPaneItem = new MenuItem { Header = "Alle _Kommentare", Command = CommentPaneCommand, CommandTarget = this, InputGestureText = "F8" };
        view.Items.Add(new Separator());
        view.Items.Add(_commentPaneItem);
        view.SubmenuOpened += (_, _) => UpdateViewMenuChecks();
        return view;
    }

    private void UpdateViewMenuChecks()
    {
        var outline = EffectiveSidebarView == SidebarView.Outline;
        if (_thumbnailsItem is not null && _outlineItem is not null)
        {
            _thumbnailsItem.IsChecked = !outline;
            _outlineItem.IsChecked = outline;
        }

        if (_commentPaneItem is not null)
        {
            _commentPaneItem.IsChecked = _commentPaneOpen;
        }
    }

    /// <summary>What the sidebar shows: the outline only if chosen and the document has one.</summary>
    private SidebarView EffectiveSidebarView =>
        _settings.SidebarView == SidebarView.Outline && CurrentOutline is { HasEntries: true } ? SidebarView.Outline : SidebarView.Thumbnails;

    /// <summary>Chooses the sidebar view (menu, UI test); shows the sidebar if it was hidden.</summary>
    internal void SetSidebarView(SidebarView view)
    {
        _settings.SidebarView = view;
        SettingsService.NotifyChanged();
        if (PersistSettings)
        {
            SettingsService.Save();
        }

        if (!_settings.SidebarVisible)
        {
            SetSidebarVisible(true);
        }

        RefreshSidebarView();
        if (view == SidebarView.Outline && OutlineTree.Visibility == Visibility.Visible)
        {
            OutlineTree.Focus();
        }
    }

    private void OnSidebarViewSettingChanged(object? sender, EventArgs e) => RefreshSidebarView();

    /// <summary>
    /// Shows thumbnails or outline for the active document (after a tab switch, opening, saving, a setting change). The
    /// outline is loaded in the background the first time; the view switches when it arrives.
    /// </summary>
    private void RefreshSidebarView()
    {
        var visible = _settings.SidebarVisible;
        var outline = visible && EffectiveSidebarView == SidebarView.Outline;
        ThumbnailScroller.Visibility = visible && !outline ? Visibility.Visible : Visibility.Collapsed;
        OutlineTree.Visibility = outline ? Visibility.Visible : Visibility.Collapsed;
        SidebarThumbnailsButton.IsChecked = !outline; // the switch at the top of the sidebar (M7) mirrors the menu
        SidebarOutlineButton.IsChecked = outline;
        if (outline && !ReferenceEquals(_shownOutline, CurrentOutline))
        {
            BuildOutlineTree(CurrentOutline!);
        }
        else if (!outline && OutlineTree.IsKeyboardFocusWithin)
        {
            Canvas.Focus();
        }

        UpdateViewMenuChecks();
        if (_session is { } session && session.LoadedOutline is null)
        {
            LoadOutlineAsync(session).Forget("load outline");
        }
    }

    private async Task LoadOutlineAsync(DocumentSession session)
    {
        try
        {
            var outline = await session.GetOutlineAsync();
            if (outline.Truncated)
            {
                AppLog.Warning(LogCategory.Document, $"outline {System.IO.Path.GetFileName(session.FilePath)}: {outline.Count} entries read, cut short (cycle or limit)");
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            return;
        }

        if (_session == session && session.LoadedOutline is not null)
        {
            RefreshSidebarView();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void BuildOutlineTree(DocumentOutline outline)
    {
        _shownOutline = outline;
        var pageCount = _session?.Sources.All.FirstOrDefault(s => s.Id == outline.SourceId)?.Document.PageCount ?? 0;
        OutlineTree.ItemsSource = new ReadOnlyCollection<OutlineItem>(outline.Roots.Select(e => new OutlineItem(e, outline.SourceId, pageCount)).ToList());
    }

    private void OnOutlineKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && OutlineTree.SelectedItem is OutlineItem item)
        {
            ActivateOutlineItemAsync(item).Forget("go to outline item");
            e.Handled = true;
        }
    }

    private void OnOutlineMouseUp(object sender, MouseButtonEventArgs e)
    {
        // A click on the expander arrow only expands or collapses.
        for (var d = e.OriginalSource as DependencyObject; d is not null && d != OutlineTree; d = VisualTreeHelper.GetParent(d))
        {
            if (d is ToggleButton)
            {
                return;
            }

            if (d is TreeViewItem { DataContext: OutlineItem item })
            {
                ActivateOutlineItemAsync(item).Forget("go to outline item");
                return;
            }
        }
    }

    /// <summary>Jumps to an entry; entries without a valid target do nothing (UI test calls it directly).</summary>
    internal async Task<bool> ActivateOutlineItemAsync(OutlineItem item)
    {
        if (!item.HasTarget || item.Entry.Destination is not { } destination)
        {
            SetStatus("Dieser Eintrag des Inhaltsverzeichnisses hat kein gültiges Ziel.");
            return false;
        }

        return await Canvas.GoToOutlineTargetAsync(item.SourceId, destination);
    }
}

/// <summary>One entry in the tree: title, whether it can be clicked, and its children (created when first asked for).</summary>
internal sealed class OutlineItem(OutlineEntry entry, int sourceId, int pageCount)
{
    private IReadOnlyList<OutlineItem>? _children;

    public OutlineEntry Entry { get; } = entry;

    public int SourceId { get; } = sourceId;

    public string Title => Entry.Title;

    public bool HasTarget { get; } = entry.HasTarget(pageCount);

    public string ToolTip => HasTarget
        ? $"{Entry.Title}\nSeite {Entry.Destination!.Value.PageIndex + 1}"
        : $"{Entry.Title}\nKein gültiges Ziel";

    public IReadOnlyList<OutlineItem> Children => _children ??= Entry.Children.Select(c => new OutlineItem(c, SourceId, pageCount)).ToList();
}
