namespace PdfViewer.Core.Annotations;

/// <summary>Order in which the keyboard reaches the comments of a page: from top to bottom, then from left to right.</summary>
public static class CommentNavigation
{
    public static IEnumerable<Annotation> InOrder(IReadOnlyList<Annotation> comments) => comments.OrderBy(c => c.Bounds.Top).ThenBy(c => c.Bounds.Left).ThenBy(c => c.Id);

    /// <param name="comments">The comments of one page.</param>
    /// <param name="after">The comment left behind; null: from the beginning.</param>
    /// <returns>The next one, or null if the page has no further one.</returns>
    public static Annotation? Next(IReadOnlyList<Annotation> comments, long? after)
    {
        ArgumentNullException.ThrowIfNull(comments);
        var ordered = InOrder(comments).ToList();
        var index = after is { } id ? ordered.FindIndex(c => c.Id == id) : -1;
        return index + 1 < ordered.Count ? ordered[index + 1] : null;
    }
}
