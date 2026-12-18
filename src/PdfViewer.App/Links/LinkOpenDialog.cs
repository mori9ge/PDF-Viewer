using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using PdfViewer.App.Theme;
using PdfViewer.Core.Links;

namespace PdfViewer.App.Links;

/// <summary>Answer of <see cref="LinkOpenDialog"/>.</summary>
/// <param name="Confirmed">"Öffnen" was chosen (Enter); false for "Abbrechen", Esc or closing the window.</param>
/// <param name="DontAskAgain">State of "Nicht mehr fragen" when the dialog closed (counts only if confirmed).</param>
internal readonly record struct LinkDialogAnswer(bool Confirmed, bool DontAskAgain);

/// <summary>
/// "Möchten Sie diesen Link öffnen?" (J4.4; built in code like the other dialogs): the full address, selectable, with the
/// host in bold on a light background, the policy's warnings (user information, international host with Punycode, the
/// "https://" completed for "www."), the checkbox "Nicht mehr fragen" (only while the question is switched on), "Öffnen"
/// (default button) and "Abbrechen" (Esc). Modal over its window.
/// </summary>
internal sealed class LinkOpenDialog : Window
{
    private readonly CheckBox? _dontAsk;
    private bool _confirmed;

    private LinkOpenDialog(LinkCheck check, bool offerDontAsk)
    {
        Title = "Link öffnen";
        Width = 560;
        SizeToContent = SizeToContent.Height;

        // M7: the dialog layout of all dialogs (heading, address, warnings, footer with the primary button).
        var panel = new StackPanel();
        AddressBox = CreateAddressBox(check);
        panel.Children.Add(AddressBox);

        foreach (var warning in Warnings(check))
        {
            panel.Children.Add(Notice(warning));
        }

        if (offerDontAsk)
        {
            _dontAsk = new CheckBox
            {
                Content = new AccessText { Text = "_Nicht mehr fragen" },
                Margin = new Thickness(0, 12, 0, 0),
                ToolTip = "Links mit http oder https öffnen sich danach ohne diese Frage. Wieder einschalten: Einstellungen → Links.",
            };
            panel.Children.Add(_dontAsk);
        }

        var open = DialogLayout.Button("Ö_ffnen", isDefault: true);
        open.Click += (_, _) =>
        {
            _confirmed = true;
            DialogResult = true;
        };
        var cancel = DialogLayout.Button("Abbrechen", isCancel: true);
        DialogLayout.Apply(this, "Möchten Sie diesen Link öffnen?", panel, open, cancel);
        OpenButton = open;
        Loaded += (_, _) => open.Focus();
    }

    /// <summary>The selectable address (UI test, accessibility).</summary>
    internal RichTextBox AddressBox { get; }

    internal Button OpenButton { get; }

    /// <summary>Shows the dialog modally over <paramref name="owner"/>.</summary>
    public static LinkDialogAnswer Ask(Window owner, LinkCheck check, bool offerDontAsk)
    {
        var dialog = new LinkOpenDialog(check, offerDontAsk) { Owner = owner };
        dialog.ShowDialog();
        return dialog.Answer;
    }

    /// <summary>The dialog without showing it modally (scripted UI test: screenshot, no real choice).</summary>
    internal static LinkOpenDialog CreateForTest(LinkCheck check, bool offerDontAsk) => new(check, offerDontAsk);

    /// <summary>The answer as the dialog stands (also while open: UI test).</summary>
    internal LinkDialogAnswer Answer => new(_confirmed, _dontAsk?.IsChecked == true);

    /// <summary>Checks "Nicht mehr fragen" (UI test).</summary>
    internal void SetDontAskForTest(bool value)
    {
        if (_dontAsk is not null)
        {
            _dontAsk.IsChecked = value;
        }
    }

    /// <summary>The address as plain text, exactly what is opened (UI test).</summary>
    internal string AddressTextForTest => new TextRange(AddressBox.Document.ContentStart, AddressBox.Document.ContentEnd).Text.TrimEnd('\r', '\n');

    /// <summary>The address, read-only but selectable (copy with Ctrl+C), the host highlighted, long addresses wrapped and scrollable.</summary>
    private static RichTextBox CreateAddressBox(LinkCheck check)
    {
        var (before, host, after) = check.SplitAddress();
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        paragraph.Inlines.Add(new Run(before));
        var hostRun = new Run(host) { FontWeight = FontWeights.Bold };
        hostRun.SetResourceReference(TextElement.BackgroundProperty, ThemeKeys.CautionBackground);
        hostRun.SetResourceReference(TextElement.ForegroundProperty, ThemeKeys.TextPrimary);
        paragraph.Inlines.Add(hostRun);
        paragraph.Inlines.Add(new Run(after));

        var box = new RichTextBox
        {
            Document = new FlowDocument(paragraph) { PagePadding = new Thickness(2), FontFamily = new FontFamily("Consolas, Courier New") },
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            MaxHeight = 140,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(4),
        };
        AutomationProperties.SetName(box, "Adresse des Links");
        return box;
    }

    /// <summary>The policy's warnings in German, in display order.</summary>
    internal static IReadOnlyList<string> Warnings(LinkCheck check)
    {
        var list = new List<string>();
        if ((check.Warnings & LinkWarnings.UserInfo) != 0 && check.Uri is { } uri)
        {
            list.Add($"Die Adresse enthält Benutzerangaben („{uri.UserInfo}@“). Der Link führt zu „{check.Host}“, nicht zu dem Teil vor dem @.");
        }

        if ((check.Warnings & LinkWarnings.InternationalHost) != 0)
        {
            var forms = check.UnicodeHost is { } unicode && unicode != check.Host
                ? $"Unicode: {unicode}, Punycode: {check.PunycodeHost}"
                : $"Punycode: {check.PunycodeHost}";
            list.Add($"Der Hostname enthält internationale Zeichen und kann mit ähnlich aussehenden Adressen verwechselt werden ({forms}).");
        }

        if (check.WasNormalized)
        {
            list.Add("Die Adresse stand ohne „https://“ im Text und wurde ergänzt.");
        }

        return list;
    }

    /// <summary>A warning as a card in the caution color, with icon (M7).</summary>
    private static Border Notice(string text)
    {
        var icon = new TextBlock
        {
            Text = "\uE7BA", // Warning
            FontSize = 16,
            Margin = new Thickness(0, 1, 12, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, ThemeKeys.IconFont);
        icon.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Caution);
        var message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        row.Children.Add(message);
        var card = new Border { Child = row, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 8, 0, 0), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, ThemeKeys.CautionBackground);
        card.SetResourceReference(Border.BorderBrushProperty, ThemeKeys.Divider);
        card.SetResourceReference(Border.CornerRadiusProperty, ThemeKeys.RadiusControl);
        AutomationProperties.SetName(card, text);
        return card;
    }
}
