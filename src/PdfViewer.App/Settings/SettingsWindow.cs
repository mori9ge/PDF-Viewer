using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PdfViewer.App.Theme;
using PdfViewer.App.Updates;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Scrolling;
using PdfViewer.Core.Search;
using PdfViewer.Core.Settings;
using PdfViewer.Core.Theming;
using PdfViewer.Core.Updates;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App.Settings;

/// <summary>
/// The settings window (decision 63, redesigned in M7; built in code like the other dialogs): modal, centered on its owner,
/// fixed size, Esc or "Schließen" close it. Left the categories as a navigation list ("Allgemein", "Anzeige", "Suche",
/// "Links"; data-driven, see <see cref="Pages"/>), right the settings of the chosen one in cards: every option with a short
/// description below its name, on/off options as switches. Every change takes effect at once in all windows
/// (<see cref="SettingsService.NotifyChanged"/>); the file is written when the window closes. "Auf Standard zurücksetzen"
/// resets the shown category. The category chosen last opens next time.
/// </summary>
internal sealed class SettingsWindow : Window
{
    /// <summary>The categories in display order: key (stored), icon glyph, content builder. A new category is one entry here.</summary>
    private static readonly PageDefinition[] Pages =
    {
        new(SettingsPages.General, "\uE713", w => w.BuildGeneralPage()),
        new(SettingsPages.Display, "\uE7F4", w => w.BuildDisplayPage()),
        new(SettingsPages.Search, "\uE721", w => w.BuildSearchPage()),
        new(SettingsPages.Links, "\uE71B", w => w.BuildLinksPage()),
    };

    /// <summary>In the order of <see cref="AppearanceMode"/>.</summary>
    private static readonly string[] AppearanceNames = { "Wie Windows", "Hell", "Dunkel" };

    private static readonly string[] OpenTargetNames = { "Neuem Tab", "Neuem Fenster" };

    private static readonly string[] ThumbnailSizeNames = { "Klein", "Mittel", "Groß" };

    private readonly AppSettings _settings = SettingsService.Current;
    private readonly SettingsPageSelection _selection;
    private readonly ListBox _list;
    private readonly ContentControl _content = new() { Focusable = false };
    private readonly TextBlock _heading = new() { Margin = new Thickness(0, 0, 0, T.Space4) };
    private Button? _updateCheck;
    private TextBlock? _updateResult;

    private SettingsWindow()
    {
        Title = "Einstellungen";
        Width = 820;
        Height = 620;
        ThemeResources.ApplyWindow(this, ThemeKeys.Layer);
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        _selection = new SettingsPageSelection(Pages.Select(p => p.Key).ToList(), _settings.SettingsPage);
        _heading.SetResourceReference(TextBlock.FontSizeProperty, ThemeKeys.FontSizeTitle);
        _heading.FontWeight = FontWeights.SemiBold;

        _list = new ListBox
        {
            ItemsSource = Pages,
            SelectedIndex = _selection.Index,
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(0),
            ItemTemplate = PageItemTemplate(),
        };
        AutomationProperties.SetName(_list, "Kategorien");
        KeyboardNavigation.SetDirectionalNavigation(_list, KeyboardNavigationMode.Cycle);
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedIndex >= 0)
            {
                _selection.SelectAt(_list.SelectedIndex);
            }
        };
        _selection.Changed += (_, _) =>
        {
            _list.SelectedIndex = _selection.Index;
            ShowPage();
        };

        var navigation = new DockPanel { Margin = new Thickness(T.Space2, T.Space4, T.Space2, T.Space4) };
        var appTitle = new TextBlock { Text = "Einstellungen", FontWeight = FontWeights.SemiBold, Margin = new Thickness(T.Space3, 0, 0, T.Space3) };
        DockPanel.SetDock(appTitle, Dock.Top);
        navigation.Children.Add(appTitle);
        navigation.Children.Add(_list);

        var reset = DialogLayout.Button("Auf _Standard zurücksetzen");
        reset.ToolTip = "Setzt die Einstellungen dieser Kategorie auf ihre Standardwerte zurück";
        reset.Click += (_, _) => ResetCurrentPage();
        var close = DialogLayout.Button("Schließen", isDefault: true, isCancel: true);
        close.Click += (_, _) => Close();

        var scroller = new ScrollViewer
        {
            Content = _content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
            Padding = new Thickness(0, 0, T.Space4, 0),
        };
        var right = new DockPanel { Margin = new Thickness(T.Space6, T.Space6, T.Space2, 0) };
        DockPanel.SetDock(_heading, Dock.Top);
        right.Children.Add(_heading);
        right.Children.Add(scroller);

        var footer = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(reset, Dock.Left);
        footer.Children.Add(close);
        footer.Children.Add(reset);
        var footerBar = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(T.Space6, T.Space4, T.Space6, T.Space4), Child = footer };
        footerBar.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);
        footerBar.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Layer);

        // The page area is a white surface next to the navigation on the layer color.
        var page = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Child = right };
        page.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Chrome);
        page.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(page, 1);
        Grid.SetRow(footerBar, 1);
        Grid.SetColumnSpan(footerBar, 2);
        grid.Children.Add(navigation);
        grid.Children.Add(page);
        grid.Children.Add(footerBar);
        Content = grid;

        ShowPage();
        Loaded += (_, _) => UpdateCenter.Refresh += RefreshUpdateResult;
        Loaded += (_, _) => (_list.ItemContainerGenerator.ContainerFromIndex(_selection.Index) as ListBoxItem)?.Focus();
        Closed += (_, _) =>
        {
            UpdateCenter.Refresh -= RefreshUpdateResult;
            _settings.SettingsPage = _selection.Current;
            SettingsService.Save();
        };
    }

    /// <summary>Shows the window modally over <paramref name="owner"/>.</summary>
    public static void ShowFor(Window owner) => new SettingsWindow { Owner = owner }.ShowDialog();

    /// <summary>The window without showing it modally (UI test).</summary>
    internal static SettingsWindow CreateForTest() => new();

    /// <summary>The category shown (UI test).</summary>
    internal string CurrentPageForTest => _selection.Current;

    internal void SelectPageForTest(string key) => _selection.Select(key);

    /// <summary>The category keys in display order (UI test).</summary>
    internal static IReadOnlyList<string> PageKeysForTest => Pages.Select(p => p.Key).ToList();

    internal void ResetPageForTest() => ResetCurrentPage();

    private void ShowPage()
    {
        var page = Pages[_selection.Index];
        _heading.Text = page.Key;
        _content.Content = page.Build(this);
    }

    private void ResetCurrentPage()
    {
        _settings.ResetPage(_selection.Current);
        SettingsService.NotifyChanged();
        ShowPage();
    }

    private static void Apply() => SettingsService.NotifyChanged();

    // ---------------------------------------------------------------- "Allgemein"

    private StackPanel BuildGeneralPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Card(
            "Start",
            Switch(
                "Beim Start die zuletzt geöffneten Dateien _wieder öffnen",
                "Öffnet die Dateien des zuletzt geschlossenen Fensters in derselben Tab-Reihenfolge. Es werden nur die Dateipfade gemerkt, keine ungespeicherten Änderungen; nicht mehr vorhandene Dateien werden übersprungen.",
                _settings.RestoreOpenFiles,
                v => _settings.RestoreOpenFiles = v)));
        panel.Children.Add(Card(
            "Speichern",
            Switch(
                "Formular beim Speichern _flachklopfen",
                "Die Werte werden in die Seiten eingebrannt, die Felder verschwinden. Aus: Das Formular bleibt ausfüllbar, außer wenn Seiten aus mehreren Formularen, doppelte Formularseiten oder fehlende Seiten mit Feldern das verhindern.",
                _settings.FlattenFormsOnSave,
                v => _settings.FlattenFormsOnSave = v)));
        panel.Children.Add(Card(
            "Kommentare",
            TextField("_Name in Kommentaren", _settings.CommentAuthor, CommentByline.MaxNameLength, v => _settings.CommentAuthor = CommentByline.NormalizeName(v)),
            Description("Steht über Ihren neuen Kommentaren und wird mit ihnen in der PDF gespeichert; wer die Datei bekommt, kann ihn lesen. Leer: Kommentare ohne Namen.")));
        panel.Children.Add(Card(
            "Updates",
            Switch(
                "Automatisch nach _Updates suchen",
                "Sucht im Hintergrund bei GitHub nach einer neuen Version und lädt sie herunter. Installiert wird sie erst beim Beenden oder auf Wunsch, nie während der Arbeit. Gilt für die mit dem Setup installierte Version.",
                _settings.CheckForUpdates,
                v => _settings.CheckForUpdates = v),
            UpdateCheckRow()));
        panel.Children.Add(Card(
            "Drucken",
            Description("Drucker, Papier, Skalierung, Ausrichtung, Seiten pro Blatt, Anmerkungen und „Als Bild drucken“ wählt der Druckdialog (Strg+P); er merkt sich die zuletzt benutzten Werte, Papier, Duplex und Farbe pro Drucker.", top: 0)));
        return panel;
    }

    /// <summary>
    /// "Jetzt nach Updates suchen" (decision 151): works with the automatic check switched off too; the result stands next
    /// to the button and follows the service while the window is open.
    /// </summary>
    private DockPanel UpdateCheckRow()
    {
        _updateCheck = DialogLayout.Button("_Jetzt nach Updates suchen");
        _updateCheck.Click += (_, _) => UpdateCenter.Service.CheckNowAsync().Forget("check for updates");
        _updateResult = Description(string.Empty, top: 0);
        _updateResult.Margin = new Thickness(T.Space3, 0, 0, 0);
        _updateResult.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_updateResult, AutomationLiveSetting.Polite);
        var row = new DockPanel { Margin = new Thickness(0, T.Space2, 0, 0) };
        DockPanel.SetDock(_updateCheck, Dock.Left);
        row.Children.Add(_updateCheck);
        row.Children.Add(_updateResult);
        RefreshUpdateResult(this, EventArgs.Empty);
        return row;
    }

    private void RefreshUpdateResult(object? sender, EventArgs e)
    {
        if (_updateCheck is null || _updateResult is null)
        {
            return;
        }

        var service = UpdateCenter.Service;
        _updateCheck.IsEnabled = service.Installed && service.Status.Phase == UpdatePhase.Idle;
        _updateResult.Text = service.Status.SettingsText(service.Installed);
    }

    /// <summary>The update row: whether the button works, and the text next to it (tests).</summary>
    internal (bool Enabled, string Text) UpdateRowForTest => (_updateCheck?.IsEnabled == true, _updateResult?.Text ?? string.Empty);

    // ---------------------------------------------------------------- "Anzeige"

    private StackPanel BuildDisplayPage()
    {
        var panel = new StackPanel();
        var docking = Description("Tabs und Fenster: Einen Tab aus der Leiste ziehen öffnet ihn in einem eigenen Fenster. Ein ganzes Fenster an der Titelleiste auf die Tab-Leiste eines anderen Fensters ziehen und dort loslassen übernimmt alle seine Tabs; Strg beim Loslassen verhindert das, Esc bricht ab.");
        docking.ToolTip = "Andocken: Maßgeblich ist der Mauszeiger über der Tab-Leiste (Einfügemarke mit Platzhalter, das Fenster wird halbtransparent). Strg gedrückt halten beim Loslassen verhindert das Zusammenführen. Während ein Dokument des Fensters gespeichert, exportiert oder gedruckt wird, ist Andocken gesperrt.";
        panel.Children.Add(Card(
            "Erscheinungsbild",
            Choice("_Farben der Oberfläche", AppearanceNames, (int)_settings.Appearance, i => _settings.Appearance = (AppearanceMode)i),
            Description("Gilt sofort in allen Fenstern. „Wie Windows“ folgt dem App-Modus von Windows, auch wenn er sich ändert. PDF-Seiten, Miniaturen und Ausdrucke bleiben unverändert. Ein Kontrastdesign von Windows hat immer Vorrang.")));

        panel.Children.Add(Card(
            "Öffnen",
            Choice("_Wenn bereits eine PDF geöffnet ist, neue PDF öffnen in", OpenTargetNames, (int)_settings.OpenNewDocumentsIn, i => _settings.OpenNewDocumentsIn = (OpenTarget)i),
            docking));

        panel.Children.Add(Card(
            "Scrollen mit dem Mausrad",
            SpeedSlider("_Hauptansicht", _settings.MainScrollSpeedPercent, v => _settings.MainScrollSpeedPercent = v),
            SpeedSlider("Seiten_leiste", _settings.SidebarScrollSpeedPercent, v => _settings.SidebarScrollSpeedPercent = v),
            Description("Umschalt+Mausrad scrollt die Hauptansicht waagerecht (in der Leiste dreimal so weit), Strg+Mausrad zoomt. Gleicher Faktor auch für waagerechtes Scrollen (Touchpad, Kipprad)."),
            Divider(),
            Switch("We_iches Scrollen", "Kurze Animation pro Raste statt eines Sprungs.", _settings.SmoothScrolling, v => _settings.SmoothScrolling = v)));

        panel.Children.Add(Card(
            "Formulare",
            Switch("Formularfelder _hervorheben", "Ausfüllbare Felder bekommen einen hellblauen Hintergrund.", _settings.HighlightFormFields, v => _settings.HighlightFormFields = v)));

        panel.Children.Add(Card(
            "Seitenleiste",
            Choice("_Vorschaugröße der Seitenleiste", ThumbnailSizeNames, _settings.ThumbnailSize, i => _settings.ThumbnailSize = i),
            Description("Miniaturen oder Inhaltsverzeichnis wählt der Umschalter oben in der Seitenleiste oder Menü → Anzeige.")));
        return panel;
    }

    // ---------------------------------------------------------------- "Suche"

    private StackPanel BuildSearchPage()
    {
        var panel = new StackPanel();
        var caution = Description("Vertraulich: Der Index enthält den Text der geöffneten Dokumente lesbar (komprimiert, nicht verschlüsselt) unter %LOCALAPPDATA%\\PdfViewer\\SearchIndex. Ausschalten löscht alle gespeicherten Indexdateien. Für passwortgeschützte Dateien wird nie ein Index gespeichert.");
        caution.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Caution);
        panel.Children.Add(Card(
            "Suchindex",
            Switch(
                "Such_index auf der Festplatte zwischenspeichern",
                "Beim erneuten Öffnen einer unveränderten Datei ist die Suche sofort vollständig, auch bei großen Dokumenten und Scans mit Texterkennung.",
                _settings.CacheSearchIndex,
                v =>
                {
                    _settings.CacheSearchIndex = v;
                    if (!v)
                    {
                        BackgroundTasks.Run(() => new SearchIndexStore(SearchIndexStore.DefaultFolder).Clear(), "delete stored search index"); // nothing of the texts stays behind
                    }
                }),
            caution));
        return panel;
    }

    // ---------------------------------------------------------------- "Links"

    private StackPanel BuildLinksPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Card(
            "Links in Dokumenten",
            Switch(
                "Vor dem Öffnen von _Links nachfragen",
                "Zeigt vor jedem Link die vollständige Adresse und fragt, ob sie im Standardbrowser geöffnet werden soll. Wurde die Frage im Link-Dialog mit „Nicht mehr fragen“ abgeschaltet, wird sie hier wieder eingeschaltet.",
                _settings.ConfirmBeforeOpeningLinks,
                v => _settings.ConfirmBeforeOpeningLinks = v),
            Description("Geöffnet werden nur Adressen mit http und https, andere Linktypen (z. B. javascript:, file:, mailto:) nie. Adressen mit Benutzerangaben oder internationalen Zeichen und im Text ergänzte „www.“-Adressen werden immer nachgefragt.")));
        return panel;
    }

    // ---------------------------------------------------------------- building blocks

    /// <summary>A card: title and the options of one group, with even spacing.</summary>
    private static Border Card(string title, params UIElement[] rows)
    {
        var panel = new StackPanel();
        var heading = new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, T.Space2) };
        heading.SetResourceReference(StyleProperty, "SectionText");
        panel.Children.Add(heading);
        foreach (var row in rows)
        {
            panel.Children.Add(row);
        }

        var card = new Border { Child = panel, Margin = new Thickness(0, 0, 0, T.Space3) };
        card.SetResourceReference(StyleProperty, "Card");
        return card;
    }

    private static TextBlock Description(string text, double top = T.Space1)
    {
        var description = new TextBlock { Text = text, Margin = new Thickness(0, top, 0, 0) };
        description.SetResourceReference(StyleProperty, "CaptionText");
        return description;
    }

    private static Border Divider()
    {
        var line = new Border { Height = 1, Margin = new Thickness(0, T.Space3, 0, T.Space2) };
        line.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Divider);
        return line;
    }

    /// <summary>An on/off option as a switch: its name and below it a short description; the switch at the right.</summary>
    private static CheckBox Switch(string text, string description, bool value, Action<bool> store)
    {
        var label = new StackPanel();
        label.Children.Add(new AccessText { Text = text, TextWrapping = TextWrapping.Wrap });
        label.Children.Add(Description(description, top: 2));
        var box = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, T.Space1, 0, T.Space1) };
        box.SetResourceReference(StyleProperty, "ToggleSwitch");
        AutomationProperties.SetName(box, text.Replace("_", string.Empty, StringComparison.Ordinal));
        AutomationProperties.SetHelpText(box, description);
        box.Click += (_, _) =>
        {
            store(box.IsChecked == true);
            Apply();
        };
        return box;
    }

    private static DockPanel TextField(string label, string value, int maxLength, Action<string> store)
    {
        var box = new TextBox { Text = value, MaxLength = maxLength, Width = 240, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, label.Replace("_", string.Empty, StringComparison.Ordinal));
        box.TextChanged += (_, _) =>
        {
            store(box.Text);
            Apply();
        };
        var row = new DockPanel { Margin = new Thickness(0, T.Space1, 0, T.Space1) };
        var caption = new Label { Content = new AccessText { Text = label, TextWrapping = TextWrapping.Wrap }, Target = box, Padding = new Thickness(0, 0, T.Space4, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(box, Dock.Right);
        row.Children.Add(box);
        row.Children.Add(caption);
        return row;
    }

    private static DockPanel Choice(string label, string[] options, int selected, Action<int> store)
    {
        var combo = new ComboBox { ItemsSource = options, SelectedIndex = Math.Clamp(selected, 0, options.Length - 1), MinWidth = 180, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(combo, label.Replace("_", string.Empty, StringComparison.Ordinal));
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
            {
                store(combo.SelectedIndex);
                Apply();
            }
        };
        var row = new DockPanel { Margin = new Thickness(0, T.Space1, 0, T.Space1) };
        var caption = new Label { Content = new AccessText { Text = label, TextWrapping = TextWrapping.Wrap }, Target = combo, Padding = new Thickness(0, 0, T.Space4, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(combo, Dock.Right);
        row.Children.Add(combo);
        row.Children.Add(caption);
        return row;
    }

    private static DockPanel SpeedSlider(string label, double value, Action<double> store)
    {
        var valueText = new TextBlock { Width = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = ScrollSpeedCalculator.MinPercent,
            Maximum = ScrollSpeedCalculator.MaxPercent,
            SmallChange = 5,
            LargeChange = 25,
            Value = ScrollSpeedCalculator.ClampPercent(value),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "25 bis 300 %, Standard 100 %",
        };
        AutomationProperties.SetName(slider, label.Replace("_", string.Empty, StringComparison.Ordinal));
        void Show() => valueText.Text = (Math.Round(slider.Value / 5) * 5).ToString("0", CultureInfo.CurrentCulture) + " %";
        slider.ValueChanged += (_, _) =>
        {
            Show();
            store(Math.Round(slider.Value / 5) * 5);
            Apply();
        };
        Show();

        var row = new DockPanel { Margin = new Thickness(0, 0, 0, T.Space1) };
        var caption = new Label { Content = label, Target = slider, Width = 120, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left);
        DockPanel.SetDock(valueText, Dock.Right);
        row.Children.Add(caption);
        row.Children.Add(valueText);
        row.Children.Add(slider);
        return row;
    }

    private static DataTemplate PageItemTemplate()
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        panel.SetValue(MarginProperty, new Thickness(4, 2, 4, 2));
        var icon = new FrameworkElementFactory(typeof(TextBlock));
        icon.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PageDefinition.Glyph)));
        icon.SetResourceReference(TextBlock.FontFamilyProperty, ThemeKeys.IconFont);
        icon.SetResourceReference(TextBlock.FontSizeProperty, ThemeKeys.IconSize);
        icon.SetValue(TextBlock.MarginProperty, new Thickness(0, 0, 12, 0));
        icon.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        var title = new FrameworkElementFactory(typeof(TextBlock));
        title.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(PageDefinition.Key)));
        title.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        panel.AppendChild(icon);
        panel.AppendChild(title);
        return new DataTemplate { VisualTree = panel };
    }

    /// <summary>One category: key (also its title), icon, content.</summary>
    internal sealed record PageDefinition(string Key, string Glyph, Func<SettingsWindow, FrameworkElement> Build)
    {
        public override string ToString() => Key;
    }
}
