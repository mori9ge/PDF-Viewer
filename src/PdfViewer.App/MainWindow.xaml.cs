using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using PdfViewer.App.Tabs;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Layout;
using PdfViewer.Core.Sessions;

namespace PdfViewer.App;

/// <summary>
/// Main window: header row (menu button, tab bar), toolbar, sidebar, main view and status bar. The window holds the
/// tabs of its documents (<see cref="TabManager{TSession}"/>); every view and command works on the active document
/// (<see cref="_session"/>, set only when the active tab changes, see MainWindow.Tabs).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001", Justification = "The sessions are disposed by the tab manager when their tabs or the window close.")]
public partial class MainWindow : Window
{
    public static readonly RoutedUICommand FindNextCommand = new("Nächster Treffer", nameof(FindNextCommand), typeof(MainWindow));
    public static readonly RoutedUICommand FindPreviousCommand = new("Vorheriger Treffer", nameof(FindPreviousCommand), typeof(MainWindow));

    /// <summary>The active document (null without tabs or while the active tab is loading).</summary>
    private DocumentSession? _session;

    public MainWindow()
    {
        InitializeComponent();
        Theme.ThemeResources.FollowTitleBar(this);
        _tabs = new TabManager<DocumentSession>(new SessionFactory(this), new TabDialogService(this));
        Canvas.ViewChanged += (_, _) => UpdateToolbar();
        Canvas.StatusMessage += (_, message) => SetStatus(message);
#if PDFVIEWER_DIAGNOSTICS
        Diagnostics.DropDiagnostics.Attach(this);
        Diagnostics.FaultInjection.Attach(this); // Ctrl+Alt+Shift+F12: background failure for the log (decision 134)
#endif
        InitializeSearch(); // first: Esc closes the search popup before any other Esc action (window PreviewKeyDown order)
        InitializeToolbar(); // groups, names and tooltips before anything updates the toolbar (O2)
        InitializeSidebar();
        InitializeEditing();
        InitializeInsert();
        InitializeSaving();
        InitializeDragDrop();
        InitializeContextMenu();
        InitializeSettings();
        InitializeAnnotations();
        InitializeForms();
        InitializeTextBoxes();
        InitializeLinks();
        InitializePrinting();
        InitializeTabs();
        InitializeWindowDock();
        InitializeToolbarFields();
        InitializePassword();
        InitializeArchive();
        InitializeLimits();
        InitializeOutline();
        InitializeUpdates();
        UpdateToolbar();
    }

    /// <summary>What the zoom and page fields showed when they got the focus: Esc restores it (L6).</summary>
    private string _zoomBoxShown = string.Empty;
    private string _pageBoxShown = string.Empty;

    /// <summary>Zoom and page field: the first click or Tab selects the whole value (L6, decision 92).</summary>
    private void InitializeToolbarFields()
    {
        SelectAllOnFocus.Attach(ZoomBox, ToolbarInput.ZoomNumberRange); // only the number, " %" stays (decision 97)
        SelectAllOnFocus.Attach(PageBox);
        ZoomBox.GotKeyboardFocus += (_, _) => _zoomBoxShown = ZoomBox.Text;
        PageBox.GotKeyboardFocus += (_, _) => _pageBoxShown = PageBox.Text;
    }

    // ---------------------------------------------------------------- status, toolbar

    private void SetStatus(string text) => StatusText.Text = text;

    /// <summary>Shows a status message (tab services, other windows).</summary>
    internal void ShowStatus(string text) => SetStatus(text);

    /// <summary>Current status line (scripted UI test).</summary>
    internal string StatusForTest => StatusText.Text;

    /// <summary>Layout of the toolbar (UI test, M7): field and button heights, the page count text, whether entries overflow.</summary>
    internal (double ZoomField, double PageField, double Button, string PageCount, bool Overflow) ToolbarMetricsForTest =>
        (ZoomBox.ActualHeight, PageBox.ActualHeight, SearchButton.ActualHeight, PageCountText.Text, ToolbarMoreButton.Visibility == Visibility.Visible);

    /// <summary>The search popup's corner radius and whether it casts a shadow (UI test, M7).</summary>
    internal (double Radius, bool Shadow) SearchPopupLookForTest => (SearchPopup.CornerRadius.TopLeft, SearchPopup.Effect is not null);

    private void UpdateToolbar()
    {
        if (!ZoomBox.IsKeyboardFocusWithin)
        {
            ZoomBox.Text = ToolbarInput.FormatZoom(Canvas.Zoom, CultureInfo.CurrentCulture);
        }

        var count = Canvas.PageCount;
        if (!PageBox.IsKeyboardFocusWithin)
        {
            PageBox.Text = count == 0 ? string.Empty : (Canvas.CurrentPage + 1).ToString(CultureInfo.CurrentCulture);
        }

        PageCountText.Text = "von " + count.ToString(CultureInfo.CurrentCulture);
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------------------------------------------------------------- commands

    /// <summary>Ctrl+O, "Menü > Datei öffnen …", the button of the empty state: one or more PDFs.</summary>
    private void OnOpen(object sender, ExecutedRoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "PDF-Dokumente (*.pdf)|*.pdf|Alle Dateien (*.*)|*.*", Title = "PDF öffnen", Multiselect = true };
        if (dialog.ShowDialog(this) == true)
        {
            OpenFilesAsync(dialog.FileNames).Forget("open files");
        }
    }

    private void HasDocument(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = _session is not null;

    /// <summary>Shift+F4: character table (text diagnosis) of the page under the pointer as CSV.</summary>
    private async void OnExportCharTable(object sender, ExecutedRoutedEventArgs e)
    {
        var page = Canvas.TextDebugPage;
        if (page < 0)
        {
            return;
        }

        // The text of a protected document is written unprotected: only with owner rights and a yes (decision 114).
        if (_session is { } session && session.Protection.IsProtected
            && await ResolveProtectionAsync(session, Core.Security.ProtectionOperation.TextExport) is null)
        {
            return;
        }

        var baseName = Path.GetFileNameWithoutExtension(_session?.FilePath ?? "dokument");
        var dialog = new SaveFileDialog
        {
            Title = "Zeichentabelle exportieren",
            Filter = "CSV-Dateien (*.csv)|*.csv",
            FileName = $"{baseName}_Seite{page + 1}_Zeichen.csv",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var csv = await Canvas.GetCharTableCsvAsync(page);
            if (csv is null)
            {
                return;
            }

            await File.WriteAllTextAsync(dialog.FileName, csv, new System.Text.UTF8Encoding(true));
            SetStatus($"Zeichentabelle von Seite {page + 1} gespeichert: {dialog.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(this, "Export fehlgeschlagen", ex.Message, MessageKind.Warning);
        }
    }

    private void OnZoomIn(object sender, ExecutedRoutedEventArgs e) => Canvas.SetZoom(ZoomLevels.Step(Canvas.Zoom, +1));

    private void OnZoomOut(object sender, ExecutedRoutedEventArgs e) => Canvas.SetZoom(ZoomLevels.Step(Canvas.Zoom, -1));

    /// <summary>Enter applies the typed zoom; Esc restores what the field showed before (nothing is applied).</summary>
    private void OnZoomBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyZoomBox();
            Canvas.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ZoomBox.Text = _zoomBoxShown;
            Canvas.Focus();
            e.Handled = true;
        }
    }

    /// <summary>Leaving the field applies an edited value (as before); an unchanged one keeps the exact zoom.</summary>
    private void OnZoomBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (ZoomBox.Text != _zoomBoxShown)
        {
            ApplyZoomBox();
        }

        UpdateToolbar();
    }

    /// <summary>"125", "125 %", "87,5" or "87.5"; invalid text changes nothing (the field shows the zoom again).</summary>
    private void ApplyZoomBox()
    {
        if (ToolbarInput.TryParseZoom(ZoomBox.Text, out var zoom))
        {
            Canvas.SetZoom(zoom);
        }

        _zoomBoxShown = ToolbarInput.FormatZoom(Canvas.Zoom, CultureInfo.CurrentCulture);
        ZoomBox.Text = _zoomBoxShown; // the value as applied (limited to the range), also while the field has the focus
    }

    private void OnPageBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyPageBox();
            Canvas.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PageBox.Text = _pageBoxShown;
            Canvas.Focus();
            e.Handled = true;
        }
    }

    private void OnPageBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e) => UpdateToolbar();

    private void ApplyPageBox()
    {
        if (ToolbarInput.TryParsePage(PageBox.Text, Canvas.PageCount, out var page))
        {
            Canvas.GoToPage(page);
        }
    }

    /// <summary>UI test: the toolbar fields.</summary>
    internal System.Windows.Controls.TextBox ZoomBoxForTest => ZoomBox;

    internal System.Windows.Controls.TextBox PageBoxForTest => PageBox;
}
