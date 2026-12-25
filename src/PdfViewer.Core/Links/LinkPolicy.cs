using System.Globalization;

namespace PdfViewer.Core.Links;

/// <summary>Why <see cref="LinkPolicy"/> refused an address.</summary>
public enum LinkRejection
{
    /// <summary>Not refused.</summary>
    None,

    /// <summary>No address (null, empty or only white space and control characters).</summary>
    Empty,

    /// <summary>Longer than <see cref="LinkPolicy.MaxLength"/> characters.</summary>
    TooLong,

    /// <summary>A control, format or separator character inside the address (tab, line break, NUL, bidi override, …).</summary>
    ControlCharacter,

    /// <summary>A backslash anywhere (UNC paths, "http:\\host", "host\@other").</summary>
    Backslash,

    /// <summary>No scheme: a relative address, a path or "//server/share".</summary>
    NotAbsolute,

    /// <summary>A scheme other than http and https (javascript, file, ftp, mailto, data, ms-*, custom, …).</summary>
    SchemeNotAllowed,

    /// <summary>"http:///", "http://" or "http://@/": no host.</summary>
    MissingHost,

    /// <summary>Not parseable as an absolute http(s) address, or a host that is no DNS name or IP address.</summary>
    Invalid,
}

/// <summary>What the confirmation dialog points out about an allowed address (J4.2).</summary>
[Flags]
public enum LinkWarnings
{
    None = 0,

    /// <summary>The address carries user information ("user@host"): the part before the @ is not where the link goes.</summary>
    UserInfo = 1,

    /// <summary>
    /// The host has non-ASCII characters (or is written in Punycode): letters of other scripts can look like Latin ones
    /// (Cyrillic "а" in "аpple.com"), so the host is also shown in Punycode.
    /// </summary>
    InternationalHost = 2,
}

/// <summary>
/// The result of <see cref="LinkPolicy.Evaluate"/>: either refused (with the reason, nothing may be opened or offered) or
/// allowed with the normalized, checked <see cref="Uri"/>; only <see cref="Address"/> is ever opened or copied.
/// </summary>
public sealed record LinkCheck
{
    private LinkCheck(LinkRejection rejection, Uri? uri, LinkWarnings warnings, bool normalized, string? scheme)
    {
        Rejection = rejection;
        Uri = uri;
        Warnings = warnings;
        WasNormalized = normalized;
        Scheme = scheme;
    }

    /// <summary>True if the address may be opened (after the confirmation, see <see cref="LinkConfirmation"/>).</summary>
    public bool IsAllowed => Rejection == LinkRejection.None;

    public LinkRejection Rejection { get; }

    /// <summary>The checked absolute http or https address; null if refused.</summary>
    public Uri? Uri { get; }

    /// <summary>The address that is opened and copied: <see cref="System.Uri.AbsoluteUri"/>, never the raw string.</summary>
    public string? Address => Uri?.AbsoluteUri;

    public LinkWarnings Warnings { get; }

    /// <summary>"www.…" from the page text was completed to "https://www.…": the dialog must show the final address.</summary>
    public bool WasNormalized { get; }

    /// <summary>The scheme as written (lower case), also of refused addresses (diagnostics); null without one.</summary>
    public string? Scheme { get; }

    /// <summary>The host as the dialog highlights it (Unicode form for international hosts, IPv6 in brackets).</summary>
    public string? Host => Uri?.Host;

    /// <summary>The host in Punycode (ASCII), for international hosts; null otherwise.</summary>
    public string? PunycodeHost => Uri is { } u && (Warnings & LinkWarnings.InternationalHost) != 0 ? u.IdnHost : null;

    /// <summary>
    /// The host in Unicode for international hosts given in Punycode ("xn--bcher-kva.de" → "bücher.de"), else null. Shown
    /// next to the address so both forms are visible.
    /// </summary>
    public string? UnicodeHost
    {
        get
        {
            if (Uri is not { } u || (Warnings & LinkWarnings.InternationalHost) == 0)
            {
                return null;
            }

            try
            {
                return new IdnMapping().GetUnicode(u.IdnHost);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// True if the dialog must be shown even when the user switched it off: the address was completed from "www." or
    /// carries a warning; the user has to see the final address before it is opened.
    /// </summary>
    public bool RequiresConfirmation => IsAllowed && (WasNormalized || Warnings != LinkWarnings.None);

    /// <summary>
    /// <see cref="Address"/> in three parts for the dialog: everything before the host (scheme, user information), the
    /// host, everything after it (port, path, query, fragment). The parts always join to <see cref="Address"/>.
    /// </summary>
    public (string BeforeHost, string Host, string AfterHost) SplitAddress()
    {
        if (Uri is not { } u)
        {
            return (string.Empty, string.Empty, string.Empty);
        }

        var address = u.AbsoluteUri;
        var before = u.Scheme + Uri.SchemeDelimiter + (u.UserInfo.Length > 0 ? u.UserInfo + "@" : string.Empty);
        var host = u.Host;
        return address.StartsWith(before + host, StringComparison.Ordinal)
            ? (before, host, address[(before.Length + host.Length)..])
            : (string.Empty, string.Empty, address);
    }

    internal static LinkCheck Refuse(LinkRejection rejection, string? scheme = null) => new(rejection, null, LinkWarnings.None, false, scheme);

    internal static LinkCheck Allow(Uri uri, LinkWarnings warnings, bool normalized) => new(LinkRejection.None, uri, warnings, normalized, uri.Scheme);
}

/// <summary>
/// Which link addresses may be opened (J4.2). Pure logic, independent of the confirmation setting: it applies always.
/// <list type="number">
/// <item>Leading and trailing white space and control characters (line breaks, tabs, NUL, …) are removed; such a
/// character inside the address refuses it (browsers drop tabs and line breaks inside URLs, so "java\tscript:" would be
/// "javascript:" there). Only the plain space is tolerated inside (escaped as %20 when parsed).</item>
/// <item>At most <see cref="MaxLength"/> characters; no backslash anywhere (UNC paths, "http:\\host").</item>
/// <item>An explicit scheme must be present, followed by "//": relative addresses and "//server/share" are refused. Only
/// text URLs (<see cref="PageLinkOrigin.Text"/>) starting with "www." are completed to "https://www.…" and must then be
/// confirmed in the dialog (<see cref="LinkCheck.RequiresConfirmation"/>).</item>
/// <item>The scheme must be http or https (any case). javascript, file, ftp, mailto, data, ms-*, custom schemes: refused,
/// without asking.</item>
/// <item><see cref="Uri.TryCreate(string, UriKind, out Uri)"/> as absolute address; the host must be a non-empty DNS name
/// or IP address.</item>
/// <item>Warnings: user information ("user@host") and international hosts (shown in Unicode and Punycode).</item>
/// </list>
/// Opened is always <see cref="LinkCheck.Address"/> (<see cref="Uri.AbsoluteUri"/>), never the raw string.
/// </summary>
public static class LinkPolicy
{
    /// <summary>Longest address that is opened (characters, after trimming).</summary>
    public const int MaxLength = 2048;

    private const string WwwPrefix = "www.";

    /// <summary>Checks an address from a link annotation or the page text.</summary>
    /// <param name="target">The address as stored (<see cref="PageLink.Target"/>).</param>
    /// <param name="origin">Text URLs may omit the scheme if they start with "www."; annotation addresses may not.</param>
    public static LinkCheck Evaluate(string? target, PageLinkOrigin origin = PageLinkOrigin.Annotation)
    {
        if (target is null)
        {
            return LinkCheck.Refuse(LinkRejection.Empty);
        }

        // Cheap bound before any work on absurd input (the trimmed length is checked exactly below).
        if (target.Length > MaxLength * 4)
        {
            return LinkCheck.Refuse(LinkRejection.TooLong);
        }

        var text = Trim(target);
        if (text.Length == 0)
        {
            return LinkCheck.Refuse(LinkRejection.Empty);
        }

        if (text.Length > MaxLength)
        {
            return LinkCheck.Refuse(LinkRejection.TooLong);
        }

        foreach (var c in text)
        {
            if (IsForbiddenInside(c))
            {
                return LinkCheck.Refuse(LinkRejection.ControlCharacter);
            }
        }

        if (text.Contains('\\', StringComparison.Ordinal))
        {
            return LinkCheck.Refuse(LinkRejection.Backslash);
        }

        var normalized = false;
        var scheme = ReadScheme(text);
        if (scheme is null)
        {
            if (origin != PageLinkOrigin.Text || !text.StartsWith(WwwPrefix, StringComparison.OrdinalIgnoreCase) || text.Length == WwwPrefix.Length)
            {
                return LinkCheck.Refuse(LinkRejection.NotAbsolute);
            }

            text = Uri.UriSchemeHttps + Uri.SchemeDelimiter + text;
            if (text.Length > MaxLength)
            {
                return LinkCheck.Refuse(LinkRejection.TooLong);
            }

            scheme = Uri.UriSchemeHttps;
            normalized = true;
        }

        if (scheme != Uri.UriSchemeHttp && scheme != Uri.UriSchemeHttps)
        {
            return LinkCheck.Refuse(LinkRejection.SchemeNotAllowed, scheme);
        }

        // "http:" must be followed by "//" and an authority: "http:example.com", "http:/x", "http:///x" are refused.
        var rest = text.AsSpan(scheme.Length + 1);
        if (!rest.StartsWith("//", StringComparison.Ordinal))
        {
            return LinkCheck.Refuse(LinkRejection.Invalid, scheme);
        }

        var authority = rest[2..];
        if (authority.Length == 0 || authority[0] is '/' or '?' or '#' or '@')
        {
            return LinkCheck.Refuse(LinkRejection.MissingHost, scheme);
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return LinkCheck.Refuse(LinkRejection.Invalid, scheme);
        }

        // Defense in depth: what the parser made of it must still be http(s) with a real host.
        if ((uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || uri.IsFile || uri.IsUnc)
        {
            return LinkCheck.Refuse(LinkRejection.SchemeNotAllowed, uri.Scheme);
        }

        string idnHost;
        try
        {
            idnHost = uri.IdnHost;
        }
        catch (UriFormatException)
        {
            return LinkCheck.Refuse(LinkRejection.Invalid, scheme); // a host with characters no name may have; TryCreate accepts it
        }

        if (string.IsNullOrEmpty(uri.Host) || string.IsNullOrEmpty(idnHost))
        {
            return LinkCheck.Refuse(LinkRejection.MissingHost, scheme);
        }

        if (uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            return LinkCheck.Refuse(LinkRejection.Invalid, scheme);
        }

        var warnings = LinkWarnings.None;
        if (uri.UserInfo.Length > 0)
        {
            warnings |= LinkWarnings.UserInfo;
        }

        if (IsInternational(uri))
        {
            warnings |= LinkWarnings.InternationalHost;
        }

        return LinkCheck.Allow(uri, warnings, normalized);
    }

    /// <summary>Removes white space, control and format characters at both ends.</summary>
    private static string Trim(string s)
    {
        var start = 0;
        var end = s.Length;
        while (start < end && IsTrimmed(s[start]))
        {
            start++;
        }

        while (end > start && IsTrimmed(s[end - 1]))
        {
            end--;
        }

        return s[start..end];
    }

    private static bool IsTrimmed(char c) => char.IsWhiteSpace(c) || char.IsControl(c) || IsInvisible(c);

    /// <summary>Control characters, line/paragraph separators, format characters (bidi overrides, zero width), any white space but the plain space.</summary>
    private static bool IsForbiddenInside(char c) => char.IsControl(c) || IsInvisible(c) || (char.IsWhiteSpace(c) && c != ' ');

    private static bool IsInvisible(char c) => CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    /// <summary>
    /// The scheme in lower case if the address starts with one (RFC 3986: a letter, then letters, digits, "+", "-", "."
    /// up to ":"), else null. A single letter followed by ":" is a Windows drive ("C:\…", "C:/…"), not a scheme: refused
    /// as not absolute, never treated as a file.
    /// </summary>
    private static string? ReadScheme(string s)
    {
        if (s.Length == 0 || !char.IsAsciiLetter(s[0]))
        {
            return null;
        }

        for (var i = 1; i < s.Length; i++)
        {
            var c = s[i];
            if (c == ':')
            {
                return i == 1 ? null : s[..i].ToLowerInvariant();
            }

            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
            {
                return null;
            }
        }

        return null;
    }

    private static bool IsInternational(Uri uri)
    {
        if (uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        foreach (var c in uri.Host)
        {
            if (c > 0x7F)
            {
                return true;
            }
        }

        // Punycode labels ("xn--…") stand for Unicode letters as well.
        foreach (var label in uri.IdnHost.Split('.'))
        {
            if (label.StartsWith("xn--", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
