using System.Collections.Immutable;

namespace PdfViewer.Core.Annotations;

/// <summary>An answer to a comment (PDF: a Text annotation with /IRT, decision 187).</summary>
/// <param name="Id">Unique within the process (<see cref="AnnotationIds"/>).</param>
/// <param name="Author">/T, empty if the file does not say.</param>
/// <param name="Modified">/M in UTC.</param>
public sealed record CommentReply(long Id, CommentContent Content, string Author, DateTimeOffset? Modified)
{
    /// <summary>Like <see cref="Annotation.FileIndex"/>; -1: written in the viewer.</summary>
    public int FileIndex { get; init; } = -1;

    /// <summary>The file has locked it, or its text was too long to be shown completely.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>The answer this one answers; null: the comment itself. Always one that stands before it.</summary>
    public long? InReplyTo { get; init; }

    /// <summary>Never the text or the name.</summary>
    public override string ToString() => nameof(CommentReply);
}

/// <summary>Whether a comment is settled (PDF: the last /State of the model "Review"; "Completed" is settled) and who said so.</summary>
public sealed record CommentStatus(bool IsResolved, string Author, DateTimeOffset? Modified)
{
    public static readonly CommentStatus Open = new(false, string.Empty, null);

    /// <summary>Never the name.</summary>
    public override string ToString() => IsResolved ? "resolved" : "open";
}

/// <summary>
/// What hangs on a comment: the answers in their order and the status (decision 187). It belongs to the annotation, so undo, copying
/// pages and deleting treat both as one. Immutable, compared by value.
/// </summary>
public sealed class CommentThread : IEquatable<CommentThread>
{
    public static readonly CommentThread Empty = new(ImmutableArray<CommentReply>.Empty, CommentStatus.Open, ImmutableArray<int>.Empty);

    private CommentThread(ImmutableArray<CommentReply> replies, CommentStatus status, ImmutableArray<int> statusEntries)
    {
        Replies = replies;
        Status = status;
        StatusEntries = statusEntries;
    }

    public ImmutableArray<CommentReply> Replies { get; }

    public CommentStatus Status { get; }

    /// <summary>Every change of the status is an annotation of its own in the file: where they stand. They go with the comment.</summary>
    public ImmutableArray<int> StatusEntries { get; }

    public static CommentThread Create(IEnumerable<CommentReply> replies, CommentStatus status, IEnumerable<int> statusEntries)
    {
        ArgumentNullException.ThrowIfNull(status);
        var thread = new CommentThread(replies.ToImmutableArray(), status, statusEntries.ToImmutableArray());
        return thread.Equals(Empty) ? Empty : thread;
    }

    /// <summary>With a new answer to the comment at the end.</summary>
    public CommentThread Add(CommentContent content, string author, DateTimeOffset now) =>
        new(Replies.Add(new CommentReply(AnnotationIds.Next(), content, CommentByline.NormalizeName(author), CommentByline.InFile(now))), Status, StatusEntries);

    /// <summary>With another text for an answer; the name of someone else stays. The same instance if it is not there or locked.</summary>
    public CommentThread Change(long id, CommentContent content, string author, DateTimeOffset now) =>
        Find(id) is { IsReadOnly: false } reply
            ? new(Replies.Replace(reply, reply with { Content = content, Author = reply.Author.Length > 0 ? reply.Author : CommentByline.NormalizeName(author), Modified = CommentByline.InFile(now) }), Status, StatusEntries)
            : this;

    /// <summary>Without an answer and the answers to it, which would hang on nothing in the file.</summary>
    public CommentThread Remove(long id)
    {
        var gone = WithAnswers(id);
        return gone.Count == 0 ? this : Create(Replies.Where(r => !gone.Contains(r.Id)), Status, StatusEntries);
    }

    /// <summary>The answer and everything that hangs on it; empty if it is not there or something of it is locked.</summary>
    public IReadOnlySet<long> WithAnswers(long id)
    {
        var found = new HashSet<long>();
        foreach (var reply in Replies)
        {
            if (reply.Id == id || (reply.InReplyTo is { } parent && found.Contains(parent)))
            {
                found.Add(reply.Id);
            }
        }

        return Replies.Any(r => r.IsReadOnly && found.Contains(r.Id)) ? new HashSet<long>() : found;
    }

    public CommentThread WithStatus(bool isResolved, string author, DateTimeOffset now) =>
        isResolved == Status.IsResolved ? this : new(Replies, new CommentStatus(isResolved, CommentByline.NormalizeName(author), CommentByline.InFile(now)), StatusEntries);

    public CommentReply? Find(long id) => Replies.FirstOrDefault(r => r.Id == id);

    public bool Equals(CommentThread? other) =>
        other is not null && Status.Equals(other.Status) && Replies.AsSpan().SequenceEqual(other.Replies.AsSpan()) && StatusEntries.AsSpan().SequenceEqual(other.StatusEntries.AsSpan());

    public override bool Equals(object? obj) => Equals(obj as CommentThread);

    public override int GetHashCode() => HashCode.Combine(Replies.Length, Status);

    public override string ToString() => nameof(CommentThread);
}
