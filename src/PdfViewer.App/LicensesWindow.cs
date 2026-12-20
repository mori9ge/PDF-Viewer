using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using PdfViewer.App.Theme;
using PdfViewer.Core.About;
using T = PdfViewer.App.Theme.DesignTokens;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// "Lizenzen von Drittanbietern" (decision 106), opened from "Über PDF-Viewer": left the shipped license files grouped
/// as <see cref="ThirdPartyLicenses.Files"/> lists them, right the chosen text unchanged in a fixed-width font (several
/// texts are laid out with spaces). The files are read from the licenses folder next to the EXE in the background; the
/// Windows SDK license is published as RTF and shown as its plain text. "Lizenzordner öffnen" shows the folder in
/// Explorer, "Schließen" or Esc closes.
/// </summary>
internal sealed class LicensesWindow : Window
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
    private readonly ListBox _list;
    private readonly TextBlock _heading = new() { Margin = new Thickness(0, 0, 0, T.Space1), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _facts = new() { Margin = new Thickness(0, 0, 0, T.Space3) };
    private Task _loading = Task.CompletedTask;
    private int _loadVersion;

    private LicensesWindow(string folder, string? selectPath = null)
    {
        Folder = folder;
        Title = "Lizenzen von Drittanbietern";
        Width = 920;
        Height = 640;
        MinWidth = 640;
        MinHeight = 420;
        ThemeResources.ApplyWindow(this, ThemeKeys.Layer);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        _heading.SetResourceReference(StyleProperty, "TitleText");
        _facts.SetResourceReference(StyleProperty, "CaptionText");

        var view = new ListCollectionView(ThirdPartyLicenses.Files.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LicenseFile.Group)));
        _list = new ListBox
        {
            ItemsSource = view,
            ItemTemplate = ItemTemplate(),
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(0),
        };
        _list.GroupStyle.Add(new GroupStyle { HeaderTemplate = GroupHeaderTemplate() });
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(_list, "Komponenten");
        _list.SelectionChanged += (_, _) => _loading = ShowSelectedAsync();

        TextView = new TextBox
        {
            IsReadOnly = true,
            IsUndoEnabled = false,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        TextView.SetResourceReference(FontFamilyProperty, ThemeKeys.MonoFont);
        TextView.SetResourceReference(FontSizeProperty, ThemeKeys.FontSizeCaption);
        AutomationProperties.SetName(TextView, "Lizenztext");

        var navigation = new DockPanel { Margin = new Thickness(T.Space2, T.Space4, T.Space2, T.Space4) };
        var navigationTitle = new TextBlock { Text = "Komponenten", FontWeight = FontWeights.SemiBold, Margin = new Thickness(T.Space3, 0, 0, T.Space2) };
        DockPanel.SetDock(navigationTitle, Dock.Top);
        navigation.Children.Add(navigationTitle);
        navigation.Children.Add(_list);

        var right = new DockPanel { Margin = new Thickness(T.Space6, T.Space6, T.Space6, T.Space4) };
        DockPanel.SetDock(_heading, Dock.Top);
        DockPanel.SetDock(_facts, Dock.Top);
        right.Children.Add(_heading);
        right.Children.Add(_facts);
        right.Children.Add(TextView);

        var page = new Border { BorderThickness = new Thickness(1, 0, 0, 0), Child = right };
        page.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Chrome);
        page.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);

        FolderButton = DialogLayout.Button("Lizenz_ordner öffnen");
        FolderButton.ToolTip = Folder;
        FolderButton.IsEnabled = Directory.Exists(Folder);
        FolderButton.Click += (_, _) => FolderOpener(Folder);
        var close = DialogLayout.Button("Schließen", isDefault: true, isCancel: true);
        close.Click += (_, _) => Close();
        var footer = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(FolderButton, Dock.Left);
        footer.Children.Add(close);
        footer.Children.Add(FolderButton);
        var footerBar = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(T.Space6, T.Space4, T.Space6, T.Space4), Child = footer };
        footerBar.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);
        footerBar.SetResourceReference(Border.BackgroundProperty, ThemeKeys.Layer);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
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

        _list.SelectedIndex = Math.Max(0, ThirdPartyLicenses.Files.ToList().FindIndex(f => f.Path == selectPath));
        Loaded += (_, _) => (_list.ItemContainerGenerator.ContainerFromIndex(_list.SelectedIndex) as ListBoxItem)?.Focus();
    }

    /// <summary>Shows the folder in Explorer; replaced in tests (no Explorer window there).</summary>
    internal static Action<string> FolderOpener { get; set; } = OpenFolder;

    /// <summary>The licenses folder the texts are read from (next to the EXE).</summary>
    internal string Folder { get; }

    /// <summary>The text of the chosen license (read-only).</summary>
    internal TextBox TextView { get; }

    internal Button FolderButton { get; }

    /// <summary>The license shown.</summary>
    internal LicenseFile? Selected => _list.SelectedItem as LicenseFile;

    /// <summary>Component names in list order (UI test, integration tests).</summary>
    internal IReadOnlyList<string> ComponentsForTest => _list.Items.OfType<LicenseFile>().Select(f => f.Component).ToList();

    /// <summary>Shows the window modally over <paramref name="owner"/>.</summary>
    public static void ShowFor(Window owner, string folder) => new LicensesWindow(folder) { Owner = owner }.ShowDialog();

    /// <summary>Shows the window modally over <paramref name="owner"/> with the file at <paramref name="selectPath"/> chosen.</summary>
    public static void ShowFor(Window owner, string folder, string selectPath) => new LicensesWindow(folder, selectPath) { Owner = owner }.ShowDialog();

    /// <summary>The window without showing it modally (UI test, integration tests).</summary>
    internal static LicensesWindow CreateForTest(string folder, string? selectPath = null) => new(folder, selectPath);

    /// <summary>Selects the file with <paramref name="path"/> (below the folder) and waits until its text is shown.</summary>
    internal async Task SelectForTestAsync(string path)
    {
        _list.SelectedItem = ThirdPartyLicenses.Files.Single(f => f.Path == path);
        await _loading;
    }

    /// <summary>Waits until the text of the current selection is shown.</summary>
    internal Task WhenLoadedAsync() => _loading;

    private async Task ShowSelectedAsync()
    {
        if (_list.SelectedItem is not LicenseFile file)
        {
            return;
        }

        var version = ++_loadVersion;
        _heading.Text = file.Component;
        _facts.Text = $"Version {file.Version}  ·  {file.License}  ·  {ThirdPartyLicenses.FolderName}/{file.Path}";
        var text = await LoadTextAsync(file);
        if (version == _loadVersion)
        {
            TextView.Text = text;
            TextView.ScrollToHome();
        }
    }

    private async Task<string> LoadTextAsync(LicenseFile file)
    {
        if (_texts.TryGetValue(file.Path, out var cached))
        {
            return cached;
        }

        var path = Path.Combine(Folder, file.Path.Replace('/', Path.DirectorySeparatorChar));
        var rich = ThirdPartyLicenses.IsRichText(file);

        // Expected failures (file missing) are no exceptions in the worker (decision 96).
        var (bytes, text) = await Task.Run(() =>
        {
            if (!File.Exists(path))
            {
                return ((byte[]?)null, (string?)null);
            }

            var data = File.ReadAllBytes(path);
            return rich ? (data, null) : (null, ThirdPartyLicenses.Decode(data));
        });

        if (bytes is null && text is null)
        {
            return $"Die Datei fehlt: {path}";
        }

        text ??= RichTextToPlain(bytes!);
        _texts[file.Path] = text;
        return text;
    }

    /// <summary>Plain text of an RTF document (WPF's RTF reader, on the UI thread: a FlowDocument is a UI object).</summary>
    private static string RichTextToPlain(byte[] bytes)
    {
        try
        {
            var document = new FlowDocument();
            using var stream = new MemoryStream(bytes);
            new TextRange(document.ContentStart, document.ContentEnd).Load(stream, DataFormats.Rtf);
            return new TextRange(document.ContentStart, document.ContentEnd).Text;
        }
        catch (ArgumentException ex)
        {
            return $"Der Text lässt sich nicht anzeigen ({ex.Message}). Die Datei liegt im Lizenzordner.";
        }
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false });
        }
        catch (Win32Exception ex)
        {
            AppLog.Warning(LogCategory.Exception, $"licenses folder not opened: {ex.Message}");
        }
    }

    private static DataTemplate ItemTemplate()
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(MarginProperty, new Thickness(4, 3, 4, 3));
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(LicenseFile.Component)));
        name.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        var license = new FrameworkElementFactory(typeof(TextBlock));
        license.SetBinding(TextBlock.TextProperty, new Binding(nameof(LicenseFile.License)));
        license.SetResourceReference(StyleProperty, "CaptionText");
        panel.AppendChild(name);
        panel.AppendChild(license);
        return new DataTemplate { VisualTree = panel };
    }

    private static DataTemplate GroupHeaderTemplate()
    {
        var header = new FrameworkElementFactory(typeof(TextBlock));
        header.SetBinding(TextBlock.TextProperty, new Binding(nameof(CollectionViewGroup.Name)));
        header.SetResourceReference(StyleProperty, "SectionText");
        header.SetValue(MarginProperty, new Thickness(T.Space3, T.Space3, 0, T.Space1));
        return new DataTemplate { VisualTree = header };
    }
}
