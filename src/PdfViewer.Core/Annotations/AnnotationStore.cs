using System.Collections.Immutable;
using PdfViewer.Core.Documents;

namespace PdfViewer.Core.Annotations;

/// <summary>
/// The annotations of one source page, in drawing order (the last one is on top). Immutable.
/// <para>
/// <see cref="Revision"/> identifies the content: every change gets a new, process-wide unique value, and undo
/// restores the old instance with its old value. <see cref="HighlightRevision"/> changes only when the highlights change
/// (0 = none); tiles and thumbnails, into which highlights are multiplied, carry it in their cache key, so adding or
/// removing ink never invalidates rendered tiles.
/// </para>
/// </summary>
public sealed class PageAnnotations
{
    private static long _nextRevision;

    public static readonly PageAnnotations Empty = new(ImmutableArray<Annotation>.Empty, ImmutableArray<Annotation>.Empty, 0, 0);

    private IReadOnlyList<Annotation>? _comments;

    private PageAnnotations(ImmutableArray<Annotation> items, ImmutableArray<Annotation> file, long revision, long highlightRevision)
    {
        Items = items;
        File = file;
        Revision = revision;
        HighlightRevision = highlightRevision;
    }

    public ImmutableArray<Annotation> Items { get; }

    /// <summary>
    /// What the file had when the page was read (<see cref="Annotation.FileIndex"/>). Every changed list keeps it, so saving knows
    /// what is still as it was (<see cref="AnnotationEdit"/>).
    /// </summary>
    public ImmutableArray<Annotation> File { get; }

    public long Revision { get; }

    public long HighlightRevision { get; }

    public int Count => Items.Length;

    public IEnumerable<HighlightAnnotation> Highlights => Items.OfType<HighlightAnnotation>();

    public IEnumerable<InkAnnotation> Inks => Items.OfType<InkAnnotation>();

    /// <summary>Annotations with a comment, in drawing order; found once per instance (every frame asks).</summary>
    public IReadOnlyList<Annotation> Comments => _comments ??= Items.Where(a => a.HasComment).ToArray();

    /// <summary>A new list (e.g. read from a PDF page) with fresh revisions.</summary>
    public static PageAnnotations Create(IEnumerable<Annotation> items)
    {
        var array = items.ToImmutableArray();
        if (array.IsEmpty)
        {
            return Empty;
        }

        var revision = NextRevision();
        return new PageAnnotations(array, array.RemoveAll(a => a.FileIndex < 0), revision, array.Any(a => a is HighlightAnnotation) ? revision : 0);
    }

    public PageAnnotations Add(Annotation annotation) => With(Items.Add(annotation), annotation is HighlightAnnotation);

    /// <summary>Without the annotation <paramref name="id"/>; the same instance if it is not there.</summary>
    public PageAnnotations Remove(long id)
    {
        var index = IndexOf(id);
        return index < 0 ? this : With(Items.RemoveAt(index), Items[index] is HighlightAnnotation);
    }

    /// <summary>Replaces the annotation with the same id; the same instance if it is not there.</summary>
    public PageAnnotations Replace(Annotation annotation)
    {
        var index = IndexOf(annotation.Id);
        return index < 0 ? this : With(Items.SetItem(index, annotation), !LooksTheSame(Items[index], annotation));
    }

    public Annotation? Find(long id)
    {
        var index = IndexOf(id);
        return index < 0 ? null : Items[index];
    }

    /// <summary>The topmost annotation at <paramref name="point"/> (page coordinates), or null.</summary>
    /// <param name="tolerance">Extra reach in points (for ink in addition to half the stroke width).</param>
    /// <param name="filter">Only annotations accepted by the filter count (e.g. only ink for the eraser).</param>
    public Annotation? HitTest(PointD point, double tolerance, Func<Annotation, bool>? filter = null)
    {
        for (var i = Items.Length - 1; i >= 0; i--)
        {
            var a = Items[i];
            if ((filter is null || filter(a)) && a.HitTest(point, tolerance))
            {
                return a;
            }
        }

        return null;
    }

    /// <summary>Another comment on a highlight changes no pixel of the page: its tiles stay valid.</summary>
    private static bool LooksTheSame(Annotation a, Annotation b) => (a, b) switch
    {
        (HighlightAnnotation x, HighlightAnnotation y) => x.Color == y.Color && ReferenceEquals(x.Quads, y.Quads),
        (HighlightAnnotation, _) or (_, HighlightAnnotation) => false,
        _ => true,
    };

    private int IndexOf(long id)
    {
        for (var i = 0; i < Items.Length; i++)
        {
            if (Items[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private PageAnnotations With(ImmutableArray<Annotation> items, bool highlightsChanged)
    {
        if (items.IsEmpty)
        {
            return new PageAnnotations(items, File, NextRevision(), 0);
        }

        var revision = NextRevision();
        var hasHighlights = items.Any(a => a is HighlightAnnotation);
        var highlightRevision = !hasHighlights ? 0 : highlightsChanged || HighlightRevision == 0 ? revision : HighlightRevision;
        return new PageAnnotations(items, File, revision, highlightRevision);
    }

    private static long NextRevision() => Interlocked.Increment(ref _nextRevision);
}

/// <summary>
/// Annotations read from the PDF files (the base layer). Implemented outside Core (PDFium reads them when a page is
/// first loaded and removes them from its in-memory copy, so they are neither rendered twice nor written twice).
/// </summary>
public interface IAnnotationSource
{
    /// <summary>The page's annotations from the file if they were read already, else null. Cheap, any thread.</summary>
    PageAnnotations? TryGetImported(PageRef page);

    /// <summary>The page's annotations from the file; reads them now if necessary (takes the PDFium lock).</summary>
    PageAnnotations GetImported(PageRef page);
}

/// <summary>
/// Immutable snapshot of the edited annotations, per source page (<see cref="Key"/>: source and page index, rotation
/// ignored, like the text cache), so reordering and rotating pages never loses them. Pages that were never edited are
/// not in the store; their annotations are those of the file (<see cref="IAnnotationSource"/>). Each change produces a
/// new store with structural sharing; the undo history keeps old stores (<see cref="PageListModel"/>).
/// </summary>
public sealed class AnnotationStore
{
    public static readonly AnnotationStore Empty = new(ImmutableDictionary<PageRef, PageAnnotations>.Empty);

    private readonly ImmutableDictionary<PageRef, PageAnnotations> _pages;

    private AnnotationStore(ImmutableDictionary<PageRef, PageAnnotations> pages) => _pages = pages;

    /// <summary>Store key of a page: its source page (rotation 0).</summary>
    public static PageRef Key(PageRef page) => page.Rotation == 0 ? page : page with { Rotation = 0 };

    /// <summary>Source pages with edited annotations.</summary>
    public IEnumerable<PageRef> EditedPages => _pages.Keys;

    public bool TryGet(PageRef page, out PageAnnotations annotations) => _pages.TryGetValue(Key(page), out annotations!);

    public AnnotationStore Set(PageRef page, PageAnnotations annotations) => new(_pages.SetItem(Key(page), annotations));

    /// <summary>Source pages whose entries differ between two stores.</summary>
    public static List<PageRef> Diff(AnnotationStore a, AnnotationStore b)
    {
        var keys = new HashSet<PageRef>(a._pages.Keys);
        keys.UnionWith(b._pages.Keys);
        return keys.Where(k => !ReferenceEquals(a._pages.GetValueOrDefault(k), b._pages.GetValueOrDefault(k))).ToList();
    }
}
