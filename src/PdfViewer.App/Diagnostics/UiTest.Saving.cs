using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using PdfViewer.Core.Documents;
using PdfViewer.Core.IO;
using PdfViewer.Pdfium;

namespace PdfViewer.App.Diagnostics;

/// <summary>Saving scenarios on a copy of the test document: edit, save, cancel, save as.</summary>
internal sealed partial class UiTest
{
    private static readonly int[] FirstTwo = { 0, 1 };
    private static readonly int[] FirstPage = { 0 };

    private async Task SavingScenariosAsync(string? secondPdf)
    {
        var dir = Path.Combine(_outDir, "save");
        Directory.CreateDirectory(dir);
        var copy = Path.Combine(dir, "bearbeitet.pdf");
        File.Copy(_firstPdf!, copy, overwrite: true);
        await _window.OpenFileForTestAsync(copy);
        Canvas.SetZoom(0.5);
        await WaitIdleAsync();
        var model = Session.Model;

        // Edit: move pages 1-2 behind page 4, rotate the new first page, delete the last page, insert the second PDF.
        model.Move(FirstTwo, 4);
        model.Rotate(FirstPage, 90);
        model.Delete(new[] { model.Count - 1 });
        if (secondPdf is not null)
        {
            await _window.InsertFilesAsync(new[] { secondPdf }, 3);
        }

        var expected = model.Pages.ToArray();
        Log($"before save: {model.Count} pages, dirty {model.IsDirty}, title \"{_window.Title}\"");

        // Cancel right away: the file must stay byte-identical.
        var hashBefore = Hash(copy);
        var cancelTask = _window.SaveAsync(saveAs: false);
        await Task.Delay(1);
        CancelSaveForTest();
        var canceledResult = await cancelTask;
        Log($"save canceled: result {canceledResult}, file unchanged {Hash(copy).SequenceEqual(hashBefore)}, dirty {model.IsDirty}");

        // Save for real (after everything visible was rendered): carried-over caches mean nothing is rendered again.
        await WaitIdleAsync();
        var pagesBefore = Session.Model.Pages.ToList();
        var cachedBeforeSave = Session.Tiles.GetKeysByRecency()
            .SelectMany(k => Enumerable.Range(0, pagesBefore.Count).Where(i => pagesBefore[i] == k.Page).Select(i => (i, k.Col, k.Row, k.ZoomLevel)))
            .ToHashSet();
        var renderedAfterSave = new System.Collections.Concurrent.ConcurrentBag<Core.Rendering.TileKey>();
        var session = Session;
        void OnTile(Core.Rendering.TileKey key) => renderedAfterSave.Add(key);
        session.TileReady += OnTile;
        var tilesBefore = Session.Perf.TilesRendered;
        var sw = Stopwatch.StartNew();
        var saved = await _window.SaveAsync(saveAs: false);
        var saveMs = sw.ElapsedMilliseconds;
        await WaitIdleAsync();
        session.TileReady -= OnTile;
        var pagesAfter = Session.Model.Pages.ToList();
        var renderedAgain = renderedAfterSave.Count(k => cachedBeforeSave.Contains((pagesAfter.IndexOf(k.Page), k.Col, k.Row, k.ZoomLevel)));
        Log($"save: {saved} in {saveMs} ms, dirty {model.IsDirty}, title \"{_window.Title}\", tiles rendered after save {Session.Perf.TilesRendered - tilesBefore} (of them already cached before under the old source: {renderedAgain}), temp leftovers {Directory.GetFiles(dir, "*" + AtomicFileWriter.TempMarker + "*").Length}");
        CaptureWindow("50-after-save");

        using (var check = PdfiumDocument.Open(copy))
        {
            var firstLines = Enumerable.Range(0, 6).Select(p => FirstLineOf(check, p)).ToList();
            Log($"saved file: {check.PageCount} pages (expected {expected.Length}), rotation page 1 {check.GetPageRotation(0)}, first lines: {string.Join(" | ", firstLines)}");
        }

        // Save As into a new file.
        var other = Path.Combine(dir, "kopie.pdf");
        var savedAs = await _window.SaveAsync(saveAs: true, targetOverride: other);
        Log($"save as: {savedAs}, exists {File.Exists(other)}, document file now {Path.GetFileName(Session.FilePath)}, title \"{_window.Title}\"");
    }

    private void CancelSaveForTest() => _window.CancelSaveForTest();

    private static byte[] Hash(string path) => SHA256.HashData(File.ReadAllBytes(path));

    private static string FirstLineOf(PdfiumDocument doc, int page)
    {
        var text = doc.GetPageText(page, CancellationToken.None);
        if (text.Lines.Count == 0)
        {
            return "(leer)";
        }

        var line = text.GetText(text.Lines[0].Start, text.Lines[0].End);
        return line.Length > 28 ? line[..28] : line;
    }
}
