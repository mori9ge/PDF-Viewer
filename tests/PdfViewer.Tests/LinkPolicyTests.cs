using PdfViewer.Core.Links;

namespace PdfViewer.Tests;

/// <summary>
/// J4.2/J4.8: only http and https are ever opened; everything else is refused without asking. The opened address is
/// always the normalized <see cref="Uri.AbsoluteUri"/>.
/// </summary>
public class LinkPolicyTests
{
    private static LinkCheck Allowed(string target, PageLinkOrigin origin = PageLinkOrigin.Annotation)
    {
        var check = LinkPolicy.Evaluate(target, origin);
        Assert.True(check.IsAllowed, $"expected '{Show(target)}' to be allowed, got {check.Rejection}");
        Assert.Equal(LinkRejection.None, check.Rejection);
        Assert.NotNull(check.Uri);
        Assert.Equal(check.Uri!.AbsoluteUri, check.Address);
        Assert.True(check.Uri.Scheme is "http" or "https");
        return check;
    }

    private static void Refused(string? target, LinkRejection expected, PageLinkOrigin origin = PageLinkOrigin.Annotation)
    {
        var check = LinkPolicy.Evaluate(target, origin);
        Assert.False(check.IsAllowed, $"expected '{Show(target)}' to be refused");
        Assert.Equal(expected, check.Rejection);
        Assert.Null(check.Uri);
        Assert.Null(check.Address);
        Assert.False(check.RequiresConfirmation);
        Assert.Equal(LinkWarnings.None, check.Warnings);
    }

    private static string Show(string? s) => s is null ? "<null>" : string.Concat(s.Select(c => c < 0x20 || c == 0x7F ? $"\\u{(int)c:X4}" : c.ToString()));

    // ---------------------------------------------------------------- allowed

    [Theory]
    [InlineData("http://example.com/", "http://example.com/")]
    [InlineData("https://example.com/", "https://example.com/")]
    [InlineData("HTTP://EXAMPLE.COM/", "http://example.com/")]
    [InlineData("HTTPS://Example.com/Secure?x=1&y=2", "https://example.com/Secure?x=1&y=2")]
    [InlineData("hTtPs://example.com", "https://example.com/")]
    [InlineData("Http://example.com/a/b.html#teil-2", "http://example.com/a/b.html#teil-2")]
    [InlineData("https://example.com:8443/pfad", "https://example.com:8443/pfad")]
    [InlineData("https://example.com:443/", "https://example.com/")]
    [InlineData("http://127.0.0.1:8080/", "http://127.0.0.1:8080/")]
    [InlineData("https://[2001:db8::1]/x", "https://[2001:db8::1]/x")]
    [InlineData("https://sub.example.co.uk/?q=a%20b", "https://sub.example.co.uk/?q=a%20b")]
    public void Http_and_https_are_allowed_in_any_case_and_normalized(string target, string expected)
    {
        var check = Allowed(target);
        Assert.Equal(expected, check.Address);
        Assert.Equal(LinkWarnings.None, check.Warnings);
        Assert.False(check.WasNormalized);
        Assert.False(check.RequiresConfirmation);
    }

    [Fact]
    public void Characters_that_must_be_escaped_are_escaped_in_the_opened_address()
    {
        var check = Allowed("http://example.com/a b/\"<>`{}");
        Assert.Equal("http://example.com/a%20b/%22%3C%3E%60%7B%7D", check.Address);
        Assert.DoesNotContain(' ', check.Address!);
        Assert.DoesNotContain('"', check.Address!);
    }

    [Theory]
    [InlineData(" https://example.com/")]
    [InlineData("https://example.com/ ")]
    [InlineData("\thttps://example.com/\t")]
    [InlineData("\r\nhttps://example.com/\r\n")]
    [InlineData("\0https://example.com/\0")]
    [InlineData("\u00A0\u2003https://example.com/\u3000")]
    [InlineData("\u200Bhttps://example.com/\uFEFF")]
    [InlineData("\u0001\u001Fhttps://example.com/\u007F")]
    public void Leading_and_trailing_white_space_and_control_characters_are_removed(string target)
    {
        Assert.Equal("https://example.com/", Allowed(target).Address);
    }

    [Fact]
    public void The_opened_address_is_never_the_raw_string()
    {
        const string raw = "  HTTPS://Example.COM:443/Pfad?x=1  ";
        var check = Allowed(raw);
        Assert.NotEqual(raw, check.Address);
        Assert.Equal("https://example.com/Pfad?x=1", check.Address);
        Assert.Equal("https", check.Scheme);
    }

    // ---------------------------------------------------------------- refused schemes

    [Theory]
    [InlineData("javascript:alert(1)", "javascript")]
    [InlineData("JavaScript:alert(1)", "javascript")]
    [InlineData("JAVASCRIPT:alert(document.cookie)", "javascript")]
    [InlineData("javascript://example.com/%0Aalert(1)", "javascript")]
    [InlineData("vbscript:msgbox(1)", "vbscript")]
    [InlineData("file:///C:/Windows/System32/calc.exe", "file")]
    [InlineData("FILE://server/share/datei.pdf", "file")]
    [InlineData("file:C:/x", "file")]
    [InlineData("ftp://example.com/datei", "ftp")]
    [InlineData("ftps://example.com/datei", "ftps")]
    [InlineData("mailto:jemand@example.com", "mailto")]
    [InlineData("MAILTO:jemand@example.com?subject=x", "mailto")]
    [InlineData("data:text/html,<script>alert(1)</script>", "data")]
    [InlineData("data:text/html;base64,PHNjcmlwdD4=", "data")]
    [InlineData("ms-settings:privacy", "ms-settings")]
    [InlineData("ms-word:ofe|u|https://example.com/x.docx", "ms-word")]
    [InlineData("ms-msdt:/id PCWDiagnostic", "ms-msdt")]
    [InlineData("search-ms:query=x", "search-ms")]
    [InlineData("tel:+4930123456", "tel")]
    [InlineData("news:comp.lang", "news")]
    [InlineData("telnet://example.com", "telnet")]
    [InlineData("ssh://example.com", "ssh")]
    [InlineData("smb://server/share", "smb")]
    [InlineData("ldap://example.com", "ldap")]
    [InlineData("about:blank", "about")]
    [InlineData("chrome://settings", "chrome")]
    [InlineData("view-source:https://example.com", "view-source")]
    [InlineData("intent://scan/#Intent;scheme=zxing;end", "intent")]
    [InlineData("myapp://do/something", "myapp")]
    [InlineData("x-custom+scheme.v2:payload", "x-custom+scheme.v2")]
    [InlineData("httpx://example.com", "httpx")]
    [InlineData("https+evil://example.com", "https+evil")]
    [InlineData("http.evil://example.com", "http.evil")]
    [InlineData("shell:startup", "shell")]
    [InlineData("hcp://system/sysinfo", "hcp")]
    public void Every_other_scheme_is_refused(string target, string scheme)
    {
        Refused(target, LinkRejection.SchemeNotAllowed);
        Refused(target, LinkRejection.SchemeNotAllowed, PageLinkOrigin.Text);
        Assert.Equal(scheme, LinkPolicy.Evaluate(target).Scheme);
    }

    [Theory]
    [InlineData("   javascript:alert(1)")]
    [InlineData("\tjavascript:alert(1)")]
    [InlineData("\r\njavascript:alert(1)")]
    [InlineData("\0javascript:alert(1)")]
    [InlineData("\u00A0javascript:alert(1)")]
    [InlineData("\uFEFFjavascript:alert(1)")]
    [InlineData("javascript:alert(1)   ")]
    public void Javascript_with_leading_or_trailing_junk_is_still_javascript(string target)
    {
        Refused(target, LinkRejection.SchemeNotAllowed);
    }

    /// <summary>Browsers drop tabs and line breaks inside URLs: "java\tscript:" would run as "javascript:" there.</summary>
    [Theory]
    [InlineData("java\tscript:alert(1)")]
    [InlineData("java\nscript:alert(1)")]
    [InlineData("java\rscript:alert(1)")]
    [InlineData("java\r\nscript:alert(1)")]
    [InlineData("java\0script:alert(1)")]
    [InlineData("jav\u0001ascript:alert(1)")]
    [InlineData("java\u200Bscript:alert(1)")]
    [InlineData("java\u00ADscript:alert(1)")]
    [InlineData("java\u202Escript:alert(1)")]
    [InlineData("java\u2028script:alert(1)")]
    [InlineData("java\u00A0script:alert(1)")]
    public void Javascript_split_by_invisible_characters_is_refused(string target)
    {
        Refused(target, LinkRejection.ControlCharacter);
    }

    [Theory]
    [InlineData("javascript&colon;alert(1)")]
    [InlineData("javascript&#58;alert(1)")]
    [InlineData("javascript%3Aalert(1)")]
    [InlineData(" java script:alert(1)")]
    public void Encoded_javascript_has_no_scheme_and_is_refused_as_relative(string target)
    {
        Refused(target, LinkRejection.NotAbsolute);
    }

    // ---------------------------------------------------------------- control characters, white space inside

    [Theory]
    [InlineData("https://exa\tmple.com/")]
    [InlineData("https://example.com/\npfad")]
    [InlineData("https://example.com/pfad\r/x")]
    [InlineData("https://example.com/\0x")]
    [InlineData("https://example.com\0.evil.com/")]
    [InlineData("https://example.com/\u0007x")]
    [InlineData("https://example.com/\u007Fx")]
    [InlineData("https://example.com/\u0085x")]
    [InlineData("https://example.com/\u2028x")]
    [InlineData("https://example.com/\u2029x")]
    [InlineData("https://example.com/\u200Bx")]
    [InlineData("https://example.com/\u202Egnp.exe")]
    [InlineData("https://example.com/\u2066x")]
    [InlineData("https://exam\u00A0ple.com/")]
    [InlineData("https://example.com/\u3000x")]
    public void Control_format_and_separator_characters_inside_are_refused(string target)
    {
        Refused(target, LinkRejection.ControlCharacter);
    }

    // ---------------------------------------------------------------- backslashes and UNC

    [Theory]
    [InlineData(@"\\server\share\datei.exe")]
    [InlineData(@"\\?\C:\Windows\System32\calc.exe")]
    [InlineData(@"\\.\pipe\x")]
    [InlineData(@"http:\\example.com")]
    [InlineData(@"https:\\example.com\pfad")]
    [InlineData(@"https://example.com\@evil.com/")]
    [InlineData(@"https://example.com/pfad\datei")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData(@"..\..\geheim.txt")]
    [InlineData(@"file:\\server\share")]
    public void Backslashes_are_refused(string target)
    {
        Refused(target, LinkRejection.Backslash);
    }

    [Theory]
    [InlineData("//server/share/datei.exe")]
    [InlineData("//example.com/pfad")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/System32/calc.exe")]
    [InlineData("datei.pdf")]
    [InlineData("../geheim.txt")]
    [InlineData("#seite=3")]
    [InlineData("?x=1")]
    [InlineData("example.com")]
    [InlineData("example.com/pfad")]
    [InlineData("www.example.com")]
    [InlineData(":http://example.com")]
    [InlineData("1http://example.com")]
    public void Relative_addresses_and_paths_are_refused(string target)
    {
        Refused(target, LinkRejection.NotAbsolute);
    }

    // ---------------------------------------------------------------- host

    [Theory]
    [InlineData("http://")]
    [InlineData("https://")]
    [InlineData("http:///")]
    [InlineData("https:///pfad")]
    [InlineData("http:///example.com")]
    [InlineData("https://?x=1")]
    [InlineData("https://#frag")]
    [InlineData("https://@example.com")]
    public void A_missing_host_is_refused(string target)
    {
        Refused(target, LinkRejection.MissingHost);
    }

    [Theory]
    [InlineData("http:example.com")]
    [InlineData("https:example.com/pfad")]
    [InlineData("http:/example.com")]
    [InlineData("https:")]
    [InlineData("http://exa mple.com/")]
    [InlineData("http://example..com/")]
    [InlineData("http://%65xample.com/")]
    [InlineData("https://ex%00ample.com/")]
    [InlineData("http://-a-.com/")]
    [InlineData("https://example.com:99999/")]
    [InlineData("https://example.com:-1/")]
    [InlineData("https://[::1/")]
    [InlineData("https://user@:80/")]
    public void Malformed_addresses_are_refused(string target)
    {
        Refused(target, LinkRejection.Invalid);
    }

    // ---------------------------------------------------------------- empty and long

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    [InlineData("\0\0\0")]
    [InlineData("\u200B\uFEFF")]
    public void Empty_addresses_are_refused(string? target)
    {
        Refused(target, LinkRejection.Empty);
    }

    [Fact]
    public void Very_long_addresses_are_refused()
    {
        var prefix = "https://example.com/";
        var exactly = prefix + new string('a', LinkPolicy.MaxLength - prefix.Length);
        Assert.Equal(LinkPolicy.MaxLength, exactly.Length);
        Allowed(exactly);
        Allowed("   " + exactly + "   "); // trimming comes first

        Refused(exactly + "a", LinkRejection.TooLong);
        Refused(prefix + new string('a', 100_000), LinkRejection.TooLong);
        Refused(new string(' ', 1_000_000), LinkRejection.TooLong);

        // "www." completion must not push an address over the limit.
        var www = "www.example.com/" + new string('a', LinkPolicy.MaxLength - 16);
        Assert.Equal(LinkPolicy.MaxLength, www.Length);
        Refused(www, LinkRejection.TooLong, PageLinkOrigin.Text);
    }

    // ---------------------------------------------------------------- warnings

    [Theory]
    [InlineData("https://user@example.com/", "user")]
    [InlineData("https://user:passwort@example.com/", "user:passwort")]
    [InlineData("https://www.bank.de@evil.example/login", "www.bank.de")]
    [InlineData("http://example.com:80@evil.example/", "example.com:80")]
    public void User_information_is_allowed_with_a_warning_and_the_real_host_is_highlighted(string target, string userInfo)
    {
        var check = Allowed(target);
        Assert.Equal(LinkWarnings.UserInfo, check.Warnings);
        Assert.True(check.RequiresConfirmation);
        Assert.Equal(userInfo, check.Uri!.UserInfo);
        var (before, host, after) = check.SplitAddress();
        Assert.EndsWith(userInfo + "@", before, StringComparison.Ordinal);
        Assert.Equal(check.Uri.Host, host);
        Assert.Equal(check.Address, before + host + after);
    }

    [Fact]
    public void International_hosts_warn_and_show_unicode_and_punycode()
    {
        var check = Allowed("https://bücher.example/regal?ä=1");
        Assert.Equal(LinkWarnings.InternationalHost, check.Warnings);
        Assert.True(check.RequiresConfirmation);
        Assert.Equal("bücher.example", check.Host);
        Assert.Equal("xn--bcher-kva.example", check.PunycodeHost);
        Assert.Equal("bücher.example", check.UnicodeHost);
        Assert.Equal("https://bücher.example/regal?%C3%A4=1", check.Address);
    }

    [Fact]
    public void A_homograph_host_is_flagged()
    {
        // Cyrillic "а" (U+0430) instead of Latin "a".
        var check = Allowed("https://\u0430pple.com/");
        Assert.True((check.Warnings & LinkWarnings.InternationalHost) != 0);
        Assert.Equal("xn--pple-43d.com", check.PunycodeHost);
    }

    [Theory]
    [InlineData("https://xn--bcher-kva.example/", "bücher.example")]
    [InlineData("https://XN--BCHER-KVA.example/", "bücher.example")]
    [InlineData("https://www.xn--pple-43d.com/", "www.\u0430pple.com")]
    public void Punycode_hosts_warn_and_show_the_unicode_form(string target, string unicode)
    {
        var check = Allowed(target);
        Assert.Equal(LinkWarnings.InternationalHost, check.Warnings);
        Assert.Equal(unicode, check.UnicodeHost);
        Assert.Contains("xn--", check.PunycodeHost!, StringComparison.Ordinal);
        Assert.Equal(check.Uri!.IdnHost, check.PunycodeHost);
    }

    [Fact]
    public void User_information_and_international_host_combine()
    {
        var check = Allowed("https://konto@bänk.example/");
        Assert.Equal(LinkWarnings.UserInfo | LinkWarnings.InternationalHost, check.Warnings);
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("https://[::1]/")]
    [InlineData("https://example.com/pfad/äöü")]
    [InlineData("https://example.com/?q=ünïcödé")]
    public void Ascii_hosts_have_no_warning_even_with_unicode_paths(string target)
    {
        Assert.Equal(LinkWarnings.None, Allowed(target).Warnings);
    }

    // ---------------------------------------------------------------- www normalization

    [Theory]
    [InlineData("www.example.net/start", "https://www.example.net/start")]
    [InlineData("WWW.Example.NET", "https://www.example.net/")]
    [InlineData("  www.example.org/a?b=c  ", "https://www.example.org/a?b=c")]
    public void Text_urls_starting_with_www_are_completed_to_https_and_must_be_confirmed(string target, string expected)
    {
        var check = Allowed(target, PageLinkOrigin.Text);
        Assert.Equal(expected, check.Address);
        Assert.True(check.WasNormalized);
        Assert.True(check.RequiresConfirmation);
        Assert.Equal("https", check.Scheme);
    }

    [Theory]
    [InlineData("www.example.net/start")]
    [InlineData("WWW.Example.NET")]
    public void Annotation_addresses_without_scheme_are_not_completed(string target)
    {
        Refused(target, LinkRejection.NotAbsolute);
    }

    [Theory]
    [InlineData("www.")]
    [InlineData("wwwexample.com")]
    [InlineData("ww.example.com")]
    [InlineData("example.com")]
    [InlineData("//www.example.com")]
    public void Only_text_urls_that_really_start_with_www_are_completed(string target)
    {
        Refused(target, LinkRejection.NotAbsolute, PageLinkOrigin.Text);
    }

    [Theory]
    [InlineData("www.exa mple.com")]
    [InlineData("www.example..com")]
    public void A_completed_www_address_is_still_checked(string target)
    {
        Refused(target, LinkRejection.Invalid, PageLinkOrigin.Text);
    }

    [Fact]
    public void Text_urls_with_scheme_are_not_marked_as_normalized()
    {
        var check = Allowed("http://www.example.net/", PageLinkOrigin.Text);
        Assert.False(check.WasNormalized);
        Assert.False(check.RequiresConfirmation);
        Assert.Equal("http://www.example.net/", check.Address);
    }

    // ---------------------------------------------------------------- display parts

    [Theory]
    [InlineData("https://example.com/a?b#c", "https://", "example.com", "/a?b#c")]
    [InlineData("http://example.com:8080/", "http://", "example.com", ":8080/")]
    [InlineData("https://[2001:db8::1]:8443/x", "https://", "[2001:db8::1]", ":8443/x")]
    [InlineData("https://bücher.example/", "https://", "bücher.example", "/")]
    public void The_address_splits_around_the_host(string target, string before, string host, string after)
    {
        var check = Allowed(target);
        Assert.Equal((before, host, after), check.SplitAddress());
    }

    [Fact]
    public void A_refused_address_has_nothing_to_show()
    {
        var check = LinkPolicy.Evaluate("javascript:alert(1)");
        Assert.Equal((string.Empty, string.Empty, string.Empty), check.SplitAddress());
        Assert.Null(check.Host);
        Assert.Null(check.PunycodeHost);
        Assert.Null(check.UnicodeHost);
    }

    [Fact]
    public void A_host_with_characters_no_name_may_have_is_refused_not_thrown()
    {
        // Found by the random messages of SandboxProtocolTests: Uri.TryCreate accepts it, Uri.IdnHost throws.
        foreach (var host in new[] { "ex\uFF7Fample.org", "a\uFFFFb.de", "\uFF61\uFF61.de", "x\u7F7F\uD7FF.org" })
        {
            Assert.Null(Record.Exception(() => LinkPolicy.Evaluate("https://" + host + "/", PageLinkOrigin.Annotation)));
        }

        Assert.False(LinkPolicy.Evaluate("https://a\uFFFFb.de/", PageLinkOrigin.Annotation).IsAllowed);
    }
}
