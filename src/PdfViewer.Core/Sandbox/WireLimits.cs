using PdfViewer.Core.Links;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Limits of the messages between app and worker (decision 165). They are far above what real files need; they bound what a
/// worker taken over by a malicious file can make the app allocate or compute.
/// </summary>
public static class WireLimits
{
    /// <summary>Both sides must have the same version; another one is an incomplete installation.</summary>
    public const int ProtocolVersion = 7;

    public const int MaxPayload = 256 * 1024 * 1024;

    /// <summary>Coordinates in points; the largest page is 200.000 pt (<see cref="Limits.ResourceLimits.MaxPageSide"/>).</summary>
    public const double MaxCoordinate = 1e9;

    /// <summary>Characters of one page (the honest worker cuts there; 27 bytes each).</summary>
    public const int MaxCharsPerPage = 8_000_000;

    public const int MaxLinksPerPage = 200_000;
    public const int MaxRectsPerLink = 10_000;

    /// <summary>Longest address of a link: <c>PdfiumLinks</c> cuts at 8192 bytes, <see cref="LinkPolicy"/> rejects long before.</summary>
    public const int MaxTargetLength = 8_193;

    public const int MaxAnnotationsPerPage = 100_000;
    public const int MaxPointsPerAnnotation = 4_000_000;
    public const int MaxWidgetsPerPage = 100_000;
    public const int MaxOptionsPerField = 100_000;

    /// <summary>Longest text of an annotation or form field (<c>PdfiumForms.Read</c> reads at most 16 MB).</summary>
    public const int MaxTextLength = 1 << 23;

    public const int MaxPasswords = 8;

    /// <summary>UTF-8 bytes of one password form (also longer ones than the standard uses open a file, decision 131).</summary>
    public const int MaxPasswordBytes = 1 << 16;

    /// <summary>Largest bitmap of one request (the OCR renders bands, the print preview whole pages).</summary>
    public const long MaxBitmapBytes = 1L << 30;

    /// <summary>Bytes of the assembled file or of a drawn page in one message (decisions 171, 175).</summary>
    public const int MaxOutputChunk = 64 * 1024;

    /// <summary>What the app accepts from a worker; -1: never.</summary>
    public static int FromWorker(WorkerMessage kind) => kind switch
    {
        WorkerMessage.Hello => 4,
        WorkerMessage.Failed => 1,
        WorkerMessage.Progress => 4,
        WorkerMessage.Output => MaxOutputChunk,
        WorkerMessage.Done or WorkerMessage.AnnotationsRead => MaxPayload,
        _ => -1,
    };

    /// <summary>What a worker accepts from the app; -1: never.</summary>
    public static int FromApp(WorkerMessage kind) => kind switch
    {
        >= WorkerMessage.Open and <= WorkerMessage.CheckArchive => MaxPayload,
        >= WorkerMessage.ReleasePages and <= WorkerMessage.AddAnnotations => MaxPayload,
        _ => -1,
    };
}
