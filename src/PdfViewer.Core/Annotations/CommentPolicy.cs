namespace PdfViewer.Core.Annotations;

/// <summary>What closing the comment card does.</summary>
public enum CommentAction
{
    /// <summary>Nothing: no text for a new comment, or no change.</summary>
    None,

    /// <summary>The marks and the comment are added.</summary>
    Add,

    /// <summary>The comment gets the new text.</summary>
    Change,

    /// <summary>The comment goes, the mark stays: the user emptied the text but deleted nothing.</summary>
    ClearText,
}

/// <summary>Decides when a comment is made, changed or dropped, and which ones can be edited (decisions 181, 182).</summary>
public static class CommentPolicy
{
    /// <param name="isNew">The place was only just marked; nothing of it is in the document.</param>
    /// <param name="before">The comment so far.</param>
    /// <param name="text">What the card holds now.</param>
    public static CommentAction OnClose(bool isNew, string before, string text)
    {
        var after = CommentText.Normalize(text);
        if (string.IsNullOrWhiteSpace(after))
        {
            return isNew || string.IsNullOrWhiteSpace(before) ? CommentAction.None : CommentAction.ClearText;
        }

        return isNew ? CommentAction.Add : string.Equals(after, before, StringComparison.Ordinal) ? CommentAction.None : CommentAction.Change;
    }

    /// <summary>The annotation can get a comment, or its comment can be changed.</summary>
    public static bool CanEdit(Annotation annotation) => annotation is HighlightAnnotation or InkAnnotation && !annotation.IsReadOnly;

    /// <summary>"Löschen" also removes the mark. A drawing stays: it means something without its comment.</summary>
    public static bool DeletesMark(Annotation annotation) => annotation is HighlightAnnotation;

    /// <summary>The marks of a new comment with its text: it belongs to the first one, a selection over a page break has several.</summary>
    public static IReadOnlyList<T> Attach<T>(IReadOnlyList<T> marks, string text, Func<T, string, T> withComment)
    {
        ArgumentNullException.ThrowIfNull(marks);
        ArgumentNullException.ThrowIfNull(withComment);
        return marks.Select((mark, i) => i == 0 ? withComment(mark, CommentText.Normalize(text)) : mark).ToArray();
    }
}
