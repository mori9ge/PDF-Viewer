using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Printing;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PdfViewer.App.Viewing;
using PdfViewer.Core;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Printing;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Printing;

/// <summary>
/// The print dialog (H3): options on the left, the preview of the printed sides on the right. It opens at once; the
/// printer list, the capabilities and the state of the chosen printer and the printable areas are read in the
/// background and fill in when they arrive. Every option change rebuilds the <see cref="PrintPlan"/> after a short
/// debounce; the range text is checked on every keystroke. On "Drucken" the dialog returns a
/// <see cref="PrintJobSettings"/> snapshot and stores the choices in the settings (H3.3).
/// </summary>
internal sealed partial class PrintDialogWindow : Window
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(150);


    private readonly DocumentSession _session;
    private readonly AppSettings _settings;
    private readonly int _currentPage;
    private readonly IReadOnlyList<int> _selectedPages;
    private readonly IReadOnlyList<PageRef> _pages;
    private readonly DispatcherTimer _rebuildTimer;
    private readonly Dictionary<string, Task<PrinterCapabilities>> _capabilities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PrinterStatus> _status = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _devModes = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Printer, string? Paper, bool Landscape, int DevMode), PrintSheet> _sheets = new();
    private readonly HashSet<(string Printer, string? Paper, bool Landscape, int DevMode)> _measuring = new();
    private PrintPlan? _plan;
    private IReadOnlyList<PageRef> _printedPages = Array.Empty<PageRef>();
    private IReadOnlyList<int> _printedIndices = Array.Empty<int>();
    private int _sideIndex;
    private bool _loading = true;
    private readonly bool _ready; // false while InitializeComponent raises Checked/SelectionChanged events
    private bool _applyingPrinter;
    private string? _defaultPrinter;

    /// <param name="session">The document (its page list is a snapshot for the dialog's lifetime: the dialog is modal).</param>
    /// <param name="currentPage">0-based page shown in the main view.</param>
    /// <param name="selectedPages">0-based pages selected in the sidebar.</param>
    public PrintDialogWindow(DocumentSession session, AppSettings settings, int currentPage, IReadOnlyList<int> selectedPages)
    {
        InitializeComponent();
        Theme.ThemeResources.FollowTitleBar(this);
        _session = session;
        _settings = settings;
        _pages = session.Model.Pages;
        _currentPage = Math.Clamp(currentPage, 0, Math.Max(0, _pages.Count - 1));
        _selectedPages = selectedPages;
        _rebuildTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = Debounce };
        _rebuildTimer.Tick += (_, _) =>
        {
            _rebuildTimer.Stop();
            Rebuild();
        };

        AllPagesRadio.Content = $"_Alle Seiten ({_pages.Count})";
        CurrentPageRadio.Content = $"Aktuelle Seit_e ({_currentPage + 1})";
        SelectedPagesRadio.Content = _selectedPages.Count > 0 ? $"_Ausgewählte Seiten der Leiste ({_selectedPages.Count})" : "_Ausgewählte Seiten der Leiste (keine Auswahl)";
        SelectedPagesRadio.IsEnabled = _selectedPages.Count > 0;
        RangeBox.Text = _pages.Count > 1 ? $"1-{_pages.Count}" : "1";
        ApplySettings();
        _ready = true;

        Preview.Attach(session);
        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            _loading = false;
            Rebuild();
            LoadPrintersAsync().Forget("load printers");
        };
        Closed += (_, _) =>
        {
            _rebuildTimer.Stop();
            Preview.Dispose();
        };
    }

    /// <summary>The settings to print with (set when the dialog closes with "Drucken").</summary>
    public PrintJobSettings? Result { get; private set; }

    /// <summary>The capabilities the result was built with.</summary>
    public PrinterCapabilities? ResultCapabilities { get; private set; }

    /// <summary>The current plan (UI test).</summary>
    internal PrintPlan? Plan => _plan;

    /// <summary>Summary text (UI test).</summary>
    internal string Summary => SummaryText.Text;

    /// <summary>Range error text, empty if valid (UI test).</summary>
    internal string RangeError => RangeErrorText.Visibility == Visibility.Visible ? RangeErrorText.Text : string.Empty;

    internal string Hint => HintText.Visibility == Visibility.Visible ? HintText.Text : string.Empty;

    internal PrintPreviewControl PreviewControl => Preview;

    internal bool CanPrint => PrintButton.IsEnabled;

    internal int SideIndex => _sideIndex;

    /// <summary>Completes when the printer list and the chosen printer's capabilities are loaded (UI test).</summary>
    internal Task WhenPrinterReadyAsync { get; private set; } = Task.CompletedTask;

    // ---------------------------------------------------------------- settings

    private void ApplySettings()
    {
        switch (_settings.PrintScale)
        {
            case PrintScaleMode.ShrinkOnly:
                ShrinkRadio.IsChecked = true;
                break;
            case PrintScaleMode.ActualSize:
                ActualRadio.IsChecked = true;
                break;
            case PrintScaleMode.Custom:
                CustomScaleRadio.IsChecked = true;
                break;
            default:
                FitRadio.IsChecked = true;
                break;
        }

        ScaleBox.Text = Math.Clamp(_settings.PrintCustomScalePercent, PrintLayoutCalculator.MinCustomPercent, PrintLayoutCalculator.MaxCustomPercent).ToString("0.#", CultureInfo.CurrentCulture);
        CenterBox.IsChecked = _settings.PrintCenter;
        OrientationBox.SelectedIndex = _settings.PrintOrientation switch
        {
            PrintOrientation.Portrait => 1,
            PrintOrientation.Landscape => 2,
            _ => 0,
        };
        AnnotationsBox.IsChecked = _settings.PrintAnnotations;
        AsImageBox.IsChecked = _settings.PrintAsImage;
        QualityBox.SelectedIndex = PrintQuality.Normalize(_settings.PrintQualityDpi) switch
        {
            PrintQuality.Draft => 0,
            PrintQuality.High => 2,
            _ => 1,
        };
        var perSheet = NUpLayout.Normalize(_settings.PrintPagesPerSheet);
        PagesPerSheetBox.SelectedIndex = Math.Max(0, NUpLayout.Supported.ToList().IndexOf(perSheet));
        NUpGroup.Visibility = perSheet > 1 ? Visibility.Visible : Visibility.Collapsed;
        NUpOrderBox.SelectedIndex = _settings.PrintNUpColumns ? 1 : 0;
        NUpFramesBox.IsChecked = _settings.PrintNUpFrames;
        QualityBox.IsEnabled = AsImageBox.IsChecked == true;
    }

    /// <summary>Stores the choices of this print (H3.3); paper, duplex and color per printer.</summary>
    private void StoreSettings(PrintJobSettings result)
    {
        _settings.PrintPrinter = result.PrinterName;
        _settings.PrintScale = result.Layout.ScaleMode;
        _settings.PrintCustomScalePercent = result.Layout.CustomScalePercent;
        _settings.PrintCenter = result.Layout.Center;
        _settings.PrintOrientation = result.Orientation;
        _settings.PrintAnnotations = result.Annotations;
        _settings.PrintAsImage = result.AsImage;
        _settings.PrintQualityDpi = result.QualityDpi;
        _settings.PrintPagesPerSheet = result.PagesPerSheet;
        _settings.PrintNUpColumns = result.NUp?.Order == NUpOrder.TopToBottom;
        _settings.PrintNUpFrames = result.NUp?.Frames == true;

        _settings.PrinterPreferences[result.PrinterName] = new PrinterPreferences
        {
            Paper = result.Paper?.Name,
            Duplex = result.Duplex,
            Color = ColorBox.IsEnabled ? result.Color : null,
        };
    }

    // ---------------------------------------------------------------- printers (background)

    private async Task LoadPrintersAsync()
    {
        var ready = new TaskCompletionSource();
        WhenPrinterReadyAsync = ready.Task;
        try
        {
            var (names, defaultName) = await Task.Run(PrinterCatalog.LoadPrinters);
            _defaultPrinter = defaultName;
            if (names.Count == 0)
            {
                PrinterStatusText.Text = "Es ist kein Drucker installiert.";
                ShowHints();
                return;
            }

            var preferred = names.FirstOrDefault(n => string.Equals(n, _settings.PrintPrinter, StringComparison.OrdinalIgnoreCase))
                ?? names.FirstOrDefault(n => string.Equals(n, defaultName, StringComparison.OrdinalIgnoreCase))
                ?? names[0];
            PrinterBox.ItemsSource = names.Select(n => new PrinterItem(n, string.Equals(n, defaultName, StringComparison.OrdinalIgnoreCase))).ToList();
            PrinterBox.SelectedItem = ((IEnumerable<PrinterItem>)PrinterBox.ItemsSource).First(i => i.Name == preferred);
            PrinterBox.IsEnabled = true;
            if (CurrentPrinter is { } printer)
            {
                await CapabilitiesOf(printer);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidPrinterException or InvalidOperationException)
        {
            AppLog.Error("print: printers not readable", ex);
            PrinterStatusText.Text = "Die Druckerliste kann nicht gelesen werden (Druckwarteschlange nicht erreichbar?).";
        }
        finally
        {
            ready.TrySetResult();
        }
    }

    private string? CurrentPrinter => (PrinterBox.SelectedItem as PrinterItem)?.Name;

    private Task<PrinterCapabilities> CapabilitiesOf(string printer)
    {
        if (!_capabilities.TryGetValue(printer, out var task))
        {
            task = Task.Run(() => PrinterCatalog.LoadCapabilities(printer));
            _capabilities[printer] = task;
        }

        return task;
    }

    private PrinterCapabilities? LoadedCapabilities =>
        CurrentPrinter is { } p && _capabilities.TryGetValue(p, out var t) && t.IsCompletedSuccessfully ? t.Result : null;

    private async void OnPrinterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CurrentPrinter is not { } printer)
        {
            return;
        }

        PrinterStatusText.Text = "Drucker wird abgefragt …";
        PrinterPropertiesButton.IsEnabled = false;
        PaperBox.IsEnabled = DuplexBox.IsEnabled = ColorBox.IsEnabled = false;
        ScheduleRebuild();
        LoadStatusAsync(printer).Forget("load printer status");
        var caps = await CapabilitiesOf(printer);
        if (CurrentPrinter != printer)
        {
            return;
        }

        ApplyCapabilities(caps);
        Rebuild();
    }

    private async Task LoadStatusAsync(string printer)
    {
        var status = await Task.Run(() => PrinterCatalog.LoadStatus(printer));
        _status[printer] = status;
        if (CurrentPrinter == printer)
        {
            ShowStatus();
            ShowHints();
        }
    }

    private void ShowStatus()
    {
        if (CurrentPrinter is not { } printer)
        {
            return;
        }

        var caps = LoadedCapabilities;
        if (caps is { IsValid: false })
        {
            PrinterStatusText.Text = "Der Drucker ist nicht verfügbar (Treiber nicht lesbar).";
            return;
        }

        PrinterStatusText.Text = _status.TryGetValue(printer, out var status) ? $"Status: {status.Text}" : "Status wird abgefragt …";
    }

    /// <summary>Fills paper, duplex and color from the driver and the stored preferences of this printer (only what it still supports).</summary>
    private void ApplyCapabilities(PrinterCapabilities caps)
    {
        _applyingPrinter = true;
        try
        {
            var preferences = _settings.PrinterPreferences.GetValueOrDefault(caps.Name);
            PaperBox.ItemsSource = caps.Papers;
            PaperBox.SelectedItem = caps.FindPaper(preferences?.Paper) ?? caps.DefaultPaper ?? (caps.Papers.Count > 0 ? caps.Papers[0] : null);
            PaperBox.IsEnabled = caps.Papers.Count > 0;
            DuplexBox.IsEnabled = caps.CanDuplex;
            DuplexBox.SelectedIndex = caps.CanDuplex ? (int)(preferences?.Duplex ?? PrintDuplex.None) : 0;
            ColorBox.IsEnabled = caps.SupportsColor;
            ColorBox.SelectedIndex = caps.SupportsColor ? ((preferences?.Color ?? caps.DefaultColor) ? 0 : 1) : 1;
            PrinterPropertiesButton.IsEnabled = caps.IsValid;
            ShowStatus();
        }
        finally
        {
            _applyingPrinter = false;
        }
    }

    // ---------------------------------------------------------------- option events

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        QualityBox.IsEnabled = AsImageBox.IsChecked == true;
        NUpGroup.Visibility = PagesPerSheet > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (!_applyingPrinter)
        {
            ScheduleRebuild();
        }
    }

    private void OnRangeChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        if (!_loading && RangeBox.IsKeyboardFocusWithin)
        {
            CustomRangeRadio.IsChecked = true;
        }

        ValidateRange(); // at once, on every keystroke
        ScheduleRebuild();
    }

    private void OnRangeFocused(object sender, KeyboardFocusChangedEventArgs e) => CustomRangeRadio.IsChecked = true;

    private void OnScaleFocused(object sender, KeyboardFocusChangedEventArgs e) => CustomScaleRadio.IsChecked = true;

    private void OnScaleChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        if (!_loading && ScaleBox.IsKeyboardFocusWithin)
        {
            CustomScaleRadio.IsChecked = true;
        }

        ScheduleRebuild();
    }

    private void OnCopiesChanged(object sender, TextChangedEventArgs e) => ScheduleRebuild();

    private void OnCopiesUp(object sender, RoutedEventArgs e) => CopiesBox.Text = Math.Min(PrintCopies.MaxCopies, (ParseCopies() ?? 1) + 1).ToString(CultureInfo.CurrentCulture);

    private void OnCopiesDown(object sender, RoutedEventArgs e) => CopiesBox.Text = Math.Max(1, (ParseCopies() ?? 2) - 1).ToString(CultureInfo.CurrentCulture);

    private void ScheduleRebuild()
    {
        if (_loading || !_ready)
        {
            return;
        }

        _rebuildTimer.Stop();
        _rebuildTimer.Start();
    }

    // ---------------------------------------------------------------- reading the options

    private int? ParseCopies() =>
        int.TryParse(CopiesBox.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var n) && n is >= 1 and <= PrintCopies.MaxCopies ? n : null;

    private double? ParseScale() =>
        double.TryParse(ScaleBox.Text.Trim().TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var v)
        && v >= PrintLayoutCalculator.MinCustomPercent && v <= PrintLayoutCalculator.MaxCustomPercent ? v : null;

    private int PagesPerSheet => NUpLayout.Supported[Math.Max(0, PagesPerSheetBox.SelectedIndex)];

    private PrintSelection Selection => new(
        AllPagesRadio.IsChecked == true ? PrintRangeKind.All
            : CurrentPageRadio.IsChecked == true ? PrintRangeKind.CurrentPage
            : SelectedPagesRadio.IsChecked == true ? PrintRangeKind.SelectedPages
            : PrintRangeKind.Custom,
        RangeBox.Text,
        ParityBox.SelectedIndex switch
        {
            1 => PageParity.Odd,
            2 => PageParity.Even,
            _ => PageParity.All,
        },
        ReverseBox.IsChecked == true);

    private PrintOrientation Orientation => OrientationBox.SelectedIndex switch
    {
        1 => PrintOrientation.Portrait,
        2 => PrintOrientation.Landscape,
        _ => PrintOrientation.Auto,
    };

    private PrintLayoutOptions Layout(PrinterCapabilities? caps) => new(
        FitRadio.IsChecked == true ? PrintScaleMode.Fit
            : ShrinkRadio.IsChecked == true ? PrintScaleMode.ShrinkOnly
            : ActualRadio.IsChecked == true ? PrintScaleMode.ActualSize
            : PrintScaleMode.Custom,
        ParseScale() ?? 100,
        CenterBox.IsChecked == true,
        Orientation,
        MarginPoints: 0,
        CanChangeOrientation: caps?.CanLandscape ?? true);

    /// <summary>The dialog's state as job settings (also with defaults while the printer is still loading).</summary>
    private PrintJobSettings CurrentSettings(PrinterCapabilities? caps) => new(
        CurrentPrinter ?? string.Empty,
        PaperBox.SelectedItem as PrinterPaper,
        Orientation,
        DuplexBox.IsEnabled ? (PrintDuplex)Math.Max(0, DuplexBox.SelectedIndex) : PrintDuplex.None,
        !ColorBox.IsEnabled || ColorBox.SelectedIndex == 0,
        ParseCopies() ?? 1,
        CollateBox.IsChecked == true,
        Selection,
        Layout(caps),
        AnnotationsBox.IsChecked == true,
        AsImageBox.IsChecked == true,
        QualityBox.SelectedIndex switch
        {
            0 => PrintQuality.Draft,
            2 => PrintQuality.High,
            _ => PrintQuality.Standard,
        },
        PagesPerSheet,
        new NUpOptions(NUpOrderBox.SelectedIndex == 1 ? NUpOrder.TopToBottom : NUpOrder.LeftToRight, Frames: NUpFramesBox.IsChecked == true),
        CurrentPrinter is { } p ? _devModes.GetValueOrDefault(p) : null);

    private PrintSelectionResult ValidateRange()
    {
        var result = Selection.Resolve(_pages.Count, _currentPage, _selectedPages);
        var rangeError = result.IsValid ? null : result.Error;
        RangeErrorText.Text = rangeError ?? string.Empty;
        RangeErrorText.Visibility = rangeError is null ? Visibility.Collapsed : Visibility.Visible;
        var inText = !result.IsValid && result.ErrorPosition > 0 && CustomRangeRadio.IsChecked == true;
        if (inText)
        {
            RangeBox.SetResourceReference(BorderBrushProperty, Theme.ThemeKeys.Critical); // the error stands at the field (M7)
        }
        else
        {
            RangeBox.ClearValue(BorderBrushProperty);
        }
        return result;
    }

    // ---------------------------------------------------------------- plan and preview

    /// <summary>Rebuilds the plan from the options and shows it (after the debounce, or at once after loading).</summary>
    private void Rebuild()
    {
        if (_loading)
        {
            return;
        }

        var selection = ValidateRange();
        var copies = ParseCopies();
        CopiesErrorText.Text = copies is null ? "Bitte eine Zahl von 1 bis 999 eingeben." : string.Empty;
        CopiesErrorText.Visibility = copies is null ? Visibility.Visible : Visibility.Collapsed;
        var scaleValid = CustomScaleRadio.IsChecked != true || ParseScale() is not null;
        ScaleErrorText.Text = scaleValid ? string.Empty : "Bitte einen Faktor von 10 bis 400 % eingeben.";
        ScaleErrorText.Visibility = scaleValid ? Visibility.Collapsed : Visibility.Visible;
        CollateBox.IsEnabled = (copies ?? 1) > 1;

        var caps = LoadedCapabilities;
        var settings = CurrentSettings(caps);
        if (!selection.IsValid)
        {
            _plan = null;
            _printedPages = Array.Empty<PageRef>();
            SummaryText.Text = "Ungültiger Seitenbereich";
            Preview.Show(null, _printedPages, settings.Annotations, "Keine Vorschau: " + selection.Error);
            UpdateNavigation();
            UpdatePrintButton();
            ShowHints();
            return;
        }

        _printedPages = selection.ToPageRefs(_pages);
        _printedIndices = selection.PageIndices;
        var sizes = selection.PageIndices.Select(i => _session.PageSizes[i]).ToList();
        var planOptions = caps is not null ? settings.PlanOptions(caps) : new PrintPlanOptions(settings.Layout, settings.Copies, settings.Collate, settings.Duplex != PrintDuplex.None, true, settings.PagesPerSheet, settings.NUp);
        _plan = PrintPlanner.Build(sizes, planOptions, landscape => SheetFor(settings, landscape));
        _sideIndex = Math.Clamp(_sideIndex, 0, Math.Max(0, _plan.Sides.Count - 1));
        SummaryText.Text = _plan.Summary;
        ShowSide();
        UpdatePrintButton();
        ShowHints();
    }

    /// <summary>Measured sheet for the paper and orientation, or an estimate (paper without margins) while it is measured.</summary>
    private PrintSheet SheetFor(PrintJobSettings settings, bool landscape)
    {
        var paper = settings.Paper;
        var estimate = paper is null ? PrintSheet.A4Portrait : new PrintSheet(paper.Size, new RectD(0, 0, paper.Size.Width, paper.Size.Height));
        estimate = landscape ? estimate.Turned() : estimate;
        if (string.IsNullOrEmpty(settings.PrinterName) || LoadedCapabilities is not { IsValid: true })
        {
            return estimate;
        }

        var key = (settings.PrinterName, paper?.Name, landscape, settings.DevMode is { } d ? HashCode.Combine(d.Length, d.Length > 0 ? d[^1] : 0) ^ d.Aggregate(17, (h, b) => (h * 31) + b) : 0);
        if (_sheets.TryGetValue(key, out var sheet))
        {
            return sheet;
        }

        if (_measuring.Add(key))
        {
            var devMode = settings.DevMode;
            Task.Run(() => PrinterCatalog.MeasureSheet(key.PrinterName, paper, landscape, devMode)).ContinueWith(
                t =>
                {
                    _measuring.Remove(key);
                    if (t.IsCompletedSuccessfully)
                    {
                        _sheets[key] = t.Result;
                        ScheduleRebuild();
                    }
                    else
                    {
                        AppLog.Warning(LogCategory.Exception, $"print: printable area of {key.PrinterName} not measured: {t.Exception?.GetBaseException().Message}");
                        _sheets[key] = estimate;
                    }
                },
                TaskScheduler.FromCurrentSynchronizationContext()).Forget("measure printable area");
        }

        return estimate;
    }

    private void ShowSide()
    {
        var settings = CurrentSettings(LoadedCapabilities);
        var side = _plan is { Sides.Count: > 0 } plan ? plan.Sides[_sideIndex] : null;
        Preview.Show(side, _printedPages, settings.Annotations);
        if (side is not null)
        {
            var numbers = side.Pages.Select(p => _printedIndices[p.Position] + 1).ToList();
            var what = side.IsBlank ? "leere Seite" : numbers.Count == 1 ? $"Dokumentseite {numbers[0]}" : $"Dokumentseiten {string.Join(", ", numbers)}";
            var scale = side.Pages.Count == 1 ? $", {side.Pages[0].Placement.Scale * 100:0} %" : string.Empty;
            var turned = side.Pages.Any(p => p.Placement.QuarterTurns != 0) ? ", gedreht" : string.Empty;
            SideInfoText.Text = $"{what} · {(side.Landscape ? "Querformat" : "Hochformat")}{scale}{turned}";
        }
        else
        {
            SideInfoText.Text = string.Empty;
        }

        UpdateNavigation();
    }

    private void UpdateNavigation()
    {
        var count = _plan?.Sides.Count ?? 0;
        SideBox.Text = count == 0 ? string.Empty : (_sideIndex + 1).ToString(CultureInfo.CurrentCulture);
        SideCountText.Text = $"von {count}";
        FirstSideButton.IsEnabled = PreviousSideButton.IsEnabled = count > 0 && _sideIndex > 0;
        NextSideButton.IsEnabled = LastSideButton.IsEnabled = count > 0 && _sideIndex < count - 1;
        SideBox.IsEnabled = count > 1;
    }

    private void UpdatePrintButton()
    {
        var caps = LoadedCapabilities;
        PrintButton.IsEnabled = _plan is { Sides.Count: > 0 }
            && caps is { IsValid: true }
            && ParseCopies() is not null
            && (CustomScaleRadio.IsChecked != true || ParseScale() is not null);
    }

    /// <summary>H4.5: short notes instead of silent changes (flattened forms, cut-off content, printer state, software copies).</summary>
    private void ShowHints()
    {
        var hints = new List<string>();
        var caps = LoadedCapabilities;
        if (PrinterBox.ItemsSource is null && !PrinterBox.IsEnabled && PrinterStatusText.Text.StartsWith("Es ist kein", StringComparison.Ordinal))
        {
            hints.Add("Es ist kein Drucker installiert. Bitte in den Windows-Einstellungen einen Drucker hinzufügen.");
        }

        if (CurrentPrinter is { } printer && _status.TryGetValue(printer, out var status) && status.IsProblem)
        {
            hints.Add($"Der Drucker meldet „{status.Text}“. Ein Auftrag wartet in der Warteschlange, bis der Drucker bereit ist.");
        }

        var settings = CurrentSettings(caps);
        if (_plan is { } plan)
        {
            if (settings.Annotations && FormPagesIn(_printedPages) > 0)
            {
                hints.Add("Formularfelder werden mit ihren aktuellen Werten gedruckt; dafür werden sie nur in der Druckkopie eingebrannt (ohne Hervorhebung), das Dokument bleibt unverändert.");
            }

            if (plan.Sides.Any(s => s.Pages.Any(p => p.Placement.Overflows)))
            {
                hints.Add("Teile der Seite liegen außerhalb des bedruckbaren Bereichs und werden abgeschnitten.");
            }

            if (caps is not null && !plan.CopiesByDriver && settings.Copies > 1)
            {
                hints.Add($"Der Drucker kann {settings.Copies} {(settings.Collate ? "sortierte " : string.Empty)}Kopien nicht selbst erzeugen; die Seiten werden mehrfach gesendet.");
            }
        }

        if (settings.AsImage)
        {
            hints.Add("Als Bild: deutlich größere Druckdaten, Text so scharf wie die gewählte Auflösung.");
        }

        HintText.Text = string.Join("\n", hints);
        HintText.Visibility = hints.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Printed pages whose source page has form fields (they are flattened in the print copy).</summary>
    private int FormPagesIn(IReadOnlyList<PageRef> pages) =>
        pages.Count(p => _session.FormOf(p.SourceId) is { HasFields: true } form && form.HasWidgetsOn(p.SourcePageIndex));

    // ---------------------------------------------------------------- navigation

    private void GoToSide(int index)
    {
        if (_plan is not { Sides.Count: > 0 } plan)
        {
            return;
        }

        _sideIndex = Math.Clamp(index, 0, plan.Sides.Count - 1);
        ShowSide();
    }

    private void OnFirstSide(object sender, RoutedEventArgs e) => GoToSide(0);

    private void OnPreviousSide(object sender, RoutedEventArgs e) => GoToSide(_sideIndex - 1);

    private void OnNextSide(object sender, RoutedEventArgs e) => GoToSide(_sideIndex + 1);

    private void OnLastSide(object sender, RoutedEventArgs e) => GoToSide(int.MaxValue);

    private void OnSideBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            JumpToTypedSide();
            e.Handled = true; // Enter in this box does not print
        }
    }

    private void OnSideBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e) => JumpToTypedSide();

    private void JumpToTypedSide()
    {
        if (int.TryParse(SideBox.Text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var n))
        {
            GoToSide(n - 1);
        }
        else
        {
            UpdateNavigation();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.PageDown && Keyboard.Modifiers == ModifierKeys.None && !(Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true }))
        {
            GoToSide(_sideIndex + 1);
            e.Handled = true;
        }
        else if (e.Key == Key.PageUp && Keyboard.Modifiers == ModifierKeys.None && !(Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true }))
        {
            GoToSide(_sideIndex - 1);
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- driver dialog, print

    private void OnPrinterPropertiesClick(object sender, RoutedEventArgs e)
    {
        if (CurrentPrinter is not { } printer || LoadedCapabilities is not { IsValid: true } caps)
        {
            return;
        }

        try
        {
            var settings = CurrentSettings(caps);
            var printerSettings = PrintJobRunner.CreatePrinterSettings(settings, caps, landscape: settings.Orientation == PrintOrientation.Landscape);
            var current = PrintDevMode.Capture(printerSettings, printerSettings.DefaultPageSettings);
            var changed = PrintDevMode.ShowDriverDialog(new WindowInteropHelper(this).Handle, printer, current);
            if (changed is null)
            {
                return;
            }

            _devModes[printer] = changed;
            TakeOverDriverChoices(printer, changed, caps);
            Rebuild();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidPrinterException or InsufficientMemoryException)
        {
            AppLog.Warning(LogCategory.Exception, $"print: driver dialog of {printer}: {ex.Message}");
            MessageBox.Show(this, $"Die Druckereinstellungen von „{printer}“ können nicht geöffnet werden.\n\n{ex.Message}", "Drucken", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Paper, duplex, color, copies and orientation chosen in the driver's dialog appear in this dialog.</summary>
    private void TakeOverDriverChoices(string printer, byte[] devMode, PrinterCapabilities caps)
    {
        var settings = new PrinterSettings { PrinterName = printer };
        PrintDevMode.Apply(settings, devMode);
        var page = settings.DefaultPageSettings;
        _applyingPrinter = true;
        try
        {
            if (caps.Papers.FirstOrDefault(p => p.RawKind == page.PaperSize.RawKind && p.Name == page.PaperSize.PaperName) is { } paper)
            {
                PaperBox.SelectedItem = paper;
            }

            if (caps.CanDuplex)
            {
                DuplexBox.SelectedIndex = settings.Duplex switch
                {
                    Duplex.Vertical => 1,
                    Duplex.Horizontal => 2,
                    _ => 0,
                };
            }

            if (caps.SupportsColor)
            {
                ColorBox.SelectedIndex = page.Color ? 0 : 1;
            }

            if (Orientation != PrintOrientation.Auto)
            {
                OrientationBox.SelectedIndex = page.Landscape ? 2 : 1;
            }

            CopiesBox.Text = Math.Max(1, (int)settings.Copies).ToString(CultureInfo.CurrentCulture);
            CollateBox.IsChecked = settings.Collate;
        }
        finally
        {
            _applyingPrinter = false;
        }
    }

    private void OnPrintClick(object sender, RoutedEventArgs e)
    {
        _rebuildTimer.Stop();
        Rebuild(); // the plan of exactly these options
        if (!PrintButton.IsEnabled || CurrentPrinter is not { } printer || LoadedCapabilities is not { IsValid: true } caps)
        {
            return;
        }

        if (_status.TryGetValue(printer, out var status) && status.IsProblem)
        {
            var answer = MessageBox.Show(
                this,
                $"Der Drucker „{printer}“ meldet „{status.Text}“.\n\nDer Auftrag wird in die Warteschlange gestellt und gedruckt, sobald der Drucker bereit ist. Trotzdem drucken?",
                "Drucken",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        var result = CurrentSettings(caps);
        if (caps.Papers.Count > 0 && result.Paper is null)
        {
            MessageBox.Show(this, "Bitte ein Papierformat wählen, das der Drucker unterstützt.", "Drucken", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        StoreSettings(result);
        Result = result;
        ResultCapabilities = caps;
        DialogResult = true;
    }

    // ---------------------------------------------------------------- UI test hooks

    /// <summary>Sets the range text as if typed (UI test).</summary>
    internal void SetRangeForTest(string text)
    {
        CustomRangeRadio.IsChecked = true;
        RangeBox.Text = text;
        Rebuild();
    }

    /// <summary>Sets options directly and rebuilds at once (UI test).</summary>
    internal void SetOptionsForTest(int? copies = null, bool? collate = null, PageParity? parity = null, bool? reverse = null, PrintScaleMode? scale = null, bool? annotations = null, int? orientation = null, int? pagesPerSheet = null, bool? columns = null, bool? frames = null)
    {
        if (pagesPerSheet is { } n)
        {
            PagesPerSheetBox.SelectedIndex = Math.Max(0, NUpLayout.Supported.ToList().IndexOf(NUpLayout.Normalize(n)));
        }

        if (columns is { } byColumn)
        {
            NUpOrderBox.SelectedIndex = byColumn ? 1 : 0;
        }

        if (frames is { } f)
        {
            NUpFramesBox.IsChecked = f;
        }

        if (copies is { } c)
        {
            CopiesBox.Text = c.ToString(CultureInfo.CurrentCulture);
        }

        if (collate is { } col)
        {
            CollateBox.IsChecked = col;
        }

        if (parity is { } p)
        {
            ParityBox.SelectedIndex = (int)p;
        }

        if (reverse is { } r)
        {
            ReverseBox.IsChecked = r;
        }

        if (scale is { } s)
        {
            (s switch
            {
                PrintScaleMode.ShrinkOnly => ShrinkRadio,
                PrintScaleMode.ActualSize => ActualRadio,
                PrintScaleMode.Custom => CustomScaleRadio,
                _ => FitRadio,
            }).IsChecked = true;
        }

        if (annotations is { } a)
        {
            AnnotationsBox.IsChecked = a;
        }

        if (orientation is { } o)
        {
            OrientationBox.SelectedIndex = o;
        }

        _rebuildTimer.Stop();
        Rebuild();
    }

    internal void SelectPrinterForTest(string name)
    {
        if (PrinterBox.ItemsSource is IEnumerable<PrinterItem> items && items.FirstOrDefault(i => i.Name == name) is { } item)
        {
            PrinterBox.SelectedItem = item;
        }
    }

    internal void GoToSideForTest(int index) => GoToSide(index);

    /// <summary>Runs the "Drucken" button (UI test); returns the settings or null if printing was not possible.</summary>
    internal PrintJobSettings? ConfirmForTest()
    {
        OnPrintClick(this, new RoutedEventArgs());
        return Result;
    }

    internal bool IsDefaultPrinter(string name) => string.Equals(name, _defaultPrinter, StringComparison.OrdinalIgnoreCase);

    /// <summary>A printer in the list; the Windows default printer is marked.</summary>
    private sealed record PrinterItem(string Name, bool IsDefault)
    {
        public override string ToString() => IsDefault ? $"{Name} (Standard)" : Name;
    }
}
