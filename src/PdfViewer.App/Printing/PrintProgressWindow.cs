using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace PdfViewer.App.Printing;

/// <summary>
/// Non-modal progress dialog of a print job (built in code like the other small dialogs): "Seite x von y wird
/// vorbereitet", a progress bar and "Abbrechen". The application stays usable; closing the window cancels the job.
/// </summary>
internal sealed class PrintProgressWindow : Window
{
    private readonly TextBlock _text;
    private readonly ProgressBar _bar;
    private readonly Button _cancel;
    private bool _finished;

    public PrintProgressWindow(string jobName)
    {
        Title = "Drucken";
        SizeToContent = SizeToContent.WidthAndHeight;

        // M7: the dialog layout of all dialogs.
        var panel = new StackPanel { Width = 380 };
        panel.Children.Add(new TextBlock { Text = jobName, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 8), ToolTip = jobName });
        _text = new TextBlock { Text = "Seiten werden zusammengesetzt …", Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(_text);
        _bar = new ProgressBar { Minimum = 0, Maximum = 1, IsIndeterminate = true };
        panel.Children.Add(_bar);
        _cancel = Theme.DialogLayout.Button("Abbrechen", isCancel: true);
        _cancel.ToolTip = "Druck abbrechen; bereits gesendete Teile werden aus der Warteschlange entfernt (Esc)";
        _cancel.Click += (_, _) => RequestCancel();
        Theme.DialogLayout.Apply(this, "Drucken", panel, _cancel);
    }

    /// <summary>Raised once when the user cancels (button, Esc or closing the window).</summary>
    public event EventHandler? CancelRequested;

    public void Report(PrintProgress progress)
    {
        _text.Text = progress.Text;
        _bar.IsIndeterminate = progress.Fraction <= 0;
        _bar.Value = Math.Clamp(progress.Fraction, 0, 1);
    }

    /// <summary>Closes the window without canceling (job done or failed).</summary>
    public void Finish()
    {
        _finished = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            RequestCancel();
        }

        base.OnClosing(e);
    }

    private void RequestCancel()
    {
        if (!_cancel.IsEnabled)
        {
            return;
        }

        _cancel.IsEnabled = false;
        _text.Text = "Wird abgebrochen …";
        CancelRequested?.Invoke(this, EventArgs.Empty);
    }
}
