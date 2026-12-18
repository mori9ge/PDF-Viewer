using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Diagnostics;
using PdfViewer.Core.Documents;
using PdfViewer.Pdfium;

namespace PdfViewer.App;

/// <summary>
/// Inserting PDFs and images as new source documents. Files are read and converted in the background; every file
/// becomes its own source (opened from memory, the file stays unlocked). Password-protected, damaged or unreadable
/// files are reported, the others are inserted anyway, as one undoable step.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand InsertFilesCommand = new("Einfügen aus Datei", nameof(InsertFilesCommand), typeof(MainWindow));

    private void InitializeInsert()
    {
        CommandBindings.Add(new CommandBinding(InsertFilesCommand, (_, _) => InsertFromDialogAsync().Forget("insert files"), (_, e) => e.CanExecute = !IsSaving));
        InputBindings.Add(new KeyBinding(InsertFilesCommand, Key.I, ModifierKeys.Control));
    }

    /// <summary>Insertion slot for commands without a drop position: after the selection, else after the current page.</summary>
    private int DefaultInsertIndex()
    {
        if (_session is null)
        {
            return 0;
        }

        if (Thumbnails.Selection.Count > 0)
        {
            return Thumbnails.Selection.SelectedPages.Max() + 1;
        }

        return Canvas.CurrentPage >= 0 ? Canvas.CurrentPage + 1 : _session.PageCount;
    }

    private async Task InsertFromDialogAsync()
    {
        var dialog = new OpenFileDialog { Title = "Seiten einfügen", Filter = InsertableFiles.DialogFilter, Multiselect = true };
        if (dialog.ShowDialog(this) == true)
        {
            await InsertFilesAsync(dialog.FileNames, DefaultInsertIndex());
        }
    }

    /// <summary>
    /// Inserts PDFs and images before <paramref name="index"/>. Without an open document the first file is opened
    /// and the others are appended. Unsupported file types are ignored and reported in the status bar.
    /// </summary>
    internal async Task InsertFilesAsync(IEnumerable<string> paths, int index)
    {
        var (supported, unsupported) = InsertableFiles.Partition(paths);
        if (unsupported.Count > 0)
        {
            SetStatus("I" + IgnoredNote(unsupported)[1..]);
        }

        if (supported.Count == 0)
        {
            return;
        }

        if (_session is null)
        {
            // No document yet (or the active tab is still loading): the first file becomes a new tab, the others are appended.
            if (InsertableFiles.Classify(supported[0]) == InsertableKind.Pdf)
            {
                await _tabs.OpenAsync(supported[0]);
            }
            else
            {
                await OpenImagesAsDocumentAsync(supported.Take(1).ToList());
            }

            supported = supported.Skip(1).ToList();
            index = _session?.PageCount ?? 0;
            if (supported.Count == 0 || _session is null)
            {
                return;
            }
        }

        var session = _session;
        SetStatus(supported.Count == 1 ? $"{Path.GetFileName(supported[0])} wird eingefügt …" : $"{supported.Count} Dateien werden eingefügt …");
        var (loaded, errors, declined) = await Task.Run(() => SourceLoader.Load(supported, CreateConsent));

        if (session.IsDisposed || session.IsSaving)
        {
            // The document was closed (or a save started) meanwhile: discard what was loaded.
            foreach (var l in loaded)
            {
                l.Document.Dispose();
            }

            return;
        }

        var pages = new List<PageRef>();
        foreach (var l in loaded)
        {
            var source = session.Sources.Add(l.Document, l.Name, l.Path);
            pages.AddRange(session.Sources.PagesOf(source.Id));
        }

        if (pages.Count > 0)
        {
            session.Model.Insert(pages, Math.Clamp(index, 0, session.PageCount));
            SetStatus((errors.Count == 0
                ? $"{pages.Count} Seite(n) aus {loaded.Count} Datei(en) eingefügt"
                : $"{pages.Count} Seite(n) eingefügt, {errors.Count} Datei(en) mit Fehler") + (unsupported.Count > 0 ? " · " + IgnoredNote(unsupported) : string.Empty));
        }
        else if (declined.Count > 0 && errors.Count == 0)
        {
            SetStatus("Einfügen abgebrochen");
        }

        // Nothing was inserted for the failed and declined files: pages, tabs and undo history stay as they were.
        if (errors.Count > 0)
        {
            ShowWarning("Nicht alle Dateien konnten eingefügt werden", string.Join(Environment.NewLine + Environment.NewLine, errors));
        }
    }


    private static string IgnoredNote(IReadOnlyList<string> unsupported) =>
        $"ignoriert (nicht unterstützt): {string.Join(", ", unsupported.Select(Path.GetFileName))}";
}
