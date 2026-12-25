namespace PdfViewer.IntegrationTests;

/// <summary>
/// Tests that start PDF workers and count processes or handles, or change process-wide settings of the sandbox: one after another
/// and never next to other tests.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SandboxTestGroup
{
    public const string Name = "PDF worker";
}
