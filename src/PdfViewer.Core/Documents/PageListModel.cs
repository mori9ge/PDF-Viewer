using PdfViewer.Core.Annotations;
using PdfViewer.Core.Forms;

namespace PdfViewer.Core.Documents;

/// <summary>Describes a change of a <see cref="PageListModel"/>.</summary>
public sealed class PageListChangedEventArgs : EventArgs
{
    public PageListChangedEventArgs(string description, IReadOnlyList<int> affectedIndices, bool isReset = false)
    {
        Description = description;
        AffectedIndices = affectedIndices;
        IsReset = isReset;
    }

    /// <summary>Short user-facing description (e.g. "2 Seiten verschoben").</summary>
    public string Description { get; }

    /// <summary>Indices in the new list that should be selected after the change (moved, inserted, rotated pages).</summary>
    public IReadOnlyList<int> AffectedIndices { get; }

    /// <summary>The whole list was replaced (document opened or saved); undo history was cleared.</summary>
    public bool IsReset { get; }
}

/// <summary>
/// The displayed document as a non-destructive list of <see cref="PageRef"/>. Source documents stay unchanged;
/// the list is assembled into a new PDF only when saving.
/// <list type="bullet">
/// <item>Operations: <see cref="Move"/>, <see cref="Insert"/>, <see cref="Delete"/>, <see cref="Rotate"/>, each one
/// undoable (<see cref="Undo"/>, <see cref="Redo"/>). Operations that would change nothing return false and leave no
/// undo entry.</item>
/// <item><see cref="IsDirty"/> compares the current state with the last saved one, so undoing back to the saved state
/// is clean again.</item>
/// <item>The list is an immutable snapshot that is replaced on every change, so background readers (search, copy,
/// export) never see a half-applied edit.</item>
/// </list>
/// Not thread-safe for writers: all changes happen on the UI thread.
/// </summary>
public sealed class PageListModel
{
    private readonly Stack<HistoryEntry> _undo = new();
    private readonly Stack<HistoryEntry> _redo = new();
    private PageRef[] _pages = Array.Empty<PageRef>();
    private AnnotationStore _annotations = AnnotationStore.Empty;
    private FormFieldValueStore _forms = FormFieldValueStore.Empty;
    private int _stateId;
    private int _savedStateId;
    private int _nextStateId;

    /// <summary>Raised after every change (on the thread that made the change, the UI thread in the app).</summary>
    public event EventHandler<PageListChangedEventArgs>? Changed;

    /// <summary>Raised when <see cref="IsDirty"/> may have changed.</summary>
    public event EventHandler? DirtyChanged;

    /// <summary>Raised after the undo or redo history changed (any operation, undo, redo, reset): undo/redo buttons.</summary>
    public event EventHandler? HistoryChanged;

    /// <summary>Current pages (immutable snapshot).</summary>
    public IReadOnlyList<PageRef> Pages => Volatile.Read(ref _pages);

    public int Count => Pages.Count;

    public PageRef this[int index] => Pages[index];

    /// <summary>The list differs from the last saved (or opened) state.</summary>
    public bool IsDirty => _stateId != _savedStateId;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public string? UndoDescription => _undo.Count > 0 ? _undo.Peek().Description : null;

    public string? RedoDescription => _redo.Count > 0 ? _redo.Peek().Description : null;

    /// <summary>Replaces the whole list (document opened or saved): clears the history and marks the state as saved.</summary>
    public void Reset(IEnumerable<PageRef> pages)
    {
        _undo.Clear();
        _redo.Clear();
        _stateId = _savedStateId = ++_nextStateId;
        Volatile.Write(ref _pages, pages.ToArray());
        Volatile.Write(ref _annotations, AnnotationStore.Empty); // the file (source) holds the annotations now
        Volatile.Write(ref _forms, FormFieldValueStore.Empty); // ... and the form values
        Changed?.Invoke(this, new PageListChangedEventArgs("Dokument geladen", Array.Empty<int>(), isReset: true));
        DirtyChanged?.Invoke(this, EventArgs.Empty);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The current state is what was just saved.</summary>
    public void MarkSaved()
    {
        _savedStateId = _stateId;
        DirtyChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Moves the pages at <paramref name="indices"/> as one block (keeping their order) to the insertion
    /// <paramref name="slot"/> (0..Count, a gap in the current list). Returns false for a no-op.
    /// </summary>
    public bool Move(IEnumerable<int> indices, int slot)
    {
        var pages = Pages;
        var moved = PageMove.Normalize(pages.Count, indices);
        if (moved.Length == 0 || PageMove.IsNoOp(pages.Count, moved, slot))
        {
            return false;
        }

        var order = PageMove.ComputeOrder(pages.Count, moved, slot);
        var target = PageMove.TargetIndex(pages.Count, moved, slot);
        var affected = Enumerable.Range(target, moved.Length).ToArray();
        var description = moved.Length == 1 ? $"Seite {moved[0] + 1} verschoben" : $"{moved.Length} Seiten verschoben";
        Apply(order.Select(i => pages[i]).ToArray(), description, moved, affected);
        return true;
    }

    /// <summary>Inserts pages before <paramref name="index"/> (0..Count).</summary>
    public bool Insert(IReadOnlyList<PageRef> newPages, int index)
    {
        if (newPages.Count == 0)
        {
            return false;
        }

        var pages = Pages;
        index = Math.Clamp(index, 0, pages.Count);
        var result = new PageRef[pages.Count + newPages.Count];
        for (var i = 0; i < index; i++)
        {
            result[i] = pages[i];
        }

        for (var i = 0; i < newPages.Count; i++)
        {
            result[index + i] = newPages[i];
        }

        for (var i = index; i < pages.Count; i++)
        {
            result[i + newPages.Count] = pages[i];
        }

        var affected = Enumerable.Range(index, newPages.Count).ToArray();
        var description = newPages.Count == 1 ? "1 Seite eingefügt" : $"{newPages.Count} Seiten eingefügt";
        Apply(result, description, Array.Empty<int>(), affected);
        return true;
    }

    /// <summary>
    /// Deletes the pages at <paramref name="indices"/>. At least one page must remain: deleting all pages returns false.
    /// </summary>
    public bool Delete(IEnumerable<int> indices)
    {
        var pages = Pages;
        var deleted = PageMove.Normalize(pages.Count, indices);
        if (deleted.Length == 0 || deleted.Length >= pages.Count)
        {
            return false;
        }

        var isDeleted = new bool[pages.Count];
        foreach (var i in deleted)
        {
            isDeleted[i] = true;
        }

        var result = pages.Where((_, i) => !isDeleted[i]).ToArray();

        // Afterwards the page that followed the first deleted one is selected.
        var next = Math.Min(deleted[0], result.Length - 1);
        var description = deleted.Length == 1 ? $"Seite {deleted[0] + 1} gelöscht" : $"{deleted.Length} Seiten gelöscht";
        Apply(result, description, deleted, new[] { next });
        return true;
    }

    /// <summary>
    /// Rotates the pages at <paramref name="indices"/> by <paramref name="degrees"/> (±90, 180; positive = clockwise).
    /// The rotation is relative to the page's own /Rotate; the rotated pages become the selection.
    /// </summary>
    public bool Rotate(IEnumerable<int> indices, int degrees)
    {
        var rotated = PageMove.Normalize(Pages.Count, indices);
        return RotateCore(rotated, degrees, all: false);
    }

    /// <summary>Rotates every page by <paramref name="degrees"/>; the selection stays as it is.</summary>
    public bool RotateAll(int degrees) => RotateCore(Enumerable.Range(0, Pages.Count).ToArray(), degrees, all: true);

    private bool RotateCore(int[] rotated, int degrees, bool all)
    {
        var pages = Pages;
        if (rotated.Length == 0 || PageRef.NormalizeRotation(degrees) == 0)
        {
            return false;
        }

        var result = pages.ToArray();
        foreach (var i in rotated)
        {
            result[i] = result[i].Rotated(degrees);
        }

        var how = PageRef.NormalizeRotation(degrees) == 180 ? "um 180° gedreht" : degrees > 0 ? "nach rechts gedreht" : "nach links gedreht";
        var description = all ? $"Alle Seiten {how}" : rotated.Length == 1 ? $"Seite {rotated[0] + 1} {how}" : $"{rotated.Length} Seiten {how}";
        var selection = all ? Array.Empty<int>() : rotated;
        Apply(result, description, selection, selection);
        return true;
    }

    // ---------------------------------------------------------------- annotations

    /// <summary>Edited annotations (immutable snapshot); pages never edited show their file annotations.</summary>
    public AnnotationStore Annotations => Volatile.Read(ref _annotations);

    /// <summary>Annotations read from the files (base layer); set by the session.</summary>
    public IAnnotationSource? AnnotationSource { get; set; }

    /// <summary>Raised after annotations were added, removed or recolored (also by undo/redo of such a step).</summary>
    public event EventHandler<AnnotationsChangedEventArgs>? AnnotationsChanged;

    /// <summary>Annotations shown on a page: edited ones, else those of the file (empty if not read yet).</summary>
    public PageAnnotations GetAnnotations(PageRef page) => GetManagedAnnotations(Annotations, page) ?? PageAnnotations.Empty;

    /// <summary>
    /// Annotations of a page as managed by the viewer for a given store snapshot: edited ones, else those read from the
    /// file, else null (the page was never loaded: its file annotations are still untouched in the source).
    /// </summary>
    public PageAnnotations? GetManagedAnnotations(AnnotationStore store, PageRef page) =>
        store.TryGet(page, out var edited) ? edited : AnnotationSource?.TryGetImported(AnnotationStore.Key(page));

    /// <summary>Adds annotations (possibly on several pages, e.g. a highlight across a page break) as one undo step.</summary>
    public bool AddAnnotations(IReadOnlyList<(PageRef Page, Annotation Annotation)> items, string? description = null)
    {
        if (items.Count == 0)
        {
            return false;
        }

        var store = Annotations;
        foreach (var (page, annotation) in items)
        {
            if (BaseForEdit(store, page) is not { } current)
            {
                return false;
            }

            store = store.Set(page, current.Add(annotation));
        }

        description ??= items.All(i => i.Annotation is HighlightAnnotation) ? "Text markiert"
            : items.All(i => i.Annotation is InkAnnotation) ? "Strich gezeichnet"
            : items.All(i => i.Annotation is TextBoxAnnotation) ? "Textfeld eingefügt"
            : "Annotation hinzugefügt";
        ApplyAnnotations(store, description);
        return true;
    }

    /// <summary>Removes whole annotations by id as one undo step; false if none of them exists. Read-only ones stay.</summary>
    public bool RemoveAnnotations(IReadOnlyList<(PageRef Page, long Id)> items, string? description = null)
    {
        var store = Annotations;
        var removed = new List<Annotation>();
        foreach (var (page, id) in items)
        {
            if (BaseForEdit(store, page) is { } current && current.Find(id) is { IsReadOnly: false } annotation)
            {
                removed.Add(annotation);
                store = store.Set(page, current.Remove(id));
            }
        }

        if (removed.Count == 0)
        {
            return false;
        }

        description ??= removed.All(a => a is HighlightAnnotation) ? (removed.Count == 1 ? "Markierung entfernt" : $"{removed.Count} Markierungen entfernt")
            : removed.All(a => a is InkAnnotation) ? (removed.Count == 1 ? "Strich entfernt" : $"{removed.Count} Striche entfernt")
            : removed.All(a => a is TextBoxAnnotation) ? (removed.Count == 1 ? "Textfeld gelöscht" : $"{removed.Count} Textfelder gelöscht")
            : $"{removed.Count} Annotationen entfernt";
        ApplyAnnotations(store, description);
        return true;
    }

    public bool RemoveAnnotation(PageRef page, long id) => RemoveAnnotations(new[] { (page, id) });

    /// <summary>Changes the color of an annotation; false if it does not exist or has this color already.</summary>
    public bool SetAnnotationColor(PageRef page, long id, AnnotationColor color)
    {
        var store = Annotations;
        if (BaseForEdit(store, page) is not { } current || current.Find(id) is not { IsReadOnly: false } annotation || annotation.Color == color)
        {
            return false;
        }

        ApplyAnnotations(store.Set(page, current.Replace(annotation.WithColor(color))), "Farbe geändert");
        return true;
    }

    /// <summary>
    /// Replaces an annotation (same id) by a changed one, e.g. a text box with new text, position, size or format, as one
    /// undo step; false if it does not exist or nothing changed. Of a read-only one only the answers and the status may change.
    /// </summary>
    public bool ReplaceAnnotation(PageRef page, Annotation annotation, string description)
    {
        var store = Annotations;
        if (BaseForEdit(store, page) is not { } current || current.Find(annotation.Id) is not { } old || old.Equals(annotation)
            || (old.IsReadOnly && !(old with { Thread = annotation.Thread }).Equals(annotation)))
        {
            return false;
        }

        ApplyAnnotations(store.Set(page, current.Replace(annotation)), description);
        return true;
    }

    /// <summary>
    /// The page's annotations to edit: edited ones, else those of the file (read now if necessary). Null if the file cannot be read at
    /// the moment (decision 168): then nothing is changed, because editing an empty list would drop what the file has.
    /// </summary>
    private PageAnnotations? BaseForEdit(AnnotationStore store, PageRef page)
    {
        if (store.TryGet(page, out var edited))
        {
            return edited;
        }

        try
        {
            return AnnotationSource?.GetImported(AnnotationStore.Key(page)) ?? PageAnnotations.Empty;
        }
        catch (Sandbox.DocumentUnavailableException)
        {
            return null;
        }
    }

    private void ApplyAnnotations(AnnotationStore store, string description)
    {
        var before = Annotations;
        _undo.Push(new HistoryEntry(Pages.ToArray(), _stateId, description, Array.Empty<int>(), Array.Empty<int>(), before, FormValues, EditKind.Annotations));
        _redo.Clear();
        RestoreAnnotations(store, before, ++_nextStateId, description);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RestoreAnnotations(AnnotationStore store, AnnotationStore before, int stateId, string description)
    {
        var wasDirty = IsDirty;
        _stateId = stateId;
        Volatile.Write(ref _annotations, store);
        AnnotationsChanged?.Invoke(this, new AnnotationsChangedEventArgs(description, AnnotationStore.Diff(before, store)));
        if (wasDirty != IsDirty)
        {
            DirtyChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------------------------------------------------------------- form values

    /// <summary>Edited form values (immutable snapshot); fields never edited have the value of their file.</summary>
    public FormFieldValueStore FormValues => Volatile.Read(ref _forms);

    /// <summary>Raised after form values changed (also by undo/redo of such a step).</summary>
    public event EventHandler<FormValuesChangedEventArgs>? FormValuesChanged;

    /// <summary>Sets one field's value as one undo step; false if the value is unchanged.</summary>
    public bool SetFormValue(int sourceId, string name, FormValue value, string? description = null) =>
        SetFormValues(new[] { (sourceId, name, value) }, description ?? $"Feld „{name}“ geändert");

    /// <summary>Sets several fields' values (e.g. resetting a form) as one undo step; false if nothing changes.</summary>
    public bool SetFormValues(IReadOnlyList<(int SourceId, string Name, FormValue Value)> changes, string description)
    {
        var before = FormValues;
        var store = before;
        foreach (var (sourceId, name, value) in changes)
        {
            store = store.Set(sourceId, name, value);
        }

        if (ReferenceEquals(store, before))
        {
            return false;
        }

        _undo.Push(new HistoryEntry(Pages.ToArray(), _stateId, description, Array.Empty<int>(), Array.Empty<int>(), Annotations, before, EditKind.Forms));
        _redo.Clear();
        RestoreForms(store, before, ++_nextStateId, description);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void RestoreForms(FormFieldValueStore store, FormFieldValueStore before, int stateId, string description)
    {
        var wasDirty = IsDirty;
        _stateId = stateId;
        Volatile.Write(ref _forms, store);
        FormValuesChanged?.Invoke(this, new FormValuesChangedEventArgs(description, FormFieldValueStore.Diff(before, store)));
        if (wasDirty != IsDirty)
        {
            DirtyChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // ---------------------------------------------------------------- history

    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        var entry = _undo.Pop();
        _redo.Push(entry with { Pages = Pages.ToArray(), StateId = _stateId, Annotations = Annotations, Forms = FormValues });
        RestoreEntry(entry, $"Rückgängig: {entry.Description}", entry.SelectionBefore);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        var entry = _redo.Pop();
        _undo.Push(entry with { Pages = Pages.ToArray(), StateId = _stateId, Annotations = Annotations, Forms = FormValues });
        RestoreEntry(entry, $"Wiederholt: {entry.Description}", entry.SelectionAfter);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void RestoreEntry(HistoryEntry entry, string description, int[] selection)
    {
        switch (entry.Kind)
        {
            case EditKind.Annotations:
                RestoreAnnotations(entry.Annotations, Annotations, entry.StateId, description);
                break;
            case EditKind.Forms:
                RestoreForms(entry.Forms, FormValues, entry.StateId, description);
                break;
            default:
                Restore(entry.Pages, entry.StateId, description, selection);
                break;
        }
    }

    private void Apply(PageRef[] result, string description, int[] selectionBefore, int[] selectionAfter)
    {
        _undo.Push(new HistoryEntry(Pages.ToArray(), _stateId, description, selectionBefore, selectionAfter, Annotations, FormValues, EditKind.Pages));
        _redo.Clear();
        Restore(result, ++_nextStateId, description, selectionAfter);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Restore(PageRef[] pages, int stateId, string description, int[] affected)
    {
        var wasDirty = IsDirty;
        _stateId = stateId;
        Volatile.Write(ref _pages, pages);
        Changed?.Invoke(this, new PageListChangedEventArgs(description, affected));
        if (wasDirty != IsDirty)
        {
            DirtyChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// One undo/redo step: the page list, the annotation store and the form values to restore and their state id (for
    /// the dirty flag), plus the pages to select before (undo) and after (redo) the operation. Page, annotation and form
    /// operations share this one history; <see cref="Kind"/> tells which part the step changed (and which event to raise).
    /// </summary>
    private sealed record HistoryEntry(PageRef[] Pages, int StateId, string Description, int[] SelectionBefore, int[] SelectionAfter, AnnotationStore Annotations, FormFieldValueStore Forms, EditKind Kind);

    private enum EditKind
    {
        Pages,
        Annotations,
        Forms,
    }
}

/// <summary>Describes a change of form values.</summary>
public sealed class FormValuesChangedEventArgs : EventArgs
{
    public FormValuesChangedEventArgs(string description, IReadOnlyList<FormFieldKey> fields)
    {
        Description = description;
        Fields = fields;
    }

    public string Description { get; }

    /// <summary>Fields whose values changed.</summary>
    public IReadOnlyList<FormFieldKey> Fields { get; }
}

/// <summary>Describes a change of the annotations.</summary>
public sealed class AnnotationsChangedEventArgs : EventArgs
{
    public AnnotationsChangedEventArgs(string description, IReadOnlyList<PageRef> pages)
    {
        Description = description;
        Pages = pages;
    }

    public string Description { get; }

    /// <summary>Source pages (store keys) whose annotations changed.</summary>
    public IReadOnlyList<PageRef> Pages { get; }
}
