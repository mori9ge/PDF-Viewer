using System.Collections.Concurrent;

namespace PdfViewer.Core.Rendering;

/// <summary>
/// The part of a tile key that describes what is rendered into a page besides its PDF content: the multiplied highlights
/// (<see cref="Annotations.PageAnnotations.HighlightRevision"/>), the form values (<see cref="Forms.FormFieldValueStore.PageRevision"/>)
/// and whether form fields are highlighted. The three components are interned into one process-wide unique number
/// (0 = nothing of it), so <see cref="TileKey.AnnotationRevision"/> stays a single value and equal components always
/// give the same number. Any thread.
/// </summary>
public static class RenderRevision
{
    private static readonly ConcurrentDictionary<(long Highlights, long Forms, bool FieldHighlight), long> Ids = new();
    private static readonly ConcurrentDictionary<long, (long Highlights, long Forms, bool FieldHighlight)> Components = new();
    private static long _next;

    /// <summary>The revision for these components (0 if all are 0/false).</summary>
    public static long Combine(long highlights, long forms, bool fieldHighlight)
    {
        if (highlights == 0 && forms == 0 && !fieldHighlight)
        {
            return 0;
        }

        var key = (highlights, forms, fieldHighlight);
        if (Ids.TryGetValue(key, out var id))
        {
            return id;
        }

        lock (Ids)
        {
            if (!Ids.TryGetValue(key, out id))
            {
                id = Interlocked.Increment(ref _next);
                Components[id] = key;
                Ids[key] = id;
            }

            return id;
        }
    }

    /// <summary>The components of a revision (all 0/false for 0 or an unknown value).</summary>
    public static (long Highlights, long Forms, bool FieldHighlight) Split(long revision) =>
        revision != 0 && Components.TryGetValue(revision, out var c) ? c : (0, 0, false);
}
