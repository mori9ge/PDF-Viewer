using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PdfViewer.Core.Sandbox;
using PdfViewer.Pdfium.Sandbox;

namespace PdfViewer.IntegrationTests;

/// <summary>Real crashes of a PDF worker (decision 168): the app notices them at once and knows why.</summary>
[Collection(SandboxTestGroup.Name)]
public sealed partial class SandboxCrashTests
{
    private const uint Reserve = 0x4000000; // SEC_RESERVE: address space without memory behind it

    [RequiresFact(TestRequirement.Sandbox)]
    public void An_access_violation_inside_PDFium_ends_the_worker_at_once()
    {
        using var worker = WorkerConnection.Start();
        WorkerFailure? lost = null;
        worker.Lost += (_, failure) => lost = failure;

        // A "file" whose memory cannot be read: PDFium itself runs into it while it parses.
        using var section = SandboxNative.CreateFileMappingW(-1, IntPtr.Zero, SandboxNative.PageReadWrite | Reserve, 0, 1 << 20, IntPtr.Zero);
        Assert.True(SandboxNative.DuplicateHandle(SandboxNative.GetCurrentProcess(), section, worker.Process.Handle, out var handle, SandboxNative.FileMapRead, false, 0));
        var sw = Stopwatch.StartNew();
        var error = Assert.Throws<WorkerLostException>(() => worker.Request(new OpenRequest(handle, 1 << 20, Array.Empty<byte[]>()), WorkerResponse.ReadOpened, CancellationToken.None));
        Assert.Equal(WorkerFailure.Crashed, error.Failure);
        Assert.Equal(WorkerFailure.Crashed, lost);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"noticed after {sw.Elapsed}");
    }
}
