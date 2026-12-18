using PdfViewer.App.Updates;
using PdfViewer.Core.Setup;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace PdfViewer.App.Setup;

/// <summary>
/// Updates from the GitHub Releases of this repository through Velopack (decision 151). Anonymous: no access token, no
/// headers of our own, no identifier; prereleases are ignored. Only created for an installed program.
/// </summary>
internal sealed class VelopackUpdateClient : IUpdateClient
{
    private readonly UpdateManager _manager;

    /// <param name="source">Null: the releases of <see cref="InstallLayout.RepositoryUrl"/>; tests pass a local server.</param>
    /// <param name="locator">Null: the installation of this process.</param>
    public VelopackUpdateClient(IUpdateSource? source = null, IVelopackLocator? locator = null) =>
        _manager = new UpdateManager(source ?? new GithubSource(InstallLayout.RepositoryUrl, accessToken: null, prerelease: false), options: null, locator);

    public string? FindReady() => _manager.UpdatePendingRestart?.Version.ToString();

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken)
    {
        // Velopack's query cannot be canceled; at the end of the program nobody waits for it.
        var update = await _manager.CheckForUpdatesAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        return update is null ? null : new AvailableUpdate(update.TargetFullRelease.Version.ToString(), update);
    }

    public Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken) =>
        _manager.DownloadUpdatesAsync((UpdateInfo)update.Package, progress: null, cancellationToken);

    public void InstallAfterExit(bool restart)
    {
        var package = _manager.UpdatePendingRestart ?? throw new InvalidOperationException("no package to install");

        // Velopack's window with the progress only for "Jetzt neu starten"; at the normal end nothing appears.
        _manager.WaitExitThenApplyUpdates(package, silent: !restart, restart: restart);
    }
}
