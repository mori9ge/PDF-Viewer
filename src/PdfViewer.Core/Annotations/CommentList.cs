using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Annotations;

/// <summary>A comment in the list of all comments (decision 188).</summary>
/// <param name="Page">Page of the list it stands on; a page that is there twice shows its comments twice.</param>
/// <param name="Key">Its source page (<see cref="AnnotationStore.Key"/>).</param>
public sealed record CommentListEntry(int Page, PageRef Key, Annotation Comment);

/// <summary>All comments of a document in the order the keyboard reaches them: page by page, from top to bottom.</summary>
/// <param name="Unread">Source pages whose annotations were never read, in page order: their comments are still missing.</param>
public sealed record CommentList(IReadOnlyList<CommentListEntry> Entries, IReadOnlyList<PageRef> Unread)
{
    public static readonly CommentList Empty = new(Array.Empty<CommentListEntry>(), Array.Empty<PageRef>());

    /// <param name="annotations">The annotations of a source page, or null if they were not read yet.</param>
    public static CommentList Build(IReadOnlyList<PageRef> pages, Func<PageRef, PageAnnotations?> annotations)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(annotations);
        var entries = new List<CommentListEntry>();
        var unread = new List<PageRef>();
        var seen = new HashSet<PageRef>();
        for (var i = 0; i < pages.Count; i++)
        {
            var key = AnnotationStore.Key(pages[i]);
            if (annotations(key) is not { } read)
            {
                if (seen.Add(key))
                {
                    unread.Add(key);
                }

                continue;
            }

            if (read.Comments.Count > 0)
            {
                var page = i;
                entries.AddRange(CommentNavigation.InOrder(read.Comments).Select(c => new CommentListEntry(page, key, c)));
            }
        }

        return new CommentList(entries, unread);
    }
}
