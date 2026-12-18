namespace PdfViewer.Core.Forms;

/// <summary>
/// The rules for changing field values (pure, tested): checkbox toggling, radio exclusivity with NoToggleToOff, text
/// limits (single line, MaxLen, comb), combo box options, list box selection with Ctrl/Shift, form reset, automatic
/// font size. Read-only fields never change.
/// </summary>
public static class FormValueLogic
{
    /// <summary>Font size for /DA size 0 ("auto") in the editor; PDFium computes its own for the appearance.</summary>
    public const double DefaultAutoFontSize = 12;

    /// <summary>Click or space on a checkbox widget: on if it was off, off if this widget was on.</summary>
    public static FormValue ToggleCheckBox(FormField field, FormValue current, int control) =>
        !field.IsEditable ? current : current.CheckedControl == control ? FormValue.Empty : FormValue.OfChecked(control);

    /// <summary>
    /// Click or space on a radio button: selects it (the others of the group are off, a group has one value). Clicking
    /// the selected button deselects it, unless the group has NoToggleToOff.
    /// </summary>
    public static FormValue ClickRadio(FormField field, FormValue current, int control)
    {
        if (!field.IsEditable)
        {
            return current;
        }

        if (current.CheckedControl != control)
        {
            return FormValue.OfChecked(control);
        }

        return field.IsNoToggleToOff ? current : FormValue.Empty;
    }

    /// <summary>Click or space on a checkbox or radio button.</summary>
    public static FormValue Click(FormField field, FormValue current, int control) =>
        field.Type == FormFieldType.RadioButton ? ClickRadio(field, current, control) : ToggleCheckBox(field, current, control);

    /// <summary>
    /// Text as the field stores it: line breaks are normalized to "\n" and become spaces in single-line fields, and the
    /// text is cut to MaxLen (comb fields have exactly MaxLen cells).
    /// </summary>
    public static string NormalizeText(FormField field, string? text)
    {
        var s = (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (!field.IsMultiline)
        {
            s = s.Replace('\n', ' ');
        }

        return field.MaxLength > 0 && field.Type == FormFieldType.Text && s.Length > field.MaxLength ? s[..field.MaxLength] : s;
    }

    /// <summary>The value for typed text, or null if the field does not take it (read-only, a non-editable combo box with text that is no option).</summary>
    public static FormValue? TextValue(FormField field, string? text)
    {
        if (!field.IsEditable)
        {
            return null;
        }

        switch (field.Type)
        {
            case FormFieldType.Text:
                return FormValue.OfText(NormalizeText(field, text));
            case FormFieldType.ComboBox:
                var s = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
                return field.IsEditableCombo || IndexOfOption(field, s) >= 0 || s.Length == 0 ? FormValue.OfText(s) : null;
            default:
                return null;
        }
    }

    /// <summary>Choosing option <paramref name="index"/> of a combo box.</summary>
    public static FormValue? SelectOption(FormField field, int index) =>
        field.IsEditable && field.Type == FormFieldType.ComboBox && index >= 0 && index < field.Options.Count ? FormValue.OfText(field.Options[index]) : null;

    public static int IndexOfOption(FormField field, string text)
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

    /// <summary>
    /// Click on list box option <paramref name="index"/>: single selection replaces; with multi-select Ctrl toggles the
    /// option and Shift selects the range from <paramref name="anchor"/> (Ctrl+Shift adds the range).
    /// </summary>
    public static FormValue ListClick(FormField field, FormValue current, int index, bool ctrl, bool shift, int anchor)
    {
        if (!field.IsEditable || field.Type != FormFieldType.ListBox || index < 0 || index >= field.Options.Count)
        {
            return current;
        }

        if (!field.IsMultiSelect || (!ctrl && !shift))
        {
            return FormValue.OfSelection(new[] { index });
        }

        if (shift && anchor >= 0 && anchor < field.Options.Count)
        {
            var range = Enumerable.Range(Math.Min(anchor, index), Math.Abs(index - anchor) + 1);
            return FormValue.OfSelection(ctrl ? current.Selected.Concat(range) : range);
        }

        return current.Selected.Contains(index)
            ? FormValue.OfSelection(current.Selected.Where(i => i != index))
            : FormValue.OfSelection(current.Selected.Append(index));
    }

    /// <summary>"Reset form": every editable field to its default value (/DV).</summary>
    public static IReadOnlyList<(int SourceId, string Name, FormValue Value)> ResetValues(IEnumerable<FormModel> models) =>
        models.Where(m => m.IsEditable)
            .SelectMany(m => m.Fields.Where(f => f.IsEditable).Select(f => (m.SourceId, f.Name, f.DefaultValue)))
            .ToList();

    /// <summary>
    /// Font size of the editor in points: the field's /DA size, or for "auto" (0) a size that fits the field height
    /// (single line) or <see cref="DefaultAutoFontSize"/> (multi-line and list boxes), within 4..24 pt.
    /// </summary>
    public static double EditorFontSize(FormField field, double fieldHeight)
    {
        if (field.FontSize > 0)
        {
            return field.FontSize;
        }

        if (field.IsMultiline || field.Type == FormFieldType.ListBox)
        {
            return DefaultAutoFontSize;
        }

        // Line height of Helvetica is about 1.15 em; keep a small padding above and below.
        return Math.Clamp((fieldHeight - 4) / 1.15, 4, 24);
    }
}
