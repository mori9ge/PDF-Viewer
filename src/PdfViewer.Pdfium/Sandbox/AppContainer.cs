using System.Runtime.InteropServices;
using System.Security.Principal;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.Pdfium.Sandbox;

/// <summary>
/// The app container of the workers (decision 166): an identity without any capability, so no network, and with access only to
/// what names it. Windows wants its profile registered once per user (an empty folder in <c>%LOCALAPPDATA%\Packages</c>).
/// </summary>
internal static class AppContainer
{
    public const string ProfileName = "PdfViewer.Worker";

    private static readonly Lazy<SecurityIdentifier> Container = new(Derive);

    /// <summary>The identity; the same for every user and version, derived from the name.</summary>
    public static SecurityIdentifier Sid => Container.Value;

    /// <summary>Registers the profile; nothing happens if it exists.</summary>
    /// <exception cref="SandboxStartException">Windows refuses.</exception>
    public static void EnsureProfile()
    {
        var result = SandboxNative.CreateAppContainerProfile(ProfileName, "PDF-Viewer Leseprozess", "Liest PDF-Dateien abgeschottet", IntPtr.Zero, 0, out var sid);
        if (sid != IntPtr.Zero)
        {
            SandboxNative.FreeSid(sid);
        }

        if (result < 0 && result != SandboxNative.AlreadyExists)
        {
            throw new SandboxStartException("app container profile", result);
        }
    }

    /// <summary>Uninstalling: removes the profile and its folder.</summary>
    public static void DeleteProfile()
    {
        var result = SandboxNative.DeleteAppContainerProfile(ProfileName);
        if (result < 0)
        {
            AppLog.Warning(LogCategory.General, $"sandbox: app container profile not removed: 0x{result:X8}");
        }
    }

    private static SecurityIdentifier Derive()
    {
        var result = SandboxNative.DeriveAppContainerSidFromAppContainerName(ProfileName, out var sid);
        if (result < 0)
        {
            throw new SandboxStartException("app container identity", result);
        }

        try
        {
            return new SecurityIdentifier(sid);
        }
        finally
        {
            SandboxNative.FreeSid(sid);
        }
    }
}
