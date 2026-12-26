namespace PdfViewer.Core.Annotations;

public enum AnnotationEditKind : byte
{
    /// <summary>A new annotation.</summary>
    Add,

    /// <summary>One of the file gets another color or comment; everything else of it stays (author, date, replies, appearance).</summary>
    Update,

    /// <summary>One of the file goes.</summary>
    Remove,
}

/// <summary>
/// One change to the annotations of a page when it is written (decision 183). What is not mentioned stays exactly as the file has it:
/// comments, authors and formats of other programs that the viewer does not even know would be lost if it wrote its own version.
/// </summary>
/// <param name="FileIndex">Which annotation of the file (<see cref="Annotations.Annotation.FileIndex"/>); -1 for a new one.</param>
/// <param name="Annotation">The annotation as it is now; null for <see cref="AnnotationEditKind.Remove"/>.</param>
/// <param name="NewColor">An update changes the color.</param>
/// <param name="NewComment">An update changes the comment.</param>
public sealed record AnnotationEdit(AnnotationEditKind Kind, int FileIndex, Annotation? Annotation, bool NewColor = false, bool NewComment = false)
{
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
                    edits.Add(new AnnotationEdit(AnnotationEditKind.Remove, original.FileIndex, null));
                    break;
                case var same when ReferenceEquals(same, original) || same.Equals(original):
                    break;
                case TextBoxAnnotation box: // its appearance is made of the text: written anew
                    edits.Add(new AnnotationEdit(AnnotationEditKind.Remove, original.FileIndex, null));
                    edits.Add(new AnnotationEdit(AnnotationEditKind.Add, -1, box));
                    break;
                case var changed:
                    edits.Add(new AnnotationEdit(
                        AnnotationEditKind.Update, original.FileIndex, changed, changed.Color != original.Color, !string.Equals(changed.Comment, original.Comment, StringComparison.Ordinal)));
                    break;
            }
        }

        edits.AddRange(page.Items.Where(a => !fromFile.Contains(a.Id)).Select(a => new AnnotationEdit(AnnotationEditKind.Add, -1, a)));
        return edits;
    }

    /// <summary>
    /// For the printer, everything the viewer draws itself is written anew: the paper shows what the view and the print preview show,
    /// also for a file whose highlights look different in detail or have no print flag.
    /// </summary>
    public static IReadOnlyList<AnnotationEdit> ForPrinting(PageAnnotations page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.File.Where(a => a is not ForeignComment).Select(a => new AnnotationEdit(AnnotationEditKind.Remove, a.FileIndex, null))
            .Concat(page.Items.Where(a => a is not ForeignComment).Select(a => new AnnotationEdit(AnnotationEditKind.Add, -1, a)))
            .ToArray();
    }
}
