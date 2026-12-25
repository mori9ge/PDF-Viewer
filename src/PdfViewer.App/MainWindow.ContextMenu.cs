using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PdfViewer.App.Documents;
using PdfViewer.App.Viewing;
using PdfViewer.Core.Documents;
using PdfViewer.Core.Forms;
using PdfViewer.Core.IO;
using PdfViewer.Core.Security;
using PdfViewer.Core.Sessions;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App;

/// <summary>
/// Context menu of the sidebar: extract the selected pages into a new PDF, delete, rotate, insert from file, select
/// all, thumbnail size. All entries are commands, so shortcuts and enabled states match the keyboard.
/// </summary>
public partial class MainWindow
{
    public static readonly RoutedUICommand ExtractPagesCommand = new("Seiten extrahieren", nameof(ExtractPagesCommand), typeof(MainWindow));

    private void InitializeContextMenu()
    {
        CommandBindings.Add(new CommandBinding(ExtractPagesCommand, (_, _) => ExtractPagesAsync().Forget("extract pages"), (_, e) => e.CanExecute = _session is not null && TargetPages().Count > 0));
        InputBindings.Add(new KeyBinding(ExtractPagesCommand, Key.E, ModifierKeys.Control | ModifierKeys.Shift));

        MenuItem Item(string header, ICommand command, string? gesture = null) =>
            new() { Header = header, Command = command, CommandTarget = Thumbnails, InputGestureText = gesture ?? string.Empty };

        var size = new MenuItem { Header = "Miniaturgröße" };
        var sizeNames = new[] { "Klein", "Mittel", "Groß" };
        for (var step = 0; step < sizeNames.Length; step++)
        {
            var s = step;
            var item = new MenuItem { Header = sizeNames[s], IsCheckable = true };
            item.Click += (_, _) => Thumbnails.SizeStep = s;
            size.Items.Add(item);
        }

        var menu = new ContextMenu();
        menu.Items.Add(Item("Seiten extrahieren als …", ExtractPagesCommand, "Strg+Umschalt+E"));
        menu.Items.Add(Item("Drucken …", ApplicationCommands.Print, "Strg+P"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Löschen", DeletePagesCommand, "Entf"));
        menu.Items.Add(new Separator());
        foreach (var rotate in CreateRotateItems(Thumbnails))
        {
            menu.Items.Add(rotate);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Einfügen aus Datei …", InsertFilesCommand, "Strg+I"));
        menu.Items.Add(Item("Einfügen aus der Zwischenablage", ApplicationCommands.Paste, "Strg+V"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Alle auswählen", ApplicationCommands.SelectAll, "Strg+A"));
        menu.Items.Add(size);
        menu.Opened += (_, _) =>
        {
            for (var i = 0; i < size.Items.Count; i++)
            {
                ((MenuItem)size.Items[i]).IsChecked = i == Thumbnails.SizeStep;
            }
        };
        Thumbnails.ContextMenu = menu;
    }

    /// <summary>Saves the selected pages (or the current page) as a new PDF, in the background.</summary>
    private async Task ExtractPagesAsync()
    {
        if (_session is not { } session)
        {
            return;
        }

        var indices = TargetPages().Order().ToList();
        if (indices.Count == 0)
        {
            return;
        }

        var baseName = AppTempFolder.SafeFileName(Path.GetFileNameWithoutExtension(session.FilePath), 80);
        var dialog = new SaveFileDialog
        {
            Title = "Seiten extrahieren als",
            Filter = "PDF-Dokumente (*.pdf)|*.pdf",
            FileName = PageRangeFormatter.ExportFileName(baseName, indices.Select(i => i + 1).ToList()),
            InitialDirectory = Path.GetDirectoryName(session.FilePath),
            AddExtension = true,
            DefaultExt = ".pdf",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var target = dialog.FileName;
        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(session.FilePath), StringComparison.OrdinalIgnoreCase))
        {
            MessageDialog.Show(this, "Seiten extrahieren", "Die Seiten können nicht in die geöffnete Datei selbst extrahiert werden. Bitte einen anderen Namen wählen.", MessageKind.Information);
            return;
        }

        await ExtractPagesToAsync(session, indices, target);
    }

    /// <summary>
    /// "Seiten extrahieren" after the file dialog (also the UI test): pages <paramref name="indices"/> as shown, protected
    /// by default if the document is (decisions 113/114). True if the file was written.
    /// </summary>
    internal async Task<bool> ExtractPagesToAsync(DocumentSession session, IReadOnlyList<int> indices, string target)
    {
        if (!await MayWriteAsync(session, "Seiten extrahieren", opensHere: false))
        {
            return false;
        }

        var pages = indices.Select(i => session.Model.Pages[i]).ToList(); // as shown, including unsaved changes
        if (await ResolveProtectionAsync(session, ProtectionOperation.Extract, target) is not { } security)
        {
            return false;
        }

        return await ExtractToAsync(session, pages, target, security);
    }

    /// <summary>
    /// Writes <paramref name="pages"/> into <paramref name="target"/> (atomic, background, with progress), encrypted as
    /// <paramref name="security"/> says (null: not protected; refused for protected documents, decision 114). Encrypted
    /// output is assembled in memory, so the temporary file next to the target holds only the encrypted file.
    /// </summary>
    internal async Task<bool> ExtractToAsync(DocumentSession session, IReadOnlyList<PageRef> pages, string target, OutputSecurity? security = null)
    {
        if (session.IsSaving || session.IsDisposed)
        {
            return false;
        }

        security ??= OutputSecurity.NotProtected;
        if (security.IsEncrypted)
        {
            ProtectedDocuments.Shared.Register(target); // never named in the log or the last opened files (decision 119)
        }

        using var operation = session.Tasks.Begin(SessionTaskKind.Export);
        session.IsSaving = true; // sources must stay unchanged while assembling
        ShowSaveProgress(session, operation, $"{pages.Count} Seite(n) extrahieren …");
        try
        {
            security.EnsureFits(session.Protection);
            var assembler = new PdfiumAssembler(session.Sources);
            var progress = new Progress<double>(p => ReportSaveProgress(session, p));
            await session.WhenFormModelsLoadedAsync();
            var options = session.ExportOptions(_settings.FlattenFormsOnSave);
            var plan = FormSavePlan.NoForms;
            await Task.Run(() => AtomicFileWriter.Write(
                target,
                (stream, ct) => plan = DocumentSaver.Assemble(assembler, pages, options, stream, security, progress, ct),
                path => SandboxedDocument.OpenWritten(path, security.Password, pages.Count).Dispose(),
                operation.Token));
            SetStatus($"{pages.Count} Seite(n) gespeichert: {Path.GetFileName(target)}{(security.IsEncrypted ? ", passwortgeschützt (AES-256)" : string.Empty)}{FormPlanNote(plan)}");
            return true;
        }
        catch (OperationCanceledException)
        {
            SetStatus("Extrahieren abgebrochen");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLog.Error($"extract {target} failed", ex);
            SetStatus("Extrahieren fehlgeschlagen");
            ShowWarning("Extrahieren fehlgeschlagen", $"{Path.GetFileName(target)}\n\n{ex.Message}\n\nEs wurde keine Datei geschrieben.");
        }
        finally
        {
            session.IsSaving = false;
            HideSaveProgress(session);
            CommandManager.InvalidateRequerySuggested();
        }

        return false;
    }
}
