namespace PdfViewer.Core.Links;

/// <summary>Texts about links for tooltips and messages (German UI texts).</summary>
public static class LinkText
{
    /// <summary>Default length of an address in the tooltip.</summary>
    public const int TooltipLength = 80;

    /// <summary>Status message for a click on a link that is never opened (J4.3).</summary>
    public const string NotOpened = "Dieser Linktyp wird aus Sicherheitsgründen nicht geöffnet";

    /// <summary>
    /// Shortens an address for display: the beginning (scheme and host) and the end stay, the middle becomes "…". Short
    /// addresses are returned unchanged. Never used for opening or copying.
    /// </summary>
    public static string Shorten(string address, int maxLength = TooltipLength)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 5);
        if (address.Length <= maxLength)
        {
            return address;
        }

        var tail = (maxLength - 1) / 3;
        var head = maxLength - 1 - tail;
        return string.Concat(address.AsSpan(0, head), "…", address.AsSpan(address.Length - tail));
    }

    /// <summary>Status message for an internal link whose target page was deleted from the page list (J4.7).</summary>
    public const string TargetMissing = "Die Zielseite dieses Links ist nicht mehr im Dokument";

    /// <summary>
    /// Tooltip of a link that can be opened: the (shortened) address a click opens, or for internal links "Seite n"
    /// (<paramref name="targetPage"/>: displayed page index of the target, -1 if unknown or deleted).
    /// </summary>
    public static string? Tooltip(PageLink link, int targetPage = -1) => link switch
    {
        { CanOpen: false } => null,
        { Kind: PageLinkKind.Internal } => targetPage >= 0 ? $"Seite {targetPage + 1}" : null,
        { Check.Address: { } address } => Shorten(address),
        _ => null,
    };
}
