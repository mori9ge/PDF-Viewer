namespace PdfViewer.Core.Annotations;

/// <summary>What closing the comment card does.</summary>
public enum CommentAction
{
    /// <summary>Nothing: no text for a new comment, or no change.</summary>
    None,

    /// <summary>The marks and the comment are added.</summary>
    Add,

    /// <summary>The comment gets the new text or formats.</summary>
    Change,

    /// <summary>The comment goes, the mark stays: the user emptied the text but deleted nothing.</summary>
    ClearText,
}

/// <summary>Decides when a comment is made, changed or dropped, and which ones can be edited (decisions 181, 182).</summary>
public static class CommentPolicy
{
    /// <param name="isNew">The place was only just marked; nothing of it is in the document.</param>
    /// <param name="before">The comment so far.</param>
    /// <param name="after">What the card holds now.</param>
    public static CommentAction OnClose(bool isNew, CommentContent before, CommentContent after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (string.IsNullOrWhiteSpace(after.Text))
        {
            return isNew || string.IsNullOrWhiteSpace(before.Text) ? CommentAction.None : CommentAction.ClearText;
        }

        return isNew ? CommentAction.Add : after.Equals(before) ? CommentAction.None : CommentAction.Change;
    }

    /// <summary>The annotation can get a comment, or its comment can be changed.</summary>
    public static bool CanEdit(Annotation annotation) => annotation is HighlightAnnotation or InkAnnotation && !annotation.IsReadOnly;

    /// <summary>Everyone may answer and settle a comment, also a locked one or one of another program: it stays as it is (decision 187).</summary>
    public static bool CanAnswer(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation.HasComment && annotation is not TextBoxAnnotation;
    }

    /// <summary>"Löschen" also removes the mark. A drawing stays: it means something without its comment.</summary>
    public static bool DeletesMark(Annotation annotation) => annotation is HighlightAnnotation;

    /// <summary>
    /// The annotation with the comment the user has written now. The name stands only where the file has none: a changed comment of
    /// someone else stays theirs.
    /// </summary>
    /// <param name="author">The name from the settings, empty if there is none.</param>
    public static Annotation Write(Annotation annotation, CommentContent content, string author, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation with
        {
            CommentContent = content,
            Author = annotation.Author.Length > 0 ? annotation.Author : CommentByline.NormalizeName(author),
            Modified = CommentByline.InFile(now),
        };
    }

    /// <summary>The annotation without its comment; its author stays.</summary>
    /// <param name="withAnswers">Deleting takes the answers along; only emptying the text does not.</param>
    public static Annotation Clear(Annotation annotation, DateTimeOffset now, bool withAnswers)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation with { CommentContent = CommentContent.Empty, Thread = withAnswers || annotation.Thread.Replies.IsEmpty ? CommentThread.Empty : annotation.Thread, Modified = CommentByline.InFile(now) };
    }

    /// <summary>The marks of a new comment with its text: it belongs to the first one, a selection over a page break has several.</summary>
    public static IReadOnlyList<(TPage Page, Annotation Annotation)> Attach<TPage>(IReadOnlyList<(TPage Page, Annotation Annotation)> marks, CommentContent content, string author, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return marks.Select((mark, i) => i == 0 ? (mark.Page, Write(mark.Annotation, content, author, now)) : mark).ToArray();
    }
}
