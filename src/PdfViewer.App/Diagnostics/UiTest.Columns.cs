using System.IO;
using PdfViewer.Core.Text;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Decision 102: text columns (needs <c>samples/columns.pdf</c>, a table of five narrow text columns). Ctrl+A copies the
/// columns one after the other with every paragraph intact; a drag from column 1 into column 2 selects the rest of
/// column 1 and the start of column 2 and nothing of the other columns; the highlight stays in these two columns.
/// </summary>
internal sealed partial class UiTest
{
    /// <summary>Same text as in New-SamplePdfs.ps1 and ColumnPdf of the integration tests.</summary>
    private static readonly string[] ColumnHeads = { "Alleintaeter", "Mittelbarer Taeter", "Mittaeter", "Anstifter", "Gehilfe" };

    private static readonly string[][] ColumnParagraphs =
    {
        new[] { "A hat den Tatbestand selbst verwirklicht und ist deshalb unmittelbarer Taeter.", "Haeufig wird hierfuer auch der Begriff des Alleintaeters verwendet." },
        new[] { "Die Schwester verabreicht dem Patienten die Spritze, die ihn wie geplant toetet.", "A hat die Spritze nicht selbst gesetzt und ist mittelbarer Taeter." },
        new[] { "T und U planen gemeinsam, O festzuhalten und ihm die Tasche wegzunehmen.", "Gemeinschaftlich haben sie den Raub begangen und sind Mittaeter." },
        new[] { "M beauftragt den K gegen Geld, die Ehefrau des M zu toeten. K fuehrt die Tat aus.", "M hat die Tat nicht selbst begangen und ist Anstifter." },
        new[] { "D will einen Diebstahl begehen, findet aber seinen Dietrich nicht. F leiht ihm seinen.", "F hat die Tat nur gefoerdert und ist deshalb Gehilfe." },
    };

    private async Task ColumnsScenarioAsync()
    {
        var path = Path.Combine(Path.GetDirectoryName(_firstPdf!)!, "columns.pdf");
        if (!File.Exists(path))
        {
            Log("columns: samples/columns.pdf missing (run New-SamplePdfs.ps1)");
            return;
        }

        await _window.OpenFileForTestAsync(path);
        Canvas.SetZoom(1.0); // the whole page width in view: no drag point outside the canvas (that would start the autoscroll)
        Canvas.GoToPage(0);
        Canvas.SetHorizontalOffset(0);
        await WaitIdleAsync();
        var text = await Session.Text.GetAsync(0);

        // Ctrl+A: every paragraph intact (no line runs across columns), columns in reading order.
        Canvas.SelectAll();
        var all = await SelectedTextAsync();
        var expected = Enumerable.Range(0, ColumnHeads.Length).SelectMany(c => ColumnParagraphs[c].Prepend(ColumnHeads[c])).ToList();
        var positions = expected.Select(p => all.IndexOf(p, StringComparison.Ordinal)).ToList();
        var intact = positions.Count(p => p >= 0);
        var ordered = positions.All(p => p >= 0) && positions.Zip(positions.Skip(1)).All(p => p.First < p.Second);
        var mixedLines = all.Split(Environment.NewLine).Count(line => ColumnHeads.Count(h => line.Contains(h, StringComparison.Ordinal)) > 1);
        Log($"columns select all: blocks {text.Streams[0].BlockCount}, paragraphs intact {intact}/{expected.Count}, columns in order {ordered}, lines across columns {mixedLines}");
        Log($"columns copied text: \"{Shorten(all)}\"");
        await RenderFrameAsync();
        Capture("columns-select-all");
        Canvas.Selection.Clear();

        // Drag from the third line of column 1 to the end of the second line of column 2.
        var heads = ColumnHeads.Select(h => text.Lines.FirstOrDefault(l => text.GetText(l.Start, l.End) == h)).ToList();
        if (heads.Any(h => h is null))
        {
            Log("columns drag: FAILED, column heads not found as lines");
            return;
        }

        List<TextLine> Body(int c)
        {
            var left = heads[c]!.Bounds.Left;
            return text.Lines.Where(l => Math.Abs(l.Bounds.Left - left) < 1 && l.Bounds.Top > heads[c]!.Bounds.Bottom + 2).ToList();
        }

        var col1 = Body(0);
        var col2 = Body(1);
        await DragAsync(text, col1[2], 0.0, col2[1], 1.0);
        var selected = await SelectedTextAsync();
        var others = new[] { "Raub", "Anstifter", "Gehilfe", "Dietrich", "Hinweis", "Tabelle" };
        var foreign = others.Where(w => selected.Contains(w, StringComparison.Ordinal)).ToList();
        var col2Right = heads[1]!.Bounds.Left + (18 * 4.8);
        var rects = Canvas.Selection.GetPageRange(0, text) is { } range ? text.GetRangeRects(range.Start, range.End) : new List<Core.RectD>();
        Log($"columns drag 1->2: starts with line 3 of column 1 {selected.StartsWith(text.GetText(col1[2].Start, col1[2].End), StringComparison.Ordinal)}, rest of column 1 {selected.Contains(ColumnParagraphs[0][1], StringComparison.Ordinal)}, ends in column 2 {selected.EndsWith(text.GetText(col2[1].Start, col2[1].End), StringComparison.Ordinal)}, words of other columns {foreign.Count}, highlight within columns 1-2 {rects.Count > 0 && rects.All(r => r.Right <= col2Right + 2)}");
        Log($"columns drag text: \"{Shorten(selected)}\", ends with \"{selected[Math.Max(0, selected.Length - 30)..]}\"");
        Capture("columns-drag");
        Canvas.Selection.Clear();
    }
}
