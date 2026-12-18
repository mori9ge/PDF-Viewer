using PdfViewer.Core.Links;

namespace PdfViewer.Tests;

/// <summary>
/// J4.4/J4.5/J4.8: the confirmation rules. No link is opened without the dialog while the setting is on; "Nicht mehr
/// fragen" only counts when the dialog is confirmed; addresses with a warning or a completed "www." always ask.
/// </summary>
public class LinkConfirmationTests
{
    private static readonly LinkCheck Plain = LinkPolicy.Evaluate("https://example.com/");
    private static readonly LinkCheck UserInfo = LinkPolicy.Evaluate("https://www.bank.de@evil.example/");
    private static readonly LinkCheck International = LinkPolicy.Evaluate("https://bücher.example/");
    private static readonly LinkCheck Www = LinkPolicy.Evaluate("www.example.net", PageLinkOrigin.Text);
    private static readonly LinkCheck Script = LinkPolicy.Evaluate("javascript:alert(1)");

    [Fact]
    public void With_the_setting_on_every_allowed_link_asks_first()
    {
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(Plain, askBeforeOpening: true));
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(UserInfo, askBeforeOpening: true));
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(International, askBeforeOpening: true));
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(Www, askBeforeOpening: true));
    }

    [Fact]
    public void With_the_setting_off_plain_links_open_but_warnings_and_completed_addresses_still_ask()
    {
        Assert.Equal(LinkOpenStep.Open, LinkConfirmation.Decide(Plain, askBeforeOpening: false));
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(UserInfo, askBeforeOpening: false));
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(International, askBeforeOpening: false));
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(Www, askBeforeOpening: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Refused_links_are_never_asked_or_opened_whatever_the_setting(bool ask)
    {
        Assert.Equal(LinkOpenStep.Refuse, LinkConfirmation.Decide(Script, ask));
        Assert.Equal(LinkOpenStep.Refuse, LinkConfirmation.Decide(LinkPolicy.Evaluate("file:///C:/x"), ask));
        Assert.Equal(LinkOpenStep.Refuse, LinkConfirmation.Decide(null, ask));
    }

    [Fact]
    public void Open_with_dont_ask_again_switches_the_setting_off()
    {
        var outcome = LinkConfirmation.Resolve(confirmed: true, dontAskAgain: true, askBeforeOpening: true);
        Assert.Equal(new LinkDialogOutcome(Open: true, AskBeforeOpening: false, SettingChanged: true), outcome);
    }

    [Fact]
    public void Open_without_the_checkbox_keeps_asking()
    {
        var outcome = LinkConfirmation.Resolve(confirmed: true, dontAskAgain: false, askBeforeOpening: true);
        Assert.Equal(new LinkDialogOutcome(Open: true, AskBeforeOpening: true, SettingChanged: false), outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cancel_changes_nothing_even_with_the_checkbox_checked(bool dontAskAgain)
    {
        var outcome = LinkConfirmation.Resolve(confirmed: false, dontAskAgain, askBeforeOpening: true);
        Assert.Equal(new LinkDialogOutcome(Open: false, AskBeforeOpening: true, SettingChanged: false), outcome);
    }

    [Fact]
    public void A_forced_dialog_with_the_setting_off_offers_no_checkbox_and_never_switches_it_on()
    {
        Assert.False(LinkConfirmation.OffersDontAskAgain(askBeforeOpening: false));
        Assert.True(LinkConfirmation.OffersDontAskAgain(askBeforeOpening: true));
        Assert.Equal(new LinkDialogOutcome(true, false, false), LinkConfirmation.Resolve(true, dontAskAgain: true, askBeforeOpening: false));
        Assert.Equal(new LinkDialogOutcome(false, false, false), LinkConfirmation.Resolve(false, dontAskAgain: false, askBeforeOpening: false));
    }

    [Fact]
    public void A_sequence_ask_dont_ask_again_reenable_asks_again()
    {
        var ask = true;

        // 1. Cancel with the box checked: still asking.
        var outcome = LinkConfirmation.Resolve(false, true, ask);
        ask = outcome.AskBeforeOpening;
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(Plain, ask));

        // 2. Open with the box checked: the next plain link opens directly.
        outcome = LinkConfirmation.Resolve(true, true, ask);
        Assert.True(outcome.Open);
        ask = outcome.AskBeforeOpening;
        Assert.Equal(LinkOpenStep.Open, LinkConfirmation.Decide(Plain, ask));

        // 3. Switched on again in the settings window: the dialog is back.
        ask = true;
        Assert.Equal(LinkOpenStep.Ask, LinkConfirmation.Decide(Plain, ask));
    }
}
