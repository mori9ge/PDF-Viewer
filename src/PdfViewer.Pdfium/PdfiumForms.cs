using PdfViewer.Core;
using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;
using PDFiumCore;

namespace PdfViewer.Pdfium;

/// <summary>Reads a UTF-16 string from a PDFium "buffer, length in bytes" function.</summary>
internal delegate ulong Utf16Reader(ref ushort buffer, ulong length);

/// <summary>
/// Form fields through PDFium's form-fill environment, used headless (decision 42): reading the field model of a
/// document, nothing is forwarded from the UI. All methods expect the caller to hold <see cref="PdfiumLibrary.Sync"/>;
/// every FPDF_ANNOTATION handle is closed in a finally block.
/// </summary>
internal static class PdfiumForms
{
    private const int SubtypeWidget = 20;

    // FPDF_ANNOT_AACTION_*: keystroke, format, validate, calculate.
    private static readonly int[] JavaScriptEvents = { 12, 13, 14, 15 };

    /// <summary>The form kind of a document (FPDF_GetFormType: 0 none, 1 AcroForm, 2 XFA full, 3 XFA foreground).</summary>
    public static FormKind KindOf(FpdfDocumentT document) => fpdf_formfill.FPDF_GetFormType(document) switch
    {
        1 => FormKind.AcroForm,
        2 => FormKind.XfaFull,
        3 => FormKind.XfaForeground,
        _ => FormKind.None,
    };

    public static string Read(Utf16Reader read)
    {
        ushort dummy = 0;
        var bytes = read(ref dummy, 0);
        if (bytes <= 2 || bytes > 1 << 24)
        {
            return string.Empty;
        }

        var buffer = new ushort[bytes / 2];
        read(ref buffer[0], bytes);
        var length = Array.IndexOf(buffer, (ushort)0);
        return new string(buffer.Take(length < 0 ? buffer.Length : length).Select(u => (char)u).ToArray());
    }

    /// <summary>Zero-terminated UTF-16 for PDFium's FPDF_WIDESTRING parameters.</summary>
    public static ushort[] ToUtf16(string text)
    {
        var result = new ushort[text.Length + 1];
        for (var i = 0; i < text.Length; i++)
        {
            result[i] = text[i];
        }

        return result;
    }

    /// <summary>Appends the widgets of a loaded page (in annotation order) to <paramref name="widgets"/>.</summary>
    /// <param name="userToPage">PDF user space to page coordinates.</param>
    public static void ReadPage(FpdfFormHandleT form, FpdfPageT page, int pageIndex, Affine userToPage, List<RawWidget> widgets)
    {
        var count = fpdf_annot.FPDFPageGetAnnotCount(page);
        for (var i = 0; i < count; i++)
        {
            var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
            if (annot is null || annot.__Instance == IntPtr.Zero)
            {
                continue;
            }

            try
            {
                if (fpdf_annot.FPDFAnnotGetSubtype(annot) == SubtypeWidget && ReadWidget(form, annot, pageIndex, i, userToPage) is { } widget)
                {
                    widgets.Add(widget);
                }
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }
    }

    /// <summary>Groups the widgets by field name (first widget in file order defines the field's position).</summary>
    public static FormModel BuildModel(int sourceId, FormKind kind, IReadOnlyList<RawWidget> widgets)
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

    private static RawWidget? ReadWidget(FpdfFormHandleT form, FpdfAnnotationT annot, int pageIndex, int order, Affine userToPage)
    {
        var type = fpdf_annot.FPDFAnnotGetFormFieldType(form, annot);
        if (type < 0)
        {
            return null; // not part of the form (e.g. an orphaned widget)
        }

        var name = Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetFormFieldName(form, annot, ref b, n));
        using var rect = new FS_RECTF_();
        if (fpdf_annot.FPDFAnnotGetRect(annot, rect) == 0)
        {
            return null;
        }

        var bounds = userToPage.TransformRect(rect.Left, rect.Top, rect.Right, rect.Bottom);
        var optionCount = Math.Max(0, fpdf_annot.FPDFAnnotGetOptionCount(form, annot));
        var options = new string[optionCount];
        var selected = new List<int>();
        for (var k = 0; k < optionCount; k++)
        {
            var index = k;
            options[k] = Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetOptionLabel(form, annot, index, ref b, n));
            if (fpdf_annot.FPDFAnnotIsOptionSelected(form, annot, k) != 0)
            {
                selected.Add(k);
            }
        }

        float fontSize = 0;
        _ = fpdf_annot.FPDFAnnotGetFontSize(form, annot, ref fontSize);
        uint r = 0, g = 0, bl = 0;
        var color = fpdf_annot.FPDFAnnotGetFontColor(form, annot, ref r, ref g, ref bl) != 0 ? new AnnotationColor((byte)r, (byte)g, (byte)bl) : default;
        float maxLen = 0, quadding = 0;
        _ = fpdf_annot.FPDFAnnotGetNumberValue(annot, "MaxLen", ref maxLen);
        _ = fpdf_annot.FPDFAnnotGetNumberValue(annot, "Q", ref quadding);
        var hasJs = JavaScriptEvents.Any(e => Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetFormAdditionalActionJavaScript(form, annot, e, ref b, n)).Length > 0);
        return new RawWidget(
            name,
            (FormFieldType)Math.Clamp(type, 0, 7),
            (FormFieldAttributes)fpdf_annot.FPDFAnnotGetFormFieldFlags(form, annot),
            pageIndex,
            bounds,
            Math.Max(0, fpdf_annot.FPDFAnnotGetFormControlIndex(form, annot)),
            Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetFormFieldExportValue(form, annot, ref b, n)),
            Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetFormFieldValue(form, annot, ref b, n)),
            Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetStringValue(annot, "DV", ref b, n)),
            fpdf_annot.FPDFAnnotIsChecked(form, annot) != 0,
            options,
            selected,
            fontSize,
            color,
            (int)quadding,
            (int)maxLen,
            hasJs,
            order);
    }

    /// <summary>
    /// Sets the value of a field through the form environment, so PDFium writes /V (and /AS) on the right objects and
    /// generates the appearance streams: text by focus + select all + replace selection, checkboxes and radio buttons by
    /// the space key, combo and list boxes by selecting options. PDFium cannot switch a radio button off; that is done
    /// with /AS /Off on its widgets (decision 42). Read-only fields are never passed here.
    /// </summary>
    /// <param name="loadPage">Returns a loaded page (with FORM_OnAfterLoadPage done) for a page index.</param>
    public static void SetValue(FpdfFormHandleT form, Func<int, FpdfPageT> loadPage, FormField field, FormValue value)
    {
        switch (field.Type)
        {
            case FormFieldType.Text:
                WithFocus(form, loadPage, field, 0, (page, _) => ReplaceText(form, page, value.Text));
                break;
            case FormFieldType.ComboBox:
                var option = IndexOfOption(field, value.Text);
                if (option >= 0)
                {
                    WithFocus(form, loadPage, field, 0, (page, _) => fpdf_formfill.FORM_SetIndexSelected(form, page, option, 1));
                }
                else if (field.IsEditableCombo)
                {
                    WithFocus(form, loadPage, field, 0, (page, _) => ReplaceText(form, page, value.Text));
                }

                break;
            case FormFieldType.ListBox:
                WithFocus(form, loadPage, field, 0, (page, annot) =>
                {
                    for (var i = 0; i < field.Options.Count; i++)
                    {
                        var wanted = value.Selected.Contains(i);
                        var isSelected = fpdf_annot.FPDFAnnotIsOptionSelected(form, annot, i) != 0;
                        if (wanted != isSelected)
                        {
                            fpdf_formfill.FORM_SetIndexSelected(form, page, i, wanted ? 1 : 0);
                        }
                    }
                });
                break;
            case FormFieldType.CheckBox or FormFieldType.RadioButton:
                SetChecked(form, loadPage, field, value.CheckedControl);
                break;
        }
    }

    private static void SetChecked(FpdfFormHandleT form, Func<int, FpdfPageT> loadPage, FormField field, int control)
    {
        if (control >= 0)
        {
            var widget = field.Widgets.FirstOrDefault(w => w.ControlIndex == control);
            if (widget is not null && !IsChecked(form, loadPage, field, widget))
            {
                WithFocus(form, loadPage, field, control, (page, _) => fpdf_formfill.FORM_OnChar(form, page, ' ', 0));
            }

            return;
        }

        foreach (var widget in field.Widgets.Where(w => IsChecked(form, loadPage, field, w)))
        {
            if (field.Type == FormFieldType.CheckBox)
            {
                WithFocus(form, loadPage, field, widget.ControlIndex, (page, _) => fpdf_formfill.FORM_OnChar(form, page, ' ', 0));
            }
        }

        if (field.Type == FormFieldType.RadioButton)
        {
            // Not possible through the form environment: /AS /Off on every widget of the group.
            var off = ToUtf16("Off");
            foreach (var widget in field.Widgets)
            {
                WithWidget(form, loadPage(widget.PageIndex), field.Name, widget.ControlIndex, annot => fpdf_annot.FPDFAnnotSetStringValue(annot, "AS", ref off[0]));
            }
        }
    }

    private static bool IsChecked(FpdfFormHandleT form, Func<int, FpdfPageT> loadPage, FormField field, FormWidget widget)
    {
        var result = false;
        WithWidget(form, loadPage(widget.PageIndex), field.Name, widget.ControlIndex, annot => result = fpdf_annot.FPDFAnnotIsChecked(form, annot) != 0);
        return result;
    }

    private static int IndexOfOption(FormField field, string text)
    {
        for (var i = 0; i < field.Options.Count; i++)
        {
            if (string.Equals(field.Options[i], text, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static void ReplaceText(FpdfFormHandleT form, FpdfPageT page, string text)
    {
        fpdf_formfill.FORM_SelectAllText(form, page);
        var utf16 = ToUtf16(text);
        fpdf_formfill.FORM_ReplaceSelection(form, page, ref utf16[0]);
    }

    /// <summary>Focuses a widget of the field, runs <paramref name="action"/> and kills the focus (which commits).</summary>
    private static void WithFocus(FpdfFormHandleT form, Func<int, FpdfPageT> loadPage, FormField field, int control, Action<FpdfPageT, FpdfAnnotationT> action)
    {
        var widget = field.Widgets.FirstOrDefault(w => w.ControlIndex == control) ?? (field.Widgets.Count > 0 ? field.Widgets[0] : null);
        if (widget is null)
        {
            return;
        }

        var page = loadPage(widget.PageIndex);
        WithWidget(form, page, field.Name, widget.ControlIndex, annot =>
        {
            if (fpdf_formfill.FORM_SetFocusedAnnot(form, annot) == 0)
            {
                return;
            }

            try
            {
                action(page, annot);
            }
            finally
            {
                fpdf_formfill.FORM_ForceToKillFocus(form);
            }
        });
    }

    /// <summary>
    /// Finds the widget of a field on a loaded page by name and control index (annotation indices shift when other
    /// annotations are taken over, names do not) and runs <paramref name="action"/> with it.
    /// </summary>
    private static void WithWidget(FpdfFormHandleT form, FpdfPageT page, string name, int control, Action<FpdfAnnotationT> action)
    {
        var count = fpdf_annot.FPDFPageGetAnnotCount(page);
        for (var i = 0; i < count; i++)
        {
            var annot = fpdf_annot.FPDFPageGetAnnot(page, i);
            if (annot is null || annot.__Instance == IntPtr.Zero)
            {
                continue;
            }

            try
            {
                if (fpdf_annot.FPDFAnnotGetSubtype(annot) == SubtypeWidget
                    && Math.Max(0, fpdf_annot.FPDFAnnotGetFormControlIndex(form, annot)) == control
                    && string.Equals(Read((ref ushort b, ulong n) => fpdf_annot.FPDFAnnotGetFormFieldName(form, annot, ref b, n)), name, StringComparison.Ordinal))
                {
                    action(annot);
                    return;
                }
            }
            finally
            {
                fpdf_annot.FPDFPageCloseAnnot(annot);
            }
        }
    }

    /// <summary>A widget as PDFium reports it (field properties are repeated on every widget of the field).</summary>
    internal sealed record RawWidget(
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
}
