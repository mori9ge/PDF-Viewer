using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Search;

namespace PdfViewer.App;

/// <summary>
/// Search popup (phase J2, decision 67): the search button at the far right of the toolbar and Ctrl+F open an overlay
/// at the top right of the content with the search field, the counter ("3 / 27"), previous/next, "Groß-/Kleinschreibung
/// beachten" and a close button. The logic is the window's <see cref="SearchController"/> (Core): search while typing
/// with debounce and cancellation, the query per window, the hits per active document. Esc closes the popup before
/// any other Esc action, wherever the focus is. While the active document's search index is still being built in the
/// background, the status bar shows it inconspicuously at the right ("Index wird erstellt 37 %", decision 75).
/// </summary>
public partial class MainWindow
{
    private static readonly Brush NoMatchBackground = Theme.DesignTokens.CriticalBackgroundBrush;
    private static readonly Brush NoMatchBorder = Theme.DesignTokens.CriticalBrush;

    private SearchController _search = null!;
    private bool _syncingSearchInput;
    private DocumentSession? _indexedSession;
    private int _indexStatusQueued;

    /// <summary>The search popup's logic (UI test).</summary>
    internal SearchController SearchForTest => _search;

    private void InitializeSearch()
    {
        // Results and the debounce come back at background priority: below input and rendering, so a running search
        // never delays scrolling or drawing.
        _search = new SearchController(TimeProvider.System, action => Dispatcher.BeginInvoke(DispatcherPriority.Background, action));
        _search.Changed += (_, _) => UpdateSearchPopup();
        Canvas.SearchInvalidated += (_, _) => _search.SearchNow();
        PreviewKeyDown += OnSearchPreviewKeyDown;
        SearchPopup.PreviewKeyDown += OnSearchPopupAltKey;
        ContentGrid.SizeChanged += (_, _) => PlaceSearchPopup();
        Scroller.ScrollChanged += (_, e) =>
        {
            if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0 || e.ViewportWidthChange != 0)
            {
                PlaceSearchPopup(); // the vertical scroll bar may have appeared or disappeared
            }
        };
        Closed += (_, _) =>
        {
            WatchIndex(null);
            _search.Dispose();
        };
    }

    // ---------------------------------------------------------------- commands (Ctrl+F, F3, Shift+F3, button)

    /// <summary>Ctrl+F and the search button: opens the popup, or (already open) focuses the field and selects its text.</summary>
    private void OnFind(object sender, ExecutedRoutedEventArgs e) => OpenSearch();

    /// <summary>F3: the next hit; with the popup closed it opens with the last query (which searches again).</summary>
    private void OnFindNext(object sender, ExecutedRoutedEventArgs e) => FindNextOrOpen(+1);

    private void OnFindPrevious(object sender, ExecutedRoutedEventArgs e) => FindNextOrOpen(-1);

    private void FindNextOrOpen(int direction)
    {
        if (!_search.IsOpen)
        {
            OpenSearch();
        }
        else if (direction > 0)
        {
            _search.Next();
        }
        else
        {
            _search.Previous();
        }
    }

    private void OpenSearch()
    {
        if (_session is null)
        {
            return;
        }

        if (_search.Open())
        {
            SetSearchInput(_search.Query);
            SearchMatchCase.IsChecked = _search.MatchCase;
            SearchPopup.Visibility = Visibility.Visible;
            PlaceSearchPopup();
        }

        FocusSearchInput();
    }

    private void CloseSearch()
    {
        if (!_search.IsOpen)
        {
            return;
        }

        var hadFocus = SearchPopup.IsKeyboardFocusWithin;
        _search.Close();
        SearchPopup.Visibility = Visibility.Collapsed;
        if (hadFocus || Keyboard.FocusedElement is null)
        {
            Canvas.Focus();
        }
    }

    /// <summary>Focus into the field with the whole text selected (typing replaces it), also right after the popup appeared.</summary>
    private void FocusSearchInput()
    {
        void Focus()
        {
            SearchInput.Focus();
            Keyboard.Focus(SearchInput);
            SearchInput.SelectAll();
        }

        Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, Focus); // the popup became visible in this call: focus again after layout
    }

    // ---------------------------------------------------------------- popup input

    private void OnSearchInputChanged(object sender, TextChangedEventArgs e)
    {
        if (!_syncingSearchInput)
        {
            _search.SetQuery(SearchInput.Text);
        }
    }

    private void OnSearchInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                _search.Previous();
            }
            else
            {
                _search.Next();
            }

            e.Handled = true;
        }
    }

    /// <summary>Esc closes the popup first, wherever the focus is (also in the main view or a form field).</summary>
    private void OnSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _search.IsOpen)
        {
            CloseSearch();
            e.Handled = true;
        }
    }

    private void OnSearchPreviousClick(object sender, RoutedEventArgs e) => _search.Previous();

    private void OnSearchNextClick(object sender, RoutedEventArgs e) => _search.Next();

    private void OnSearchCloseClick(object sender, RoutedEventArgs e) => CloseSearch();

    private void OnSearchMatchCaseClick(object sender, RoutedEventArgs e) => _search.SetMatchCase(SearchMatchCase.IsChecked == true);

    /// <summary>Alt+G in the popup toggles "Groß-/Kleinschreibung beachten" (the compact "Aa" button has no access key of its own).</summary>
    private void OnSearchPopupAltKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.System && e.SystemKey == Key.G && Keyboard.Modifiers == ModifierKeys.Alt)
        {
            SearchMatchCase.IsChecked = SearchMatchCase.IsChecked != true;
            _search.SetMatchCase(SearchMatchCase.IsChecked == true);
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- display

    private void SetSearchInput(string text)
    {
        _syncingSearchInput = true;
        try
        {
            SearchInput.Text = text;
        }
        finally
        {
            _syncingSearchInput = false;
        }
    }

    private void UpdateSearchPopup()
    {
        SearchCounter.Text = _search.StatusText;
        var hasHits = _search.Results is { Count: > 0 };
        SearchPreviousButton.IsEnabled = hasHits;
        SearchNextButton.IsEnabled = hasHits;
        if (_search.IsNoMatch)
        {
            SearchInput.Background = NoMatchBackground;
            SearchInput.BorderBrush = NoMatchBorder;
            SearchCounter.Foreground = NoMatchBorder;
        }
        else
        {
            SearchInput.ClearValue(BackgroundProperty);
            SearchInput.ClearValue(BorderBrushProperty);
            SearchCounter.SetResourceReference(TextBlock.ForegroundProperty, Theme.ThemeKeys.TextSecondary);
        }
    }

    /// <summary>
    /// Right-aligned below the toolbar, clear of the vertical scroll bar; never wider than the content area (window
    /// size and DPI are followed by WPF's layout in DIPs, this only adjusts margin and width).
    /// </summary>
    private void PlaceSearchPopup()
    {
        if (SearchPopup.Visibility != Visibility.Visible)
        {
            return;
        }

        const double gap = 8;
        var scrollBar = Scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0;
        var right = scrollBar + gap;
        SearchPopup.Margin = new Thickness(0, 6, right, 0);
        SearchPopup.MaxWidth = Math.Max(0, ContentGrid.ActualWidth - right - gap);
    }

    // ---------------------------------------------------------------- tabs

    /// <summary>Tab switch: the search of the document being left goes into its session; the new document is searched.</summary>
    private void SwitchSearch(DocumentSession? previous, DocumentSession? current)
    {
        var kept = _search.Detach();
        if (previous is { IsDisposed: false })
        {
            previous.Search = kept;
        }

        // A tab that is still loading has no session yet: the popup stays open and searches once the document is there.
        _search.Attach(current is null ? null : Canvas, current?.Search);
        WatchIndex(current);
        if (_tabs.Count == 0)
        {
            CloseSearch(); // no document left: nothing to search
        }
    }

    // ---------------------------------------------------------------- index progress (decision 70)

    /// <summary>Follows the background index of the active document (progress events come from worker threads).</summary>
    private void WatchIndex(DocumentSession? session)
    {
        if (_indexedSession is { } previous)
        {
            previous.Indexer.ProgressChanged -= OnIndexProgress;
        }

        _indexedSession = session;
        if (session is not null)
        {
            session.Indexer.ProgressChanged += OnIndexProgress;
        }

        UpdateIndexStatus();
    }

    /// <summary>Worker thread: at most one update waits in the dispatcher, at background priority (below input and rendering).</summary>
    private void OnIndexProgress(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _indexStatusQueued, 1) == 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                Interlocked.Exchange(ref _indexStatusQueued, 0);
                UpdateIndexStatus();
            });
        }
    }

    /// <summary>
    /// The status bar entry: shown (whether the popup is open or not) while the active document's index runs and is not
    /// complete, as a percentage of the pages with their final text; nothing when it is complete or no document is open.
    /// </summary>
    private void UpdateIndexStatus()
    {
        var indexer = _session is { IsDisposed: false } session ? session.Indexer : null;
        if (indexer is null || !indexer.IsStarted || indexer.Total == 0 || indexer.IsComplete)
        {
            IndexStatusText.Visibility = Visibility.Collapsed;
            return;
        }

        IndexStatusText.Text = SearchStatus.FormatIndexProgress(indexer.Percent);
        IndexStatusText.Visibility = Visibility.Visible;
    }

    internal string SearchIndexStatusForTest => IndexStatusText.Visibility == Visibility.Visible ? IndexStatusText.Text : string.Empty;

    // ---------------------------------------------------------------- scripted UI test

    /// <summary>Opens the popup (like Ctrl+F) and types <paramref name="query"/> into the field; completes when the search is done.</summary>
    internal async Task SearchForTestAsync(string query, bool skipDebounce = true)
    {
        OpenSearch();
        SearchInput.Text = query;
        if (skipDebounce)
        {
            _search.SearchNow();
        }

        // WaitAsync instead of WhenAny + Delay: the timer is released as soon as the search is idle (CA2027).
        await _search.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(30))
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>Closes the popup like Esc (UI test).</summary>
    internal void CloseSearchForTest() => CloseSearch();

    /// <summary>Opens the popup like Ctrl+F (UI test).</summary>
    internal void OpenSearchForTest() => OpenSearch();

    internal string SearchCounterForTest => SearchCounter.Text;

    internal bool SearchPopupVisibleForTest => SearchPopup.Visibility == Visibility.Visible;

    internal TextBox SearchInputForTest => SearchInput;

    internal FrameworkElement SearchPopupForTest => SearchPopup;

    internal FrameworkElement SearchButtonForTest => SearchButton;

    internal string SearchButtonToolTipForTest => SearchButton.ToolTip as string ?? string.Empty;
}
