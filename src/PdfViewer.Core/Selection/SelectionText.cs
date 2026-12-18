using System.Text;
using PdfViewer.Core.Text;

namespace PdfViewer.Core.Selection;

/// <summary>Builds the copyable text of a selection, loading missing page texts asynchronously.</summary>
public static class SelectionText
{
    /// <param name="selection">The selection.</param>
    /// <param name="loadPage">Returns the text of a page (from cache or loaded in the background).</param>
    /// <param name="cancellationToken">Cancels loading.</param>
    public static async Task<string> BuildAsync(
        SelectionModel selection,
        Func<int, CancellationToken, Task<PageText>> loadPage,
        CancellationToken cancellationToken = default)
    {
        if (selection.Range is not { } range)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var anyPage = false;
        for (var page = range.Start.Page; page <= range.End.Page; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = await loadPage(page, cancellationToken).ConfigureAwait(false);
            if (!text.HasText || selection.GetPageRange(page, text) is not { } r)
            {
                continue;
            }

            if (anyPage)
            {
                sb.Append(Environment.NewLine);
            }

            text.AppendText(sb, r.Start, r.End);
            anyPage = true;
        }

        return sb.ToString();
    }

    /// <summary>Synchronous variant for when all page texts are already available.</summary>
    public static string Build(SelectionModel selection, Func<int, PageText> getPage) =>
        BuildAsync(selection, (p, _) => Task.FromResult(getPage(p))).GetAwaiter().GetResult();
}
