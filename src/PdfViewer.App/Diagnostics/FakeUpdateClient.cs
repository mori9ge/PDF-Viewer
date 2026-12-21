using PdfViewer.App.Updates;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Diagnostics;

/// <summary>
/// Shows the update hint without an installation (debug build only, decision 151): <c>PDFVIEWER_FAKE_UPDATE=ready</c> finds
/// version 99.0.0 and "downloads" it for five seconds, <c>pending</c> has it on the
/// disk already, as after "Später erinnern", <c>none</c> finds nothing, <c>error</c> fails. Nothing is downloaded or
/// installed; the installation at the end is only a line in the log.
/// </summary>
internal sealed class FakeUpdateClient(string mode) : IUpdateClient
{
    public static FakeUpdateClient? FromEnvironment() =>
        Environment.GetEnvironmentVariable("PDFVIEWER_FAKE_UPDATE") is { Length: > 0 } mode ? new FakeUpdateClient(mode) : null;

    public string? FindReady() => mode == "pending" ? "99.0.0" : null;

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
        return mode switch
        {
            "ready" => new AvailableUpdate("99.0.0", mode),
            "none" => null,
            _ => throw new InvalidOperationException("fake update error"),
        };
    }

    public Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken) => Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);

    public void InstallAfterExit(bool restart) => AppLog.Info(LogCategory.General, $"update: fake installation, restart {restart}");
}
