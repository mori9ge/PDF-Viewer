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
            Modified = InFile(now),
        };
    }

    /// <summary>The annotation without its comment; its author stays.</summary>
    public static Annotation Clear(Annotation annotation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        return annotation with { CommentContent = CommentContent.Empty, Modified = InFile(now) };
    }

    /// <summary>Whole seconds in UTC: what the file can hold, so the time is the same after opening it again.</summary>
    private static DateTimeOffset InFile(DateTimeOffset time) => new(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);

    /// <summary>The marks of a new comment with its text: it belongs to the first one, a selection over a page break has several.</summary>
    public static IReadOnlyList<(TPage Page, Annotation Annotation)> Attach<TPage>(IReadOnlyList<(TPage Page, Annotation Annotation)> marks, CommentContent content, string author, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(marks);
        return marks.Select((mark, i) => i == 0 ? (mark.Page, Write(mark.Annotation, content, author, now)) : mark).ToArray();
    }
}
