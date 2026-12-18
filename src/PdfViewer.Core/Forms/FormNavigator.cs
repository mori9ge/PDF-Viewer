using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Forms;

/// <summary>A widget on a displayed page (what has the focus and where Tab goes).</summary>
/// <param name="DisplayPage">Index in the displayed page list.</param>
public readonly record struct FormTarget(int DisplayPage, int SourceId, FormField Field, FormWidget Widget)
{
    public bool SameWidget(FormTarget other) =>
        DisplayPage == other.DisplayPage && SourceId == other.SourceId && Field.Name == other.Field.Name && Widget.ControlIndex == other.Widget.ControlIndex;
}

/// <summary>
/// Tab order over the displayed pages: page by page in the order shown (also after reordering), on each page the
/// widgets in annotation order. Only editable fields are tab stops; a radio group is one stop (its checked button, else
/// its first one), like in Acrobat. A source page that appears twice is visited twice.
/// </summary>
public static class FormNavigator
{
    public static IReadOnlyList<FormTarget> TabOrder(IReadOnlyList<PageRef> pages, Func<int, FormModel?> modelOf, FormFieldValueStore values)
    {
        var result = new List<FormTarget>();
        for (var p = 0; p < pages.Count; p++)
        {
            if (modelOf(pages[p].SourceId) is not { IsEditable: true } model)
            {
                continue;
            }

            var radiosDone = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (field, widget) in model.WidgetsOn(pages[p].SourcePageIndex))
            {
                if (!field.IsTabStop)
                {
                    continue;
                }

                if (field.Type == FormFieldType.RadioButton)
                {
                    if (!radiosDone.Add(field.Name))
                    {
                        continue;
                    }

                    var onPage = model.WidgetsOn(pages[p].SourcePageIndex).Where(w => w.Field.Name == field.Name).Select(w => w.Widget).ToList();
                    var checkedControl = values.ValueOf(model.SourceId, field).CheckedControl;
                    var stop = onPage.FirstOrDefault(w => w.ControlIndex == checkedControl) ?? onPage[0];
                    result.Add(new FormTarget(p, model.SourceId, field, stop));
                    continue;
                }

                result.Add(new FormTarget(p, model.SourceId, field, widget));
            }
        }

        return result;
    }

    /// <summary>
    /// The next (or previous) tab stop after <paramref name="current"/>, wrapping around the document. Without a current
    /// target: the first stop on or after <paramref name="fromPage"/> (backwards: the last one before it). Null if
    /// there is no stop.
    /// </summary>
    public static FormTarget? Next(IReadOnlyList<FormTarget> order, FormTarget? current, bool forward, int fromPage = 0)
    {
        if (order.Count == 0)
        {
            return null;
        }

        if (current is { } c)
        {
            var index = -1;
            for (var i = 0; i < order.Count; i++)
            {
                if (order[i].SameWidget(c) || (order[i].DisplayPage == c.DisplayPage && order[i].Field.Name == c.Field.Name && c.Field.Type == FormFieldType.RadioButton))
                {
                    index = i;
                    break;
                }
            }

            if (index >= 0)
            {
                return order[((index + (forward ? 1 : -1)) % order.Count + order.Count) % order.Count];
            }
        }

        if (forward)
        {
            return order.FirstOrDefault(t => t.DisplayPage >= fromPage) is { Field: not null } first ? first : order[0];
        }

        return order.LastOrDefault(t => t.DisplayPage < fromPage) is { Field: not null } last ? last : order[^1];
    }
}
