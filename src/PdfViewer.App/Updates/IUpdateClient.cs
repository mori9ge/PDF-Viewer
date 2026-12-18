namespace PdfViewer.App.Updates;

/// <summary>A newer version found by <see cref="IUpdateClient.CheckAsync"/>; <paramref name="Package"/> belongs to the client.</summary>
internal sealed record AvailableUpdate(string Version, object Package);

/// <summary>
/// The update source and the installer behind <see cref="UpdateService"/> (decision 151): Velopack with GitHub Releases in
/// the installed program (<c>Setup/VelopackUpdateClient</c>), a fake in the tests and for trying the status bar in the debug
/// build. Every method may be slow or throw and is called on a worker thread, except <see cref="InstallAfterExit"/>.
/// </summary>
internal interface IUpdateClient
{
    /// <summary>Version of a newer package that was downloaded earlier and waits for its installation; null if there is none.</summary>
    string? FindReady();

    /// <summary>Asks the source for a newer version; null if the program is up to date.</summary>
    Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Downloads and verifies the package.</summary>
    Task DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Starts the installer, which waits for the end of this process and then replaces the program. Only as the very last
    /// step of the process: the installer ends it if it does not exit by itself.
    /// </summary>
    void InstallAfterExit(bool restart);
}
