using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfViewer.App.Theme;
using PdfViewer.Core.About;
using T = PdfViewer.App.Theme.DesignTokens;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Name, version and copyright of the running program (decision 105). Everything comes from the assembly attributes
/// that Directory.Build.props sets (Product, InformationalVersion without Git commit, Copyright); nothing is repeated
/// in code.
/// </summary>
internal static class AppInfo
{
    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    public static string Product => Assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "PDF-Viewer";

    public static ProductVersion Version => ProductVersion.Parse(
        Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        Assembly.GetName().Version);

    public static string Copyright => Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    /// <summary>The MIT license of the program, copied next to the EXE by the build.</summary>
    public static string LicensePath => Path.Combine(AppContext.BaseDirectory, "LICENSE");

    /// <summary>Overview of the components' licenses (PDFium, PDFiumCore, Windows SDK projection), copied next to the EXE.</summary>
    public static string ThirdPartyLicensesPath => Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-LICENSES.md");

    /// <summary>The original license texts of the components (decision 106), copied next to the EXE.</summary>
    public static string LicensesFolder => Path.Combine(AppContext.BaseDirectory, ThirdPartyLicenses.FolderName);
}

/// <summary>
/// "Über PDF-Viewer" (menu, decisions 105 and 106) in the common dialog layout: program icon, name, version,
/// copyright, and a license section with the MIT license of the program, the notices the licenses of some components require
/// (always visible), and "Lizenzen von Drittanbietern", which shows the original texts of the licenses folder next to
/// the EXE in <see cref="LicensesWindow"/>. "Schließen" is the default button, Esc closes too.
/// </summary>
internal sealed class AboutDialog : Window
{
    /// <summary>Size of the program icon in DIP.</summary>
    private const double IconSize = 64;

    private static ImageSource? _icon;

    private AboutDialog()
    {
        Title = "Über " + AppInfo.Product;
        SizeToContent = SizeToContent.WidthAndHeight;

        // Header: icon left, name, version and copyright right of it.
        var name = DialogLayout.Heading(AppInfo.Product);
        name.Margin = new Thickness(0, 0, 0, T.Space1);
        VersionText = new TextBlock { Text = AppInfo.Version.DisplayText };
        CopyrightText = new TextBlock { Text = AppInfo.Copyright, Margin = new Thickness(0, T.Space1, 0, 0) };
        CopyrightText.SetResourceReference(StyleProperty, "CaptionText");
        var facts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        facts.Children.Add(name);
        facts.Children.Add(VersionText);
        facts.Children.Add(CopyrightText);

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, T.Space6) };
        if (ProgramIcon() is { } icon)
        {
            var image = new Image { Source = icon, Width = IconSize, Height = IconSize, Margin = new Thickness(0, 0, T.Space4, 0), VerticalAlignment = VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(image, "Programmsymbol");
            DockPanel.SetDock(image, Dock.Left);
            header.Children.Add(image);
        }

        header.Children.Add(facts);

        // Licenses: the program's own (MIT) and the place for the components' licenses.
        var section = new TextBlock { Text = "Lizenzen", Margin = new Thickness(0, 0, 0, T.Space2) };
        section.SetResourceReference(StyleProperty, "SectionText");
        LicenseLink = Link("MIT-Lizenz", AppInfo.LicensePath);
        var own = DialogLayout.Text(string.Empty, T.Space2);
        own.Inlines.Add(new Run(AppInfo.Product + " ist freie Software unter der "));
        own.Inlines.Add(LicenseLink);
        own.Inlines.Add(new Run("."));
        ThirdPartyLink = LicensesLink("Lizenzen von Drittanbietern", AppInfo.LicensesFolder);
        var components = DialogLayout.Text("Verwendete Komponenten: PDFium (mit FreeType, libjpeg-turbo, libpng, zlib, Little-CMS, OpenJPEG und weiteren Bibliotheken), PDFiumCore, .NET, Velopack für Installer und Updates und die Windows-SDK-Projektion für die Texterkennung.", T.Space2);

        // Required by the licenses of FreeType, IJG, vbAccelerator and the Windows SDK: visible here, without opening a file.
        NoticeTexts = ThirdPartyLicenses.RequiredNotices.Select(n =>
        {
            var notice = new TextBlock { Text = n, Margin = new Thickness(0, 0, 0, T.Space1) };
            notice.SetResourceReference(StyleProperty, "CaptionText");
            return notice;
        }).ToList();

        var thirdParty = DialogLayout.Text(string.Empty, 0);
        thirdParty.Margin = new Thickness(0, T.Space1, 0, 0);
        thirdParty.Inlines.Add(ThirdPartyLink);

        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        body.Children.Add(header);
        body.Children.Add(section);
        body.Children.Add(own);
        body.Children.Add(components);
        foreach (var notice in NoticeTexts)
        {
            body.Children.Add(notice);
        }

        body.Children.Add(thirdParty);

        var close = DialogLayout.Button("Schließen", isDefault: true, isCancel: true);
        DialogLayout.Apply(this, null, body, close);
        Loaded += (_, _) => close.Focus();
    }

    /// <summary>Opens a license file; replaced in tests (no editor window there).</summary>
    internal static Action<string> FileOpener { get; set; } = OpenInEditor;

    /// <summary>Shows the license texts of a folder over the dialog; replaced in tests (no modal window there).</summary>
    internal static Action<Window, string> LicensesOpener { get; set; } = LicensesWindow.ShowFor;

    internal TextBlock VersionText { get; }

    /// <summary>The notices the licenses of some components require, in the order of <see cref="ThirdPartyLicenses.RequiredNotices"/>.</summary>
    internal IReadOnlyList<TextBlock> NoticeTexts { get; }

    internal TextBlock CopyrightText { get; }

    internal Hyperlink LicenseLink { get; }

    internal Hyperlink ThirdPartyLink { get; }

    /// <summary>Shows the dialog modally over <paramref name="owner"/>.</summary>
    public static void ShowFor(Window owner)
    {
        var dialog = new AboutDialog { Owner = owner };
        dialog.ShowDialog();
    }

    /// <summary>The dialog without showing it modally (UI test).</summary>
    internal static AboutDialog CreateForTest() => new();

    /// <summary>A link in the accent color that opens <paramref name="path"/>; disabled when the file is missing.</summary>
    private static Hyperlink Link(string text, string path)
    {
        var link = new Hyperlink(new Run(text)) { ToolTip = path };
        link.SetResourceReference(TextElement.ForegroundProperty, ThemeKeys.Accent);
        AutomationProperties.SetName(link, text);
        if (!File.Exists(path))
        {
            link.IsEnabled = false;
            link.ToolTip = "Datei fehlt: " + path;
        }

        link.Click += (_, _) => FileOpener(path);
        return link;
    }

    /// <summary>A link that shows the license texts of <paramref name="folder"/> in the app; disabled when the folder is missing.</summary>
    private Hyperlink LicensesLink(string text, string folder)
    {
        var link = new Hyperlink(new Run(text)) { ToolTip = "Originaltexte aus " + folder };
        link.SetResourceReference(TextElement.ForegroundProperty, ThemeKeys.Accent);
        AutomationProperties.SetName(link, text);
        if (!Directory.Exists(folder))
        {
            link.IsEnabled = false;
            link.ToolTip = "Ordner fehlt: " + folder;
        }

        link.Click += (_, _) => LicensesOpener(this, folder);
        return link;
    }

    /// <summary>Opens a text file in Notepad (part of Windows; an .md file may have no associated program at all).</summary>
    private static void OpenInEditor(string path)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { path }, UseShellExecute = false });
        }
        catch (Win32Exception ex)
        {
            AppLog.Warning(LogCategory.Exception, $"license file not opened: {ex.Message}");
        }
    }

    /// <summary>The program icon from the embedded AppIcon.ico, the frame that is sharp up to 200 % (128 px).</summary>
    private static ImageSource? ProgramIcon()
    {
        if (_icon is not null)
        {
            return _icon;
        }

        try
        {
            var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/PdfViewer;component/Assets/AppIcon.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var frames = decoder.Frames.OrderBy(f => f.PixelWidth).ToList();
            var frame = frames.FirstOrDefault(f => f.PixelWidth >= IconSize * 2) ?? frames.LastOrDefault();
            frame?.Freeze();
            _icon = frame;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException)
        {
            AppLog.Warning(LogCategory.Exception, $"program icon not loaded: {ex.Message}");
        }

        return _icon;
    }
}
