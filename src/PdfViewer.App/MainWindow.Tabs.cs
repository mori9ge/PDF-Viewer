using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Sessions;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Tabs (decisions 61, 62): the header row with the menu button and the tab bar, switching the views between documents,
/// tab keyboard shortcuts (Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+W, Ctrl+1..8, Ctrl+9), the context menu of a tab, the empty
/// and loading states, and closing the window with all its documents.
/// <para>
/// Switching: the view state of the document being left (zoom, scroll position, current page, text selection, search,
/// sidebar selection and scroll position) is stored in its session, its render/thumbnail/text jobs are canceled, the
/// tool mode returns to "Auswahl" (no drawing into the wrong document), and the canvas and sidebar are bound to the new
/// session, whose state is restored. Its cached tiles are drawn in the first frame; nothing is loaded on the UI thread.
/// </para>
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand CloseTabCommand = new("Tab schließen", nameof(CloseTabCommand), typeof(MainWindow));

    private readonly TabManager<DocumentSession> _tabs;
    private ContextMenu? _mainMenu;
    private bool _windowClosing;

    /// <summary>The tabs of this window (UI test, other windows).</summary>
    internal TabManager<DocumentSession> TabsManager => _tabs;

    /// <summary>Message of the last failed open (scripted UI test: no message box).</summary>
    internal string? LastOpenError { get; set; }

    /// <summary>Duration of the last tab switch on the UI thread (UI test).</summary>
    internal double LastSwitchMilliseconds { get; private set; }

    private void InitializeTabs()
    {
        _tabs.ActiveSessionChanged += OnActiveSessionChanged;
        _tabs.ActiveTabChanged += (_, _) => RefreshTabBar();
        _tabs.TabsChanged += (_, _) => RefreshTabBar();
        _tabs.TabStateChanged += (_, tab) =>
        {
            TabBar.RefreshTab(tab);
            if (tab == _tabs.ActiveTab)
            {
                UpdateDocumentState();
            }
        };

        TabBar.ActivateRequested += (_, tab) => _tabs.Activate(tab);
        TabBar.CloseRequested += (_, tab) => CloseTabs(() => _tabs.CloseAsync(tab), "close tab");
        TabBar.MoveRequested += (_, e) => _tabs.Move(e.Tab, e.Index);
        TabBar.FilesDropped += (_, e) => OnTabBarFilesDropped(e.Files, e.Index);
        TabBar.ContextMenuFor = CreateTabContextMenu;
        TabBar.AcceptsFiles = files => Core.Documents.DropRouter.Route(Core.Documents.DropArea.TabBar, files, CurrentDropContext()).IsAllowed;

        CommandBindings.Add(new CommandBinding(CloseTabCommand, (_, _) => CloseActiveTab(), (_, e) => e.CanExecute = _tabs.ActiveTab is not null));
        PreviewKeyDown += OnTabShortcut;
        Closed += (_, _) => DisposeRemainingTabs();
        UpdateDocumentState();
    }

    // ---------------------------------------------------------------- switching documents

    private void OnActiveSessionChanged(object? sender, ActiveChangedEventArgs<DocumentSession> e)
    {
        var sw = Stopwatch.StartNew();
        var previous = e.Previous;
        if (previous is not null && ReferenceEquals(Canvas.Session, previous))
        {
            if (!previous.IsDisposed)
            {
                Canvas.CaptureState();
                Thumbnails.CaptureState();
            }

            previous.Deactivate();
        }

        // Never keep drawing in another document.
        if (Canvas.Tools.Mode != ToolMode.Select)
        {
            Canvas.Tools.Set(ToolMode.Select);
        }

        _session = e.Current;
        e.Current?.Activate();
        Canvas.SetSession(e.Current);
        Thumbnails.SetSession(e.Current);
        RefreshSidebarView();
        AttachModel(previous, e.Current);
        ShowCommentPaneContent(); // the pane stays, with the comments of the new document
        AdjustZoomToPane(previous);
        AttachAvailability(previous, e.Current);
        AttachFormSession();
        RefreshSaveProgress();
        SwitchSearch(previous, e.Current); // the window's query stays; the hits are those of the new document
        UpdateDocumentState();
        UpdateToolbar();
        if (e.Current is { } current)
        {
            SetStatus($"{current.DisplayName}: {current.PageCount} Seiten{(current.IsDirty ? " (geändert)" : string.Empty)}"); // no message of the tab left
        }

        LastSwitchMilliseconds = sw.Elapsed.TotalMilliseconds;
        if (e.Current is not null && previous is not null)
        {
            AppLog.Info(LogCategory.Document, FormattableString.Invariant($"tabs: switched to {e.Current.DisplayName} in {LastSwitchMilliseconds:F1} ms"));
        }
    }

    private void RefreshTabBar()
    {
        TabBar.Update(_tabs.Tabs, _tabs.ActiveTab);
        UpdateDocumentState();
    }

    /// <summary>Empty state, loading state, title and the toolbar's enabled state follow the active tab.</summary>
    private void UpdateDocumentState()
    {
        var tab = _tabs.ActiveTab;
        EmptyState.Visibility = _tabs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var loading = tab is { IsLoading: true };
        LoadingState.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        ShowAvailability();
        LoadingText.Text = loading ? $"„{tab!.DisplayName}“ wird geöffnet …" : string.Empty;

        // Without a document every document tool is disabled; the sidebar switch stays usable, search and undo/redo
        // follow their commands and the history.
        var hasDocument = _session is not null;
        foreach (var (group, element) in _toolbarGroups)
        {
            if (group is not (Core.Toolbar.ToolbarGroup.Sidebar or Core.Toolbar.ToolbarGroup.Search or Core.Toolbar.ToolbarGroup.History))
            {
                element.IsEnabled = hasDocument;
            }
        }

        UpdateHistoryButtons();
        UpdateToolbarOverflow(); // "von N" may have changed its width
        UpdateTitle();
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------------------------------------------------------------- opening

    /// <summary>
    /// Opens files as tabs of this window (Ctrl+O with several files, drop, command line): each becomes a tab (inserted at
    /// <paramref name="insertIndex"/> if given), the last one opened is active; a file already open here is activated.
    /// Errors are shown per file, the other files still open.
    /// </summary>
    /// <param name="forceTab">Always as tabs here (drop onto the tab bar), regardless of the open setting.</param>
    internal Task OpenFilesAsync(IReadOnlyList<string> paths, int? insertIndex = null, bool forceTab = false)
    {
        var files = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (files.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (!forceTab && _tabs.Count > 0 && TryOpenInNewWindow(files))
        {
            return Task.CompletedTask;
        }

        return OpenFilesHereAsync(files, insertIndex);
    }

    /// <summary>Opens every file as a tab of this window. The tabs appear at once; the documents load in parallel.</summary>
    internal Task OpenFilesHereAsync(IReadOnlyList<string> files, int? insertIndex = null)
    {
        var opening = new List<Task<DocumentTab<DocumentSession>?>>();
        for (var i = 0; i < files.Count; i++)
        {
            var index = insertIndex is { } at ? at + i : (int?)null;
            opening.Add(_tabs.OpenAsync(files[i], index));
        }

        return Task.WhenAll(opening);
    }

    /// <summary>"Neues Fenster" setting (phase I5); false: open here.</summary>
    private partial bool TryOpenInNewWindow(IReadOnlyList<string> files);

    /// <summary>Opens images (no PDF) as one new, not yet saved PDF document in a new tab: the first image, the others appended.</summary>
    private async Task OpenImagesAsDocumentAsync(IReadOnlyList<string> images)
    {
        var (loaded, errors, _) = await Task.Run(() => Documents.SourceLoader.Load(images.Take(1).ToList(), CreateConsent));
        if (loaded.Count == 0)
        {
            if (errors.Count > 0)
            {
                ShowWarning("Bild kann nicht geöffnet werden", string.Join(Environment.NewLine, errors));
            }
            else
            {
                SetStatus("Öffnen abgebrochen"); // the user said no to the question about a large image
            }

            return;
        }

        var l = loaded[0];
        var target = Path.ChangeExtension(l.Path, ".pdf");
        var session = await Task.Run(() =>
        {
            var sources = new Pdfium.PdfiumSources();
            var source = sources.Add(l.Document, Path.GetFileName(target), null);
            return new DocumentSession(sources, source) { FilePath = target, HasFile = false };
        });
        _tabs.Add(session);
        SetStatus($"{Path.GetFileName(target)}: {session.PageCount} Seiten (noch nicht gespeichert)");
        if (images.Count > 1)
        {
            await InsertFilesAsync(images.Skip(1), session.PageCount);
        }
    }

    // ---------------------------------------------------------------- closing

    /// <summary>The question about unsaved changes of one document; null: the dialog (the UI test answers it itself).</summary>
    internal Func<string, UnsavedChangesChoice>? AskUnsaved { get; set; }

    /// <summary>
    /// Closes tabs. What is still being written (a comment, a text box, a form field) belongs to the document first: only then the
    /// question about unsaved changes comes.
    /// </summary>
    private void CloseTabs(Func<Task> close, string label)
    {
        if (_session is not null)
        {
            Canvas.CommitPendingEdits();
        }

        close().Forget(label);
    }

    private void CloseActiveTab()
    {
        if (_tabs.ActiveTab is { } tab)
        {
            CloseTabs(() => _tabs.CloseAsync(tab), "close tab");
        }
    }

    /// <summary>
    /// Closing the window closes all its tabs: running work and changes are asked about (one question listing every
    /// changed document). The window stays open on "Abbrechen" or when a save fails.
    /// </summary>
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_closeConfirmed)
        {
            return;
        }

        e.Cancel = true;
        if (_windowClosing)
        {
            return; // the question is already open
        }

        if (_session is not null)
        {
            Canvas.CommitPendingEdits();
        }

        BeforeWindowTabsClose();
        _windowClosing = true;
        FinishWindowCloseAsync(_tabs.CloseWindowAsync()).Forget("close window");
    }

    private async Task FinishWindowCloseAsync(Task<bool> closing)
    {
        try
        {
            if (await closing)
            {
                _closeConfirmed = true;
                _ = Dispatcher.BeginInvoke(Close);
            }
            else
            {
                Updates.UpdateCenter.CancelRestart(); // the window stays, so does the program
            }
        }
        finally
        {
            _windowClosing = false;
        }
    }

    /// <summary>Before the window's tabs close: remember the open files (phase I5.6).</summary>
    private partial void BeforeWindowTabsClose();

    /// <summary>The window is gone: no session may survive it (normally the tab manager closed them all already).</summary>
    private void DisposeRemainingTabs()
    {
        foreach (var tab in _tabs.Tabs.ToList())
        {
            if (_tabs.Detach(tab) is { } session)
            {
                session.Dispose();
            }
        }
    }

    // ---------------------------------------------------------------- keyboard

    private void OnTabShortcut(object sender, KeyEventArgs e)
    {
        if (HandleTabShortcut(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    /// <summary>F10 (menu), Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+W, Ctrl+1..8, Ctrl+9. Returns whether the key was used.</summary>
    internal bool HandleTabShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F10 && modifiers == ModifierKeys.None)
        {
            OpenMainMenu(byKeyboard: true);
            return true;
        }

        if ((modifiers & ModifierKeys.Control) == 0 || (modifiers & ModifierKeys.Alt) != 0)
        {
            return false;
        }

        var shift = (modifiers & ModifierKeys.Shift) != 0;
        switch (key)
        {
            case Key.Tab:
                return shift ? _tabs.ActivatePrevious() : _tabs.ActivateNext();
            case Key.W when !shift:
                CloseActiveTab();
                return true;
            case >= Key.D1 and <= Key.D8 when !shift:
                _tabs.ActivateAt(key - Key.D1);
                return true;
            case >= Key.NumPad1 and <= Key.NumPad8 when !shift:
                _tabs.ActivateAt(key - Key.NumPad1);
                return true;
            case Key.D9 or Key.NumPad9 when !shift:
                _tabs.ActivateLast();
                return true;
            default:
                return false;
        }
    }
    // ---------------------------------------------------------------- menu button

    private void OnMenuButtonClick(object sender, RoutedEventArgs e) =>
        OpenMainMenu(byKeyboard: InputManager.Current.MostRecentInputDevice is KeyboardDevice);

    /// <summary>The drop-down of "Menü": exactly these entries, shortcuts shown on the right.</summary>
    private ContextMenu CreateMainMenu()
    {
        var menu = new ContextMenu { PlacementTarget = MenuButton, Placement = PlacementMode.Bottom };
        AutomationPropertiesName(menu, "Menü");
        menu.Items.Add(MenuEntry("Datei _öffnen …", ApplicationCommands.Open, "Strg+O", "\uE8E5"));
        menu.Items.Add(MenuEntry("_Drucken …", ApplicationCommands.Print, "Strg+P", "\uE749"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("_Speichern", ApplicationCommands.Save, "Strg+S", "\uE74E"));
        menu.Items.Add(MenuEntry("Speichern _unter …", ApplicationCommands.SaveAs, "Strg+Umschalt+S", null));
        menu.Items.Add(MenuEntry("Als PDF/_A speichern …", SaveAsArchiveCommand, string.Empty, null));
        menu.Items.Add(MenuEntry("Mit _Passwort schützen …", ProtectCommand, string.Empty, "\uE72E"));
        menu.Items.Add(MenuEntry("Passwortschutz _entfernen …", RemoveProtectionCommand, string.Empty, "\uE785"));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateViewMenu());
        menu.Items.Add(MenuEntry("_Einstellungen", SettingsCommand, string.Empty, "\uE713"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuEntry("_Über PDF-Viewer", AboutCommand, string.Empty, "\uE946"));
        return menu;
    }

    private MenuItem MenuEntry(string header, ICommand command, string gesture, string? glyph) => new()
    {
        Header = header,
        Command = command,
        CommandTarget = this,
        InputGestureText = gesture,
        Icon = glyph is null ? null : new TextBlock
        {
            Text = glyph,
            FontFamily = IconFont,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static void AutomationPropertiesName(DependencyObject element, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(element, name);

    private void OpenMainMenu(bool byKeyboard)
    {
        _mainMenu ??= CreateMainMenu();
        if (_mainMenu.IsOpen)
        {
            _mainMenu.IsOpen = false;
            return;
        }

        CommandManager.InvalidateRequerySuggested();
        _mainMenu.IsOpen = true;
        if (byKeyboard)
        {
            // Keyboard users start on the first entry (arrows move, Enter runs, Esc closes).
            _mainMenu.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
                _mainMenu.Items.OfType<MenuItem>().FirstOrDefault()?.Focus());
        }
    }

    /// <summary>Opens the menu drop-down (UI test screenshot).</summary>
    internal ContextMenu OpenMainMenuForTest()
    {
        OpenMainMenu(byKeyboard: false);
        return _mainMenu!;
    }

    // ---------------------------------------------------------------- tab context menu

    private ContextMenu CreateTabContextMenu(DocumentTab<DocumentSession> tab)
    {
        var index = _tabs.Tabs.ToList().IndexOf(tab);
        var menu = new ContextMenu();
        MenuItem Entry(string header, string gesture, bool enabled, Action action)
        {
            var item = new MenuItem { Header = header, InputGestureText = gesture, IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }

        Entry("_Schließen", "Strg+W", true, () => CloseTabs(() => _tabs.CloseAsync(tab), "close tab"));
        Entry("_Andere schließen", string.Empty, _tabs.Count > 1, () => CloseTabs(() => _tabs.CloseOthersAsync(tab), "close other tabs"));
        Entry("Tabs _rechts schließen", string.Empty, index >= 0 && index < _tabs.Count - 1, () => CloseTabs(() => _tabs.CloseRightOfAsync(tab), "close tabs to the right"));
        Entry("A_lle schließen", string.Empty, true, () => CloseTabs(() => _tabs.CloseAllAsync(), "close all tabs"));
        menu.Items.Add(new Separator());
        var hasFile = tab.Session?.HasFile ?? true;
        Entry("_Pfad kopieren", string.Empty, hasFile, () => CopyPath(tab.FilePath));
        Entry("Im _Explorer anzeigen", string.Empty, hasFile && File.Exists(tab.FilePath), () => ShowInExplorer(tab.FilePath));
        return menu;
    }

    private void CopyPath(string path)
    {
        try
        {
            Clipboard.SetText(path);
            SetStatus($"Pfad kopiert: {path}");
        }
        catch (COMException)
        {
            SetStatus("Die Zwischenablage ist gerade belegt");
        }
    }

    private void ShowInExplorer(string path)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            SetStatus($"Explorer konnte nicht geöffnet werden: {ex.Message}");
        }
    }

    // ---------------------------------------------------------------- scripted UI test

    /// <summary>
    /// UI test: closes every tab WITHOUT asking (like the former "open replaces the document") and opens
    /// <paramref name="path"/> as the only tab; completes when it is loaded.
    /// </summary>
    internal async Task OpenFileForTestAsync(string path)
    {
        DiscardAllTabsForTest();
        await _tabs.OpenAsync(path);
    }

    /// <summary>Closes all tabs without questions (UI test).</summary>
    internal void DiscardAllTabsForTest()
    {
        foreach (var tab in _tabs.Tabs.ToList())
        {
            if (tab.IsLoading)
            {
                _tabs.CloseAsync(tab).Forget("close tab");
            }
            else
            {
                _tabs.Detach(tab)?.Dispose();
            }
        }
    }

    /// <summary>Text of the search field (UI test).</summary>
    internal string SearchBoxTextForTest => SearchInput.Text;

    /// <summary>The tab bar (UI test).</summary>
    internal TabStrip TabBarForTest => TabBar;

    /// <summary>Whether the empty state is shown (UI test).</summary>
    internal bool EmptyStateVisibleForTest => EmptyState.Visibility == Visibility.Visible;

    /// <summary>Whether the toolbar's document tools are enabled (UI test).</summary>
    internal bool ToolbarEnabledForTest => ZoomBox.IsEnabled && RotateSplitButton.IsEnabled;

    /// <summary>Number of open tabs (UI test).</summary>
    internal int TabCountForTest => _tabs.Count;

    /// <summary>Whether a document is active (UI test).</summary>
    internal bool HasSessionForTest => _session is not null;

    /// <summary>Sidebar parts as drop targets (UI test, O1).</summary>
    internal FrameworkElement SidebarHeaderForTest => SidebarHeader;

    internal FrameworkElement OutlineTreeForTest => OutlineTree;
}
