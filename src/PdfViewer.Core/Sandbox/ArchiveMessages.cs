using PdfViewer.Core.Archive;

namespace PdfViewer.Core.Sandbox;

/// <summary>
/// Puts the pages together and turns them into PDF/A-2b (decision 190); the sources were sent before, as for <see cref="AssembleRequest"/>.
/// Progress on the way, then the file in parts, unless a finding is blocked. The answer is what was done to the document.
/// </summary>
/// <param name="AsPictures">Every page becomes a picture.</param>
public sealed record ArchiveRequest(AssembleRequest Pages, bool AsPictures) : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.Archive;

    protected override void WriteBody(WireWriter writer)
    {
        writer.Flag(AsPictures);
        Pages.WritePages(writer);
    }

    internal static ArchiveRequest ReadBody(ref WireReader reader)
    {
        var asPictures = reader.Flag();
        return new ArchiveRequest(AssembleRequest.ReadBody(ref reader), asPictures);
    }
}

/// <summary>Checks the only source that was sent against PDF/A-2b (decision 192). Progress on the way; the answer are the violations.</summary>
public sealed record CheckArchiveRequest() : WorkerRequest(WorkPriority.Visible)
{
    public override WorkerMessage Kind => WorkerMessage.CheckArchive;

    protected override void WriteBody(WireWriter writer)
    {
    }
}

/// <summary>The findings of a conversion or a check on the wire. The app shows them, so names are cleaned on both sides.</summary>
public static class ArchiveResponse
{
    private const int MaxFindings = 256;

    public static void WriteFindings(WireWriter writer, IReadOnlyList<ArchiveFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(findings);
        writer.Number(findings.Count);
        foreach (var finding in findings)
        {
            writer.Small((byte)finding.Issue).Number(finding.Count).Text(Clean(finding.Detail));
        }
    }

    /// <exception cref="WireFormatException">The answer breaks the format.</exception>
    public static IReadOnlyList<ArchiveFinding> ReadFindings(ReadOnlySpan<byte> payload)
    {
        var reader = new WireReader(payload);
        var findings = new ArchiveFinding[reader.Count(MaxFindings, 9, "finding")];
        for (var i = 0; i < findings.Length; i++)
        {
            var issue = (ArchiveIssue)reader.Small();
            if (!Enum.IsDefined(issue) || Array.Exists(findings, f => f?.Issue == issue))
            {
                throw new WireFormatException("invalid finding");
            }

            findings[i] = new ArchiveFinding(issue, reader.Number(1, int.MaxValue, "count"), Clean(reader.Text(ArchivePolicy.MaxDetail, "detail")));
        }

        reader.End();
        return findings;
    }

    private static string Clean(string text) => string.Concat(text.Where(c => !char.IsControl(c) && !char.IsSurrogate(c) && c is not (>= '\u202A' and <= '\u202E') and not (>= '\u2066' and <= '\u2069')));
}
