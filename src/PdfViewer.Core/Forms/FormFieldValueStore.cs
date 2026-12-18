using System.Collections.Immutable;

namespace PdfViewer.Core.Forms;

/// <summary>Identifies a field: source document and fully qualified field name.</summary>
public readonly record struct FormFieldKey(int SourceId, string Name);

/// <summary>
/// Immutable snapshot of the edited form values, per source document and field name (like
/// <see cref="Annotations.AnnotationStore"/> per source page). Fields that were never edited are not in the store; their
/// value is the one in the file (<see cref="FormField.FileValue"/>). Each change produces a new store with a new,
/// process-wide unique revision for the changed field; undo restores the old store with its old revisions.
/// <para>
/// <see cref="PageRevision"/> identifies the form content of a source page: the highest revision of the edited fields
/// with a widget on it (0 = as in the file). Revisions are only ever created by edits, so a page shows the same values
/// whenever it has the same page revision; tiles carry it in their key.
/// </para>
/// </summary>
public sealed class FormFieldValueStore
{
    public static readonly FormFieldValueStore Empty = new(ImmutableDictionary<FormFieldKey, Entry>.Empty);

    private static long _nextRevision;

    private readonly ImmutableDictionary<FormFieldKey, Entry> _values;

    private FormFieldValueStore(ImmutableDictionary<FormFieldKey, Entry> values) => _values = values;

    public int Count => _values.Count;

    /// <summary>Edited fields of all sources.</summary>
    public IEnumerable<FormFieldKey> EditedFields => _values.Keys;

    public bool TryGet(int sourceId, string name, out FormValue value)
    {
        if (_values.TryGetValue(new FormFieldKey(sourceId, name), out var entry))
        {
            value = entry.Value;
            return true;
        }

        value = FormValue.Empty;
        return false;
    }

    /// <summary>Revision of a field's edited value (0 = not edited).</summary>
    public long RevisionOf(int sourceId, string name) =>
        _values.TryGetValue(new FormFieldKey(sourceId, name), out var entry) ? entry.Revision : 0;

    /// <summary>Current value of a field: the edited one, else the one in the file.</summary>
    public FormValue ValueOf(int sourceId, FormField field) => TryGet(sourceId, field.Name, out var value) ? value : field.FileValue;

    /// <summary>Edited values of one source (what has to be written into its PDFium document).</summary>
    public IEnumerable<(string Name, FormValue Value)> EditedOf(int sourceId) =>
        _values.Where(kv => kv.Key.SourceId == sourceId).Select(kv => (kv.Key.Name, kv.Value.Value));

    /// <summary>The store with a new value for the field (new revision), or the same instance if the value is unchanged.</summary>
    public FormFieldValueStore Set(int sourceId, string name, FormValue value)
    {
        var key = new FormFieldKey(sourceId, name);
        if (_values.TryGetValue(key, out var old) && old.Value.Equals(value))
        {
            return this;
        }

        return new FormFieldValueStore(_values.SetItem(key, new Entry(value, Interlocked.Increment(ref _nextRevision))));
    }

    /// <summary>Highest revision of the edited fields with a widget on the source page; 0 if none was edited.</summary>
    public long PageRevision(FormModel? model, int pageIndex)
    {
        if (model is null || _values.IsEmpty)
        {
            return 0;
        }

        long revision = 0;
        foreach (var widget in model.WidgetsOn(pageIndex))
        {
            revision = Math.Max(revision, RevisionOf(model.SourceId, widget.Field.Name));
        }

        return revision;
    }

    /// <summary>Fields whose entries differ between two stores.</summary>
    public static List<FormFieldKey> Diff(FormFieldValueStore a, FormFieldValueStore b)
    {
        var keys = new HashSet<FormFieldKey>(a._values.Keys);
        keys.UnionWith(b._values.Keys);
        return keys.Where(k => a._values.GetValueOrDefault(k) != b._values.GetValueOrDefault(k)).ToList();
    }

    /// <summary>The store without the entries of a source (it was removed or reloaded from a saved file).</summary>
    public FormFieldValueStore WithoutSource(int sourceId) =>
        new(_values.RemoveRange(_values.Keys.Where(k => k.SourceId == sourceId).ToList()));

    private sealed record Entry(FormValue Value, long Revision);
}
