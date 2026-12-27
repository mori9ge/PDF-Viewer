namespace PdfViewer.Core.Annotations;

public enum AnnotationEditKind : byte
{
    /// <summary>A new annotation, with its answers.</summary>
    Add,

    /// <summary>One of the file gets another color, comment or status, or new answers; everything else of it stays (author, date, appearance).</summary>
    Update,

    /// <summary>An answer of the file gets another text.</summary>
    UpdateReply,

    /// <summary>An annotation, answer or status entry of the file goes.</summary>
    Remove,
}

/// <summary>
/// One change to the annotations of a page when it is written (decision 183). What is not mentioned stays exactly as the file has it:
/// comments, authors and formats of other programs that the viewer does not even know would be lost if it wrote its own version.
/// </summary>
/// <param name="FileIndex">Which annotation of the file (<see cref="Annotations.Annotation.FileIndex"/>); -1 for a new one.</param>
/// <param name="Annotation">
/// The annotation as it is now, only for <see cref="AnnotationEditKind.Add"/> and <see cref="AnnotationEditKind.Update"/>. Its answers
/// without a place in the file are new.
/// </param>
/// <param name="NewColor">An update changes the color.</param>
/// <param name="NewComment">An update changes the comment: text or formats.</param>
public sealed record AnnotationEdit(AnnotationEditKind Kind, int FileIndex, Annotation? Annotation, bool NewColor = false, bool NewComment = false)
{
    /// <summary>The status is written: another one than the file has.</summary>
    public bool NewStatus { get; init; }

    /// <summary>The answer as it is now, only for <see cref="AnnotationEditKind.UpdateReply"/>.</summary>
    public CommentReply? Reply { get; init; }

    /// <summary>What saving has to change; empty: the page keeps the annotations of its file.</summary>
    public static IReadOnlyList<AnnotationEdit> ForSaving(PageAnnotations page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var edits = new List<AnnotationEdit>();
        var fromFile = new HashSet<long>();
        foreach (var original in page.File)
        {
            fromFile.Add(original.Id);
            switch (page.Find(original.Id))
            {
                case null:
                    edits.Add(Remove(original.FileIndex));
                    edits.AddRange(ThreadChanges(original.Thread, CommentThread.Empty));
                    break;
                case var same when ReferenceEquals(same, original) || same.Equals(original):
                    break;
                case TextBoxAnnotation box: // its appearance is made of the text: written anew
                    edits.Add(Remove(original.FileIndex));
                    edits.Add(Add(box));
                    break;
                case var changed:
                    edits.AddRange(ThreadChanges(original.Thread, changed.Thread));
                    var (color, comment) = (changed.Color != original.Color, !changed.CommentContent.Equals(original.CommentContent));
                    var status = changed.Thread.Status.IsResolved != original.Thread.Status.IsResolved && changed.HasComment;
                    if (color || comment || status || changed.Thread.Replies.Any(r => r.FileIndex < 0))
                    {
                        edits.Add(new AnnotationEdit(AnnotationEditKind.Update, original.FileIndex, changed, color, comment) { NewStatus = status });
                    }

                    break;
            }
        }

        edits.AddRange(page.Items.Where(a => !fromFile.Contains(a.Id)).Select(Add));
        return edits;
    }

    /// <summary>
    /// For the printer, everything the viewer draws itself is written anew: the paper shows what the view and the print preview show,
    /// also for a file whose highlights look different in detail or have no print flag. Answers are not drawn, so they are not printed.
    /// </summary>
    public static IReadOnlyList<AnnotationEdit> ForPrinting(PageAnnotations page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.File.Where(a => a is not ForeignComment).Select(a => Remove(a.FileIndex))
            .Concat(page.File.SelectMany(a => ThreadChanges(a.Thread, CommentThread.Empty)))
            .Concat(page.Items.Where(a => a is not ForeignComment).Select(a => Add(a with { Thread = CommentThread.Empty })))
            .ToArray();
    }

    private static AnnotationEdit Add(Annotation annotation) => new(AnnotationEditKind.Add, -1, annotation) { NewStatus = annotation.Thread.Status.IsResolved };

    private static AnnotationEdit Remove(int fileIndex) => new(AnnotationEditKind.Remove, fileIndex, null);

    /// <summary>What happens to the answers and status entries the file has.</summary>
    private static IEnumerable<AnnotationEdit> ThreadChanges(CommentThread before, CommentThread after)
    {
        foreach (var original in before.Replies)
        {
            var now = after.Find(original.Id);
            if (now is null)
            {
                yield return Remove(original.FileIndex);
            }
            else if (!now.Content.Equals(original.Content))
            {
                yield return new AnnotationEdit(AnnotationEditKind.UpdateReply, original.FileIndex, null) { Reply = now };
            }
        }

        foreach (var entry in before.StatusEntries.Except(after.StatusEntries))
        {
            yield return Remove(entry);
        }
    }
}
