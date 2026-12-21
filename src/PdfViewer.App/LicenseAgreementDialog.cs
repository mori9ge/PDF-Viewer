using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using PdfViewer.App.Theme;
using PdfViewer.Core.About;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App;

/// <summary>
/// The consent to the license terms at the first start (decision 156): the terms of <see cref="LicenseAgreement"/> in a
/// scrollable text, a link to the full Microsoft terms of the Windows SDK, and a check box the user must tick before
/// "Zustimmen und starten" is enabled. "Ablehnen und beenden", Esc and the close button decline; the program then ends
/// without a window. Shown before the main window, so it has no owner and appears in the taskbar.
/// </summary>
internal sealed class LicenseAgreementDialog : Window
{
    /// <summary>Width of the terms text (wider than the usual dialog body: it is a long text).</summary>
    private const double TermsWidth = 560;

    /// <summary>Height of the scrollable terms text.</summary>
    private const double TermsHeight = 320;

    private bool _accepted;
    private bool _modal;

    private LicenseAgreementDialog()
    {
        Title = LicenseAgreement.Title + " – " + AppInfo.Product;
        SizeToContent = SizeToContent.WidthAndHeight;

        var intro = Paragraph(LicenseAgreement.Introduction, T.Space1);
        var copyright = Paragraph(AppInfo.Copyright, T.Space3);
        copyright.SetResourceReference(StyleProperty, "CaptionText");

        TermsView = new TextBox
        {
            Text = LicenseAgreement.Text,
            IsReadOnly = true,
            IsUndoEnabled = false,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalContentAlignment = VerticalAlignment.Top,
            Width = TermsWidth,
            Height = TermsHeight,
            Margin = new Thickness(0, 0, 0, T.Space2),
        };
        AutomationProperties.SetName(TermsView, "Lizenzbedingungen");

        MicrosoftTermsLink = new Hyperlink(new Run(LicenseAgreement.MicrosoftTermsLink)) { ToolTip = "Originaltext aus " + AppInfo.LicensesFolder };
        MicrosoftTermsLink.SetResourceReference(TextElement.ForegroundProperty, ThemeKeys.Accent);
        AutomationProperties.SetName(MicrosoftTermsLink, LicenseAgreement.MicrosoftTermsLink);
        if (!Directory.Exists(AppInfo.LicensesFolder))
        {
            MicrosoftTermsLink.IsEnabled = false;
            MicrosoftTermsLink.ToolTip = "Ordner fehlt: " + AppInfo.LicensesFolder;
        }

        MicrosoftTermsLink.Click += (_, _) => TermsOpener(this, AppInfo.LicensesFolder, LicenseAgreement.MicrosoftTermsPath);
        var links = Paragraph(string.Empty, T.Space4);
        links.Inlines.Add(MicrosoftTermsLink);

        ConsentBox = new CheckBox { Content = LicenseAgreement.ConsentLabel };
        AutomationProperties.SetName(ConsentBox, LicenseAgreement.ConsentLabel);

        AcceptButton = DialogLayout.Button(LicenseAgreement.AcceptButton, isDefault: true);
        AcceptButton.IsEnabled = false;
        AcceptButton.Click += (_, _) => Accept();
        var decline = DialogLayout.Button(LicenseAgreement.DeclineButton, isCancel: true);
        ConsentBox.Checked += (_, _) => AcceptButton.IsEnabled = true;
        ConsentBox.Unchecked += (_, _) => AcceptButton.IsEnabled = false;

        var body = new StackPanel { MaxWidth = TermsWidth };
        body.Children.Add(intro);
        body.Children.Add(copyright);
        body.Children.Add(TermsView);
        body.Children.Add(links);
        body.Children.Add(ConsentBox);

        DialogLayout.Apply(this, LicenseAgreement.Title, body, AcceptButton, decline);

        // No main window yet: in the middle of the screen and in the taskbar, so it cannot get lost behind other windows.
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Loaded += (_, _) => ConsentBox.Focus();
    }

    /// <summary>Shows the Microsoft terms over the dialog; replaced in tests (no modal window there).</summary>
    internal static Action<Window, string, string> TermsOpener { get; set; } = LicensesWindow.ShowFor;

    /// <summary>The terms (read-only).</summary>
    internal TextBox TermsView { get; }

    internal CheckBox ConsentBox { get; }

    internal Button AcceptButton { get; }

    internal Hyperlink MicrosoftTermsLink { get; }

    /// <summary>True after "Zustimmen und starten".</summary>
    internal bool Accepted => _accepted;

    /// <summary>Asks modally; true only when the user ticked the check box and chose "Zustimmen und starten".</summary>
    public static bool Ask()
    {
        var dialog = new LicenseAgreementDialog { _modal = true };
        dialog.ShowDialog();
        return dialog._accepted;
    }

    /// <summary>The dialog without showing it modally (UI test, integration tests).</summary>
    internal static LicenseAgreementDialog CreateForTest() => new();

    private void Accept()
    {
        // The button is disabled without the tick; checked here again, so no other path counts as consent.
        if (ConsentBox.IsChecked != true)
        {
            return;
        }

        _accepted = true;
        if (_modal)
        {
            DialogResult = true;
        }
        else
        {
            Close(); // shown without ShowDialog (tests)
        }
    }

    private static TextBlock Paragraph(string text, double bottom) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = TermsWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, bottom) };
}
