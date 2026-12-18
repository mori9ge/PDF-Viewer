using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using PdfViewer.Core.Links;
using PdfViewer.Core.Diagnostics;

namespace PdfViewer.App.Links;

/// <summary>Opens a checked link address (J4.4). Replaced in the scripted UI test, which must never start a browser.</summary>
internal interface ILinkLauncher
{
    /// <summary>Opens the address; returns null on success, otherwise a short error text for the user.</summary>
    string? Open(LinkCheck check);
}

/// <summary>
/// Opens http(s) addresses in the default browser: <see cref="Process.Start(ProcessStartInfo)"/> with
/// <see cref="ProcessStartInfo.UseShellExecute"/> on <see cref="LinkCheck.Address"/> (the normalized
/// <see cref="Uri.AbsoluteUri"/>), never on the raw string. The policy is checked here once more, so no other scheme can
/// reach the shell even if a caller forgot it.
/// </summary>
internal sealed class ShellLinkLauncher : ILinkLauncher
{
    public string? Open(LinkCheck check)
    {
        if (check is not { IsAllowed: true, Uri: { } uri } || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            AppLog.Warning(LogCategory.General, "links: refused to open an address that did not pass the policy");
            return LinkText.NotOpened;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            AppLog.Info(LogCategory.Document, $"links: opened {uri.Scheme}://{uri.IdnHost}/…");
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException or PlatformNotSupportedException)
        {
            AppLog.Warning(LogCategory.Exception, $"links: could not open the link: {ex.Message}");
            return ex is Win32Exception { NativeErrorCode: 1155 } // ERROR_NO_ASSOCIATION
                ? "Es ist kein Standardbrowser eingerichtet."
                : ex.Message;
        }
    }
}
