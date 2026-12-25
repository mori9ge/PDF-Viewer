using System.IO.Pipes;
using System.Runtime.Versioning;
using PdfViewer.Pdfium;
using PdfViewer.Pdfium.Sandbox;

[assembly: SupportedOSPlatform("windows")]

namespace PdfViewer.Worker;

/// <summary>
/// The PDF worker (decision 165): reads requests from one inherited pipe and answers on the other until the app closes them.
/// Started any other way (double click) it ends at once. It has no log, no settings and shows nothing.
/// </summary>
internal static class Program
{
    // No error dialogs and no Windows Error Reporting: a report would contain parts of the document (decision 168).
    private const uint NoErrorDialogs = 0x0001 | 0x0002 | 0x8000;

    public static int Main(string[] args)
    {
        _ = SandboxNative.SetErrorMode(NoErrorDialogs);
        if (args.Length != 2 || !long.TryParse(args[0], out _) || !long.TryParse(args[1], out _))
        {
            return WorkerExit.BadRequest;
        }

        try
        {
            PdfiumLibrary.EnsureInitialized();
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            return WorkerExit.NoPdfium;
        }

        using var requests = new AnonymousPipeClientStream(PipeDirection.In, args[0]);
        using var answers = new AnonymousPipeClientStream(PipeDirection.Out, args[1]);
        return new WorkerHost(requests, answers).Run();
    }
}
