namespace PdfViewer.Core.Forms;

/// <summary>A widget together with its field (what a page shows and the hit test finds).</summary>
public readonly record struct FormWidgetRef(FormField Field, FormWidget Widget);

/// <summary>
/// The form of one source document as read from the file: its kind and its fields with their widgets. Immutable;
/// read once in the background when the document is opened (or inserted). Widgets are addressed by source page, like
/// annotations, so reordering and rotating pages keeps them. The current values are in <see cref="FormFieldValueStore"/>.
/// </summary>
public sealed class FormModel
{
    private readonly Dictionary<string, FormField> _byName;
    private readonly Dictionary<int, FormWidgetRef[]> _byPage;

    public FormModel(int sourceId, FormKind kind, IReadOnlyList<FormField> fields)
    {
        SourceId = sourceId;
        Kind = kind;
        Fields = fields;
        _byName = new Dictionary<string, FormField>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            _byName.TryAdd(field.Name, field);
        }

        // Per page in tab order: the order of the widgets in the page's annotation list (file order).
        _byPage = fields
            .SelectMany((f, fieldIndex) => f.Widgets.Select(w => (Ref: new FormWidgetRef(f, w), FieldIndex: fieldIndex)))
            .GroupBy(x => x.Ref.Widget.PageIndex)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Ref.Widget.Order).ThenBy(x => x.FieldIndex).Select(x => x.Ref).ToArray());
        HasJavaScript = fields.Any(f => f.HasJavaScript);
    }

    public int SourceId { get; }

    public FormKind Kind { get; }

    /// <summary>Fields in file (tab) order.</summary>
    public IReadOnlyList<FormField> Fields { get; }

    public bool HasFields => Fields.Count > 0;

    /// <summary>Values can be changed (an AcroForm; XFA forms are shown read-only).</summary>
    public bool IsEditable => Kind == FormKind.AcroForm;

    /// <summary>Some field has JavaScript (calculation, formatting, validation) that is not run.</summary>
    public bool HasJavaScript { get; }

    /// <summary>Source pages that carry widgets.</summary>
    public IEnumerable<int> PagesWithWidgets => _byPage.Keys;

    public static FormModel Empty(int sourceId, FormKind kind = FormKind.None) => new(sourceId, kind, Array.Empty<FormField>());

    public FormField? Find(string name) => _byName.GetValueOrDefault(name);

    public bool HasWidgetsOn(int pageIndex) => _byPage.ContainsKey(pageIndex);

    /// <summary>Widgets on a source page in tab order (empty if none).</summary>
    public IReadOnlyList<FormWidgetRef> WidgetsOn(int pageIndex) =>
        _byPage.TryGetValue(pageIndex, out var widgets) ? widgets : Array.Empty<FormWidgetRef>();

    /// <summary>The topmost widget at a point (page coordinates) on a source page, or null. Later widgets are on top.</summary>
    public FormWidgetRef? HitTest(int pageIndex, PointD point, double tolerance = 0)
    {
        var widgets = WidgetsOn(pageIndex);
        for (var i = widgets.Count - 1; i >= 0; i--)
        {
            if (widgets[i].Widget.Rect.Inflate(tolerance, tolerance).Contains(point))
            {
                return widgets[i];
            }
        }

        return null;
    }
}
