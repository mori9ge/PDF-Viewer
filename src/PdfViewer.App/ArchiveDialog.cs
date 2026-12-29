using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PdfViewer.App.Theme;
using PdfViewer.Core.Archive;
using T = PdfViewer.App.Theme.DesignTokens;

namespace PdfViewer.App;

/// <summary>What the user is asked before a PDF/A is written.</summary>
/// <param name="FileName">Name of the document (title of the tab).</param>
/// <param name="Findings">What the conversion changes, or what prevents it.</param>
internal sealed record ArchivePrompt(string FileName, IReadOnlyList<ArchiveFinding> Findings)
{
    public ArchiveVerdict Verdict => ArchivePolicy.Decide(Findings);
}

/// <summary>
/// "Als PDF/A speichern" (decision 191): lists what is removed and changed, or why the document cannot be converted faithfully and what pages
/// as pictures would cost. Enter agrees only with the first; pictures always need a click of their own. Esc cancels, nothing is written then.
/// </summary>
internal sealed class ArchiveDialog : Window
{
    private readonly Button _save;
    private readonly Button _cancel;
    private bool _agreed;

    internal ArchiveDialog(ArchivePrompt prompt)
    {
        var onlyPictures = prompt.Verdict == ArchiveVerdict.OnlyAsPictures;
        Title = "Als PDF/A speichern";
        SizeToContent = SizeToContent.WidthAndHeight;
        _save = DialogLayout.Button(onlyPictures ? "Als _Bilder speichern …" : "_Speichern …", isDefault: !onlyPictures);
        _save.Click += (_, _) =>
        {
            _agreed = true;
            DialogResult = true;
        };
        _cancel = DialogLayout.Button("Abbrechen", isDefault: onlyPictures, isCancel: true);

        var body = new StackPanel { MaxWidth = DialogLayout.BodyWidth };
        if (onlyPictures)
        {
            body.Children.Add(DialogLayout.Text($"„{prompt.FileName}“ lässt sich nicht verlustfrei in PDF/A umwandeln:"));
            AddList(body, prompt.Findings, ArchiveEffect.Blocked);
            body.Children.Add(Section("Ausweg: jede Seite als Bild"));
            body.Children.Add(DialogLayout.Text("Das Aussehen bleibt, die Datei ist gültiges PDF/A.", T.Space2));
            var loss = DialogLayout.Text("Textauswahl, Suche und Links gehen dabei verloren, ebenso Lesezeichen, Kommentare und Anhänge.");
            loss.SetResourceReference(TextBlock.ForegroundProperty, ThemeKeys.Caution);
            body.Children.Add(loss);
        }
        else
        {
            body.Children.Add(DialogLayout.Text($"„{prompt.FileName}“ lässt sich in PDF/A-2b umwandeln. In der neuen Datei ist nicht alles wie bisher:"));
            AddSection(body, prompt.Findings, ArchiveEffect.Removed, "Entfernt");
            AddSection(body, prompt.Findings, ArchiveEffect.Changed, "Geändert");
        }

        body.Children.Add(DialogLayout.Text("Das geöffnete Dokument bleibt unverändert.", 0));
        DialogLayout.Apply(this, Title, new ScrollViewer { Content = body, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, _save, _cancel);
        Loaded += (_, _) => (onlyPictures ? _cancel : _save).Focus();
    }

    /// <summary>Shows the dialog modally over <paramref name="owner"/>; true if the user agrees.</summary>
    public static bool Ask(Window owner, ArchivePrompt prompt)
    {
        var dialog = new ArchiveDialog(prompt) { Owner = owner };
        dialog.ShowDialog();
        return dialog._agreed;
    }

    /// <summary>UI test: the button that Enter presses, without showing the dialog modally.</summary>
    internal string DefaultButtonForTest => (string)(_save.IsDefault ? _save : _cancel).Content;

    private static void AddSection(StackPanel body, IReadOnlyList<ArchiveFinding> findings, ArchiveEffect effect, string heading)
    {
        if (ArchivePolicy.Of(findings, effect).Any())
        {
            body.Children.Add(Section(heading));
            AddList(body, findings, effect);
        }
    }

    private static TextBlock Section(string text)
    {
        var heading = DialogLayout.Text(text, T.Space1);
        heading.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return heading;
    }

    private static void AddList(StackPanel body, IReadOnlyList<ArchiveFinding> findings, ArchiveEffect effect)
    {
        var list = new StackPanel { Margin = new Thickness(0, 0, 0, T.Space3) };
        foreach (var finding in ArchivePolicy.Of(findings, effect))
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, T.Space1) };
            var bullet = new TextBlock { Text = "•", Width = T.Space4 };
            DockPanel.SetDock(bullet, Dock.Left);
            row.Children.Add(bullet);
            var text = DialogLayout.Text(ArchivePolicy.Describe(finding), 0);
            text.MaxWidth = DialogLayout.BodyWidth - T.Space4;
            row.Children.Add(text);
            list.Children.Add(row);
        }

        body.Children.Add(list);
    }
}
