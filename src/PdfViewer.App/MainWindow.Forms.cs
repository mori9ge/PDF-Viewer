using System.Windows;
using PdfViewer.App.Settings;
using PdfViewer.Core.Forms;

namespace PdfViewer.App;

/// <summary>
/// Forms in the window: the hint bar "Dieses Dokument enthält Formularfelder" (with the highlight switch and a close
/// button, closed per document), the toolbar switch for the field highlight (persisted), notes for XFA forms and
/// JavaScript. The fields themselves are drawn in the tiles and operated in <see cref="Viewing.PdfCanvas"/>.
/// </summary>
public partial class MainWindow
{
    private void InitializeForms()
    {
        Canvas.FormsChanged += (_, _) => UpdateFormUi();
        UpdateFormUi();
    }

    /// <summary>The hint bar was closed for the active document.</summary>
    private bool FormBannerClosed => _session?.FormBannerClosed == true;

    /// <summary>A document became active: its forms are read in the background, the hint bar shows when they are known.</summary>
    private void AttachFormSession()
    {
        if (_session is { } session)
        {
            session.HighlightFormFields = _settings.HighlightFormFields;
        }

        UpdateFormUi();
    }

    private void OnFormHighlightButtonClick(object sender, RoutedEventArgs e) => SetFormHighlight(FormHighlightButton.IsChecked == true);

    private void OnFormBannerHighlightClick(object sender, RoutedEventArgs e) => SetFormHighlight(FormBannerHighlight.IsChecked == true);

    private void OnFormBannerCloseClick(object sender, RoutedEventArgs e)
    {
        if (_session is { } closed)
        {
            closed.FormBannerClosed = true;
        }

        UpdateFormUi();
        Canvas.Focus();
    }

    private void OnFormResetButtonClick(object sender, RoutedEventArgs e)
    {
        if (_session is null || IsSaving)
        {
            return;
        }

        var answer = MessageBox.Show(this, "Alle Formularfelder auf ihre Standardwerte zurücksetzen?\n\nStrg+Z macht das rückgängig.",
            "Formular zurücksetzen", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            SetStatus(Canvas.ResetForms() ? "Formular zurückgesetzt" : "Das Formular hat bereits seine Standardwerte");
        }

        Canvas.Focus();
    }

    private void SetFormHighlight(bool on)
    {
        _settings.HighlightFormFields = on;
        SaveSettingsIfAllowed();
        SettingsService.NotifyChanged(); // all documents of all windows follow
        UpdateFormUi();
    }

    /// <summary>Shows the hint bar and the form tools when the document has fields (and explains XFA and JavaScript).</summary>
    private void UpdateFormUi()
    {
        var models = _session?.FormModels.Where(m => m.HasFields || m.Kind is FormKind.XfaFull or FormKind.XfaForeground).ToList() ?? new List<FormModel>();
        var hasForms = models.Count > 0;
        var visibility = hasForms ? Visibility.Visible : Visibility.Collapsed;
        if (FormToolsPanel.Visibility != visibility)
        {
            FormToolsPanel.Visibility = visibility;
            UpdateToolbarOverflow(); // a contextual group appeared or vanished (O2.6)
        }

        FormHighlightButton.IsChecked = _settings.HighlightFormFields;
        FormBannerHighlight.IsChecked = _settings.HighlightFormFields;
        FormBanner.Visibility = hasForms && !FormBannerClosed ? Visibility.Visible : Visibility.Collapsed;
        if (!hasForms)
        {
            return;
        }

        var text = models.Any(m => m.Kind is FormKind.XfaFull or FormKind.XfaForeground)
            ? "Dieses Formular ist ein XFA-Formular und kann hier nicht bearbeitet werden; die Felder werden nur angezeigt."
            : "Dieses Dokument enthält Formularfelder.";
        if (models.Any(m => m.HasJavaScript))
        {
            text += " JavaScript (Berechnungen, Formatierung, Prüfungen) wird nicht ausgeführt.";
        }

        FormBannerText.Text = text;
        FormBannerText.ToolTip = text;
    }

    /// <summary>Status line suffix: what happened to the forms when saving or exporting (decision 43).</summary>
    private static string FormPlanNote(FormSavePlan plan) => plan.Mode switch
    {
        FormSaveMode.Flatten => $" – Formularfelder eingebrannt ({plan.Reason})",
        FormSaveMode.Preserve => " – Formular bleibt ausfüllbar",
        _ => string.Empty,
    };

    /// <summary>A short notice (once per document) when the rules flattened the form instead of keeping it fillable.</summary>
    private void ShowFlattenNotice(Viewing.DocumentSession session, FormSavePlan plan)
    {
        if (plan is not { Mode: FormSaveMode.Flatten, IsAutomatic: true } || session.FlattenNoticeShown || !PersistSettings)
        {
            return;
        }

        session.FlattenNoticeShown = true;
        MessageBox.Show(this, $"Die Formularfelder wurden mit ihren Werten in die Seiten eingebrannt und sind in der gespeicherten Datei nicht mehr ausfüllbar.\n\nGrund: {plan.Reason}.",
            "Formular eingebrannt", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>Hint bar state (scripted UI test).</summary>
    internal (bool Visible, string Text) FormBannerForTest => (FormBanner.Visibility == Visibility.Visible, FormBannerText.Text);
}
