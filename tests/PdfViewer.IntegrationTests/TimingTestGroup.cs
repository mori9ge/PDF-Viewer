namespace PdfViewer.IntegrationTests;

/// <summary>
/// Time measurements run alone, not in parallel with other tests: every PDFium call in the process shares one lock, so
/// a parallel test would add its rendering time to the measured one.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingTestGroup
{
    public const string Name = "Timing (not parallel)";
}
