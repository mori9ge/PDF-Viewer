using PdfViewer.Core.Annotations;

namespace PdfViewer.Core.Forms;

/// <summary>A widget as PDFium reports it (field properties are repeated on every widget of the field).</summary>
public sealed record FormWidgetData(
    string Name,
    FormFieldType Type,
    FormFieldAttributes Flags,
    int PageIndex,
    RectD Rect,
    int ControlIndex,
    string ExportValue,
    string Value,
    string DefaultValue,
    bool IsChecked,
    IReadOnlyList<string> Options,
    IReadOnlyList<int> SelectedOptions,
    float FontSize,
    AnnotationColor TextColor,
    int Alignment,
    int MaxLength,
    bool HasJavaScript,
    int Order);

/// <summary>
/// Builds the <see cref="FormModel"/> of a document from its widgets: the same code in the app and in the PDF worker, which
/// needs the model to set values (decision 167).
/// </summary>
public static class FormModelBuilder
{
    /// <summary>Groups the widgets by field name (first widget in file order defines the field's position).</summary>
    public static FormModel Build(int sourceId, FormKind kind, IReadOnlyList<FormWidgetData> widgets)
    {
        var fields = new List<FormField>();
        foreach (var group in widgets.GroupBy(w => w.Name, StringComparer.Ordinal))
        {
            var all = group.ToList();
            var first = all[0];
            var formWidgets = all.Select(w => new FormWidget(w.PageIndex, w.Rect, w.ControlIndex, w.ExportValue, w.Order)).ToList();
            var type = first.Type;
            FormValue fileValue;
            FormValue defaultValue;
            switch (type)
            {
                case FormFieldType.CheckBox or FormFieldType.RadioButton:
                    var checkedWidget = all.FirstOrDefault(w => w.IsChecked);
                    fileValue = FormValue.OfChecked(checkedWidget?.ControlIndex ?? -1);
                    var defaultWidget = all.FirstOrDefault(w => w.ExportValue.Length > 0 && string.Equals(w.ExportValue, first.DefaultValue, StringComparison.Ordinal));
                    defaultValue = FormValue.OfChecked(defaultWidget?.ControlIndex ?? -1);
                    break;
                case FormFieldType.ListBox:
                    fileValue = FormValue.OfSelection(first.SelectedOptions);
                    var defaultIndex = first.Options.ToList().IndexOf(first.DefaultValue);
                    defaultValue = FormValue.OfSelection(defaultIndex >= 0 ? new[] { defaultIndex } : Array.Empty<int>());
                    break;
                default:
                    fileValue = FormValue.OfText(first.Value);
                    defaultValue = FormValue.OfText(first.DefaultValue);
                    break;
            }

            fields.Add(new FormField(first.Name, type, first.Flags, formWidgets, fileValue, defaultValue, first.Options, first.MaxLength,
                first.FontSize, first.TextColor, first.Alignment, all.Any(w => w.HasJavaScript)));
        }

        return new FormModel(sourceId, kind, fields);
    }
}
