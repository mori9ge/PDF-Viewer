namespace PdfViewer.Core.Sandbox;

/// <summary>
/// The memory limit of a worker (decision 166), enforced by its job object: half of the computer's memory, at least 1 GB and at
/// most 4 GB. The largest documents the app opens after a question need about 2,3 GB (a million pages, decision 107). The file
/// itself and the bitmaps lie in shared memory of the app and do not count.
/// </summary>
public static class WorkerMemory
{
    private const long GiB = 1L << 30;

    public const long Minimum = GiB;
    public const long Maximum = 4 * GiB;

    public static long LimitFor(long physicalBytes) => Math.Clamp(physicalBytes / 2, Minimum, Maximum);

    /// <summary>
    /// The limit of a writing worker (decision 171): PDFium holds copies of the pages it puts together, about as large as the
    /// sources, so large files get more, but never more than the computer has.
    /// </summary>
    public static long LimitForWriting(long physicalBytes, long sourceBytes)
    {
        var usual = LimitFor(physicalBytes);
        return Math.Max(usual, Math.Min(physicalBytes, usual + (2 * Math.Clamp(sourceBytes, 0, long.MaxValue / 4))));
    }

    /// <summary>A worker that ended after using this much of its limit ran out of memory.</summary>
    public static bool LooksExhausted(long peakBytes, long limitBytes) => limitBytes > 0 && peakBytes >= limitBytes / 10 * 9;
}
