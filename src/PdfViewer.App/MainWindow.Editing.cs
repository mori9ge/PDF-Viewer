using System.IO;
using System.Windows;
using System.Windows.Input;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;

namespace PdfViewer.App;

/// <summary>
/// Page editing: delete (Del in the sidebar), rotate (Ctrl+L / Ctrl+R), undo/redo (Ctrl+Z / Ctrl+Y). Operations
/// apply to the pages selected in the sidebar, or to the current page if nothing is selected. The model
/// (<see cref="PageListModel"/>) does the work; the views follow its Changed event.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand DeletePagesCommand = new("Seiten löschen", nameof(DeletePagesCommand), typeof(MainWindow));
    public static readonly RoutedUICommand RotateLeftCommand = new("Nach links drehen", nameof(RotateLeftCommand), typeof(MainWindow));
    public static readonly RoutedUICommand RotateRightCommand = new("Nach rechts drehen", nameof(RotateRightCommand), typeof(MainWindow));
    public static readonly RoutedUICommand Rotate180Command = new("180° drehen", nameof(Rotate180Command), typeof(MainWindow));
    public static readonly RoutedUICommand RotateAllRightCommand = new("Alle Seiten rechts drehen", nameof(RotateAllRightCommand), typeof(MainWindow));
    public static readonly RoutedUICommand RotateAllLeftCommand = new("Alle Seiten links drehen", nameof(RotateAllLeftCommand), typeof(MainWindow));

    private void InitializeEditing()
    {
        InitializeRotation();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (_, _) => _session?.Model.Undo(), (_, e) => e.CanExecute = CanEdit && _session!.Model.CanUndo));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Redo, (_, _) => _session?.Model.Redo(), (_, e) => e.CanExecute = CanEdit && _session!.Model.CanRedo));
        CommandBindings.Add(new CommandBinding(DeletePagesCommand, (_, _) => DeleteTargetPages(), (_, e) => e.CanExecute = CanEdit && _session!.PageCount > 1));
        CommandBindings.Add(new CommandBinding(RotateLeftCommand, (_, _) => RotateTargetPages(-90), (_, e) => e.CanExecute = CanEdit));
        CommandBindings.Add(new CommandBinding(RotateRightCommand, (_, _) => RotateTargetPages(90), (_, e) => e.CanExecute = CanEdit));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Redo, Key.Y, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(RotateLeftCommand, Key.L, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(RotateRightCommand, Key.R, ModifierKeys.Control));

        Thumbnails.CanEditPages = () => CanEdit;

        // Del deletes pages only while the sidebar has the focus (in the main view it has no meaning).
        Thumbnails.InputBindings.Add(new KeyBinding(DeletePagesCommand, Key.Delete, ModifierKeys.None));
    }

    /// <summary>Editing is possible with an open document and while no save is running.</summary>
    private bool CanEdit => _session is not null && !IsSaving;

    /// <summary>Pages an operation applies to: the sidebar selection, or the current page.</summary>
    private IReadOnlyList<int> TargetPages()
    {
        if (Thumbnails.Selection.Count > 0)
        {
            return Thumbnails.Selection.SelectedPages.ToList();
        }

        return Canvas.CurrentPage >= 0 ? new[] { Canvas.CurrentPage } : Array.Empty<int>();
    }

    private void DeleteTargetPages()
    {
        if (_session is not { } session)
        {
            return;
        }

        var pages = TargetPages();
        if (pages.Count >= session.PageCount)
        {
            SetStatus("Mindestens eine Seite muss erhalten bleiben");
            return;
        }

        session.Model.Delete(pages);
    }

    private void RotateTargetPages(int degrees) => _session?.Model.Rotate(TargetPages(), degrees);

    /// <summary>
    /// Hooks the active session (title with "*", status messages, busy state) and unhooks the one before, so an
    /// inactive tab never writes into the window.
    /// </summary>
    private void AttachModel(DocumentSession? old, DocumentSession? session)
    {
        if (old is not null)
        {
            old.StateChanged -= OnActiveSessionStateChanged;
            old.Model.AnnotationsChanged -= OnActiveAnnotationsChanged;
            old.Model.Changed -= OnActiveModelChanged;
            old.Model.HistoryChanged -= OnActiveHistoryChanged;
            old.AnnotationsImported -= OnActiveAnnotationsImported;
        }

        if (session is not null)
        {
            session.StateChanged += OnActiveSessionStateChanged;
            session.Model.AnnotationsChanged += OnActiveAnnotationsChanged;
            session.Model.Changed += OnActiveModelChanged;
            session.Model.HistoryChanged += OnActiveHistoryChanged;
            session.AnnotationsImported += OnActiveAnnotationsImported;
        }

        Canvas.AnnotationsLocked = session?.IsSaving == true;
        UpdateTitle();
        UpdateHistoryButtons(); // undo/redo show the new active document's history (O2.5)
    }

    /// <summary>Any thread, under the PDFium lock: only post.</summary>
    private void OnActiveAnnotationsImported(Core.Documents.PageRef page) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, QueueCommentList);

    private void OnActiveSessionStateChanged(object? sender, EventArgs e)
    {
        QueueCommentList(); // after saving the pages belong to the new file
        // The saved state must be unambiguous: no annotation edits while the sources are rewritten.
        Canvas.AnnotationsLocked = _session?.IsSaving == true;
        UpdateTitle();
        UpdateHistoryButtons(); // disabled while saving
        CommandManager.InvalidateRequerySuggested();
    }

    private void OnActiveAnnotationsChanged(object? sender, AnnotationsChangedEventArgs e)
    {
        QueueCommentList();
        SetStatus(e.Description);
        CommandManager.InvalidateRequerySuggested();
    }

    private void OnActiveModelChanged(object? sender, PageListChangedEventArgs e)
    {
        QueueCommentList();
        if (!e.IsReset)
        {
            SetStatus(e.Description);
        }

        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateTitle()
    {
        // "<Dateiname>* – PDF-Viewer" of the active tab (also while it loads); the star marks unsaved changes.
        if (_tabs.ActiveTab is not { } tab)
        {
            Title = "PDF-Viewer";
            return;
        }

        var dirty = tab.IsDirty ? "*" : string.Empty;
        Title = $"{tab.DisplayName}{dirty} – PDF-Viewer";
    }

    /// <summary>True while the active document's sources are rewritten (save, extract, print assembly): editing it is blocked, viewing is not.</summary>
    private bool IsSaving => _session?.IsSaving == true;
}
