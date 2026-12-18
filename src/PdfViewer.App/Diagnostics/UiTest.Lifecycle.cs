using System.IO;
using PdfViewer.App.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Leak check for the editing features: repeatedly open, insert (PDF and image), export dragged pages, save and
/// close. Afterwards memory must not grow, all PDFium documents of closed sessions must be closed, and no temporary
/// save file may remain (drag exports stay until the application exits, by design).
/// </summary>
internal sealed partial class UiTest
{
    private static readonly int[] ExportedPages = { 0, 1 };

    private async Task LifecycleScenarioAsync(string? secondPdf)
    {
        var dir = Path.Combine(_outDir, "lifecycle");
        Directory.CreateDirectory(dir);
        var image = Path.Combine(_outDir, "drop", "foto.png");
        var before = MeasureMemory();
        var liveBefore = PdfiumDocument.LiveCount;
        for (var i = 0; i < 5; i++)
        {
            var copy = Path.Combine(dir, $"zyklus{i}.pdf");
            File.Copy(_firstPdf!, copy, overwrite: true);
            await _window.OpenFileForTestAsync(copy);
            await WaitIdleAsync();
            var files = new List<string> { image };
            if (secondPdf is not null)
            {
                files.Add(secondPdf);
            }

            await _window.InsertFilesAsync(files, 2);
            DragExport.Create(Session.Sources, ExportedPages.Select(p => Session.Model.Pages[p]).ToList(), ExportedPages, copy);
            await _window.SaveAsync(saveAs: false);
            await WaitIdleAsync();
        }

        await _window.OpenFileForTestAsync(_firstPdf!);
        await WaitIdleAsync();
        await Task.Delay(500); // sources of closed sessions are disposed in the background
        var after = MeasureMemory();
        var leftovers = Directory.GetFiles(dir, "*" + AtomicFileWriter.TempMarker + "*").Length;
        var dragExports = Directory.Exists(AppTempFolder.Default.Root) ? Directory.GetFiles(AppTempFolder.Default.Root, "*.pdf", SearchOption.AllDirectories).Length : 0;
        Log($"lifecycle 5x open+insert+export+save: managed {before.Managed:F1} -> {after.Managed:F1} MB, private {before.Private:F1} -> {after.Private:F1} MB, " +
            $"open PDFium documents {liveBefore} -> {PdfiumDocument.LiveCount} (current session: {Session.Sources.Count}), temp save leftovers {leftovers}, drag exports until exit {dragExports}");
    }
}
