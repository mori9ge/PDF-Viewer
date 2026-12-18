using System.Windows.Controls;
using System.Windows.Input;

namespace PdfViewer.App;

/// <summary>
/// Input fields whose whole content is selected when they get the focus (L6, decision 92): the zoom and page fields of
/// the toolbar, so a new number can be typed at once. The zoom field selects only the number, its " %" stays
/// (decision 97). "Select all" below means that part.
/// <list type="bullet">
/// <item><b>Keyboard</b> (Tab, access keys): <c>GotKeyboardFocus</c> selects all.</item>
/// <item><b>Mouse:</b> a click into a field that does not have the focus yet would select all on <c>GotKeyboardFocus</c>
/// and then lose it again, because the TextBox handles the same button press afterwards and puts the caret where the
/// mouse is. So the first press is taken over in <c>PreviewMouseLeftButtonDown</c>: focus, select all, mark the press as
/// handled (the TextBox never sees it, the following button-up does nothing). A press into the field that already has
/// the focus goes through untouched: the caret lands where the user clicked, double click selects a word.</item>
/// </list>
/// </summary>
internal static class SelectAllOnFocus
{
    /// <summary>
    /// Selects the whole content on focus, or only the part <paramref name="range"/> returns for the text (the zoom field:
    /// the number without " %", decision 97).
    /// </summary>
    public static void Attach(TextBox box, Func<string, (int Start, int Length)>? range = null)
    {
        box.GotKeyboardFocus += (_, _) => Select(box, range);
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (HandleFirstClick(box, range))
            {
                e.Handled = true;
            }
        };
    }

    /// <summary>The mouse press part of <see cref="Attach"/>: true if this press focused the field and selected.</summary>
    internal static bool HandleFirstClick(TextBox box, Func<string, (int Start, int Length)>? range = null)
    {
        if (box.IsKeyboardFocusWithin || !box.IsEnabled)
        {
            return false;
        }

        box.Focus();
        Select(box, range);
        return true;
    }

    private static void Select(TextBox box, Func<string, (int Start, int Length)>? range)
    {
        if (range is null)
        {
            box.SelectAll();
            return;
        }

        var (start, length) = range(box.Text);
        box.Select(start, length);
    }
}
