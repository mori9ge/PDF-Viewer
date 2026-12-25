namespace PdfViewer.Pdfium.Sandbox;

/// <summary>What the sandbox leaves on the computer outside the program folder (decision 166), for the uninstallation.</summary>
public static class SandboxSetup
{
    /// <summary>Removes the registration of the app container with its empty folder, and copied worker files.</summary>
    public static void Remove()
    {
        AppContainer.DeleteProfile();
        WorkerFiles.RemoveCopies();
    }
}
