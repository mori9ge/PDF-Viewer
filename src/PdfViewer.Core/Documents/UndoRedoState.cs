namespace PdfViewer.Core.Documents;

/// <summary>
/// State of the undo and redo buttons (phase O2.5): enabled and tooltip, from the central history of the active
/// document (<see cref="PageListModel"/>: pages, rotations, annotations, form values). Disabled without a document and
/// while it is saved, exported or printed (like Ctrl+Z/Ctrl+Y).
/// </summary>
public readonly record struct UndoRedoState(bool CanUndo, bool CanRedo, string UndoToolTip, string RedoToolTip)
{
    public const string UndoTitle = "Rückgängig";
    public const string RedoTitle = "Wiederherstellen";
    public const string UndoShortcut = "Strg+Z";
    public const string RedoShortcut = "Strg+Y";

    public static UndoRedoState None { get; } = From(null, canEdit: false);

    /// <param name="model">The active document's history; null without a document.</param>
    /// <param name="canEdit">False while the document is being saved, exported or printed.</param>
    public static UndoRedoState From(PageListModel? model, bool canEdit)
    {
        var canUndo = canEdit && model is { CanUndo: true };
        var canRedo = canEdit && model is { CanRedo: true };
        return new UndoRedoState(
            canUndo,
            canRedo,
            ToolTip(UndoTitle, canUndo ? model!.UndoDescription : null, UndoShortcut),
            ToolTip(RedoTitle, canRedo ? model!.RedoDescription : null, RedoShortcut));
    }

    /// <summary>"Rückgängig: Markierung hinzufügen (Strg+Z)", or "Rückgängig (Strg+Z)" without a description.</summary>
    public static string ToolTip(string title, string? description, string shortcut) =>
        string.IsNullOrWhiteSpace(description) ? $"{title} ({shortcut})" : $"{title}: {description} ({shortcut})";
}
