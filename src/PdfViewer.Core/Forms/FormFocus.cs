namespace PdfViewer.Core.Forms;

/// <summary>
/// Focus and editing of form fields as pure logic (the WPF editor only reports text and keys):
/// <list type="bullet">
/// <item><see cref="Focus"/> puts a widget into focus and remembers the field's value at that moment.</item>
/// <item>While typing, <see cref="Edit"/> holds the pending value; the editor's own undo works on it.</item>
/// <item><see cref="Commit"/> (leaving the field: click elsewhere, Tab, Enter in a single-line field) returns the
/// change to store as one step of the central undo stack, or null if the value did not change.</item>
/// <item><see cref="Cancel"/> (Esc) drops the pending input and the focus.</item>
/// </list>
/// Read-only fields cannot be focused for editing.
/// </summary>
public sealed class FormFocus
{
    /// <summary>The focused widget, or null.</summary>
    public FormTarget? Target { get; private set; }

    /// <summary>The field's value when it got the focus.</summary>
    public FormValue? Original { get; private set; }

    /// <summary>Input not yet committed (text fields, editable combo boxes, list boxes), or null.</summary>
    public FormValue? Pending { get; private set; }

    /// <summary>Raised when the focused widget changed.</summary>
    public event EventHandler? Changed;

    public bool HasFocus => Target is not null;

    /// <summary>Focuses a widget; false for fields that cannot be operated (read-only, signature, push button).</summary>
    public bool Focus(FormTarget target, FormValue current)
    {
        if (!target.Field.IsEditable)
        {
            return false;
        }

        if (Target is { } t && t.SameWidget(target))
        {
            return true;
        }

        Target = target;
        Original = current;
        Pending = null;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Typed text of the focused text field or editable combo box (normalized: single line, MaxLen).</summary>
    public void Edit(string text)
    {
        if (Target is { } t && FormValueLogic.TextValue(t.Field, text) is { } value)
        {
            Pending = value;
        }
    }

    /// <summary>A pending value of another kind (list box selection) of the focused field.</summary>
    public void Edit(FormValue value)
    {
        if (Target is { Field.IsEditable: true })
        {
            Pending = value;
        }
    }

    /// <summary>
    /// Takes the pending input: returns the target and value to store if it differs from the value at focus time, else
    /// null. The focus stays (callers move it with <see cref="Focus"/> or end it with <see cref="Clear"/>).
    /// </summary>
    public (FormTarget Target, FormValue Value)? Commit()
    {
        if (Target is not { } t || Pending is not { } pending)
        {
            return null;
        }

        Pending = null;
        if (pending.Equals(Original))
        {
            return null;
        }

        Original = pending;
        return (t, pending);
    }

    /// <summary>Esc: the pending input is dropped and the focus ends. Returns true if something was focused.</summary>
    public bool Cancel()
    {
        var had = Target is not null;
        Pending = null;
        Clear();
        return had;
    }

    /// <summary>Ends the focus (after a commit or when the document changes).</summary>
    public void Clear()
    {
        if (Target is null)
        {
            return;
        }

        Target = null;
        Original = null;
        Pending = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The value a checkbox or radio button click/space gives (committed directly, no pending state).</summary>
    public static FormValue Toggle(FormTarget target, FormValue current) =>
        FormValueLogic.Click(target.Field, current, target.Widget.ControlIndex);
}
