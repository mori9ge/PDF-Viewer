namespace PdfViewer.Core.Links;

/// <summary>What happens with a clicked link (J4.4).</summary>
public enum LinkOpenStep
{
    /// <summary>Refused by <see cref="LinkPolicy"/>: nothing is opened and nothing asked.</summary>
    Refuse,

    /// <summary>The confirmation dialog is shown first.</summary>
    Ask,

    /// <summary>Opened right away (the user switched the question off and the address needs no confirmation).</summary>
    Open,
}

/// <summary>The answer of the confirmation dialog, applied: whether to open and the new value of the setting.</summary>
/// <param name="Open">True: open <see cref="LinkCheck.Address"/>.</param>
/// <param name="AskBeforeOpening">The setting "Vor dem Öffnen von Links nachfragen" after the dialog.</param>
/// <param name="SettingChanged">True if the setting must be stored (only after "Öffnen" with "Nicht mehr fragen").</param>
public readonly record struct LinkDialogOutcome(bool Open, bool AskBeforeOpening, bool SettingChanged);

/// <summary>
/// The confirmation rules (J4.4/J4.5), pure logic. The policy always applies first; the setting only decides whether an
/// allowed address is confirmed. Addresses completed from "www." or carrying a warning are always confirmed
/// (<see cref="LinkCheck.RequiresConfirmation"/>). "Nicht mehr fragen" counts only when the dialog is confirmed with
/// "Öffnen"; canceling with the box checked changes nothing.
/// </summary>
public static class LinkConfirmation
{
    /// <summary>The next step for a clicked link.</summary>
    /// <param name="askBeforeOpening">The setting "Vor dem Öffnen von Links nachfragen" (default on).</param>
    public static LinkOpenStep Decide(LinkCheck? check, bool askBeforeOpening)
    {
        if (check is not { IsAllowed: true })
        {
            return LinkOpenStep.Refuse;
        }

        return askBeforeOpening || check.RequiresConfirmation ? LinkOpenStep.Ask : LinkOpenStep.Open;
    }

    /// <summary>True if the dialog offers "Nicht mehr fragen": only while the question is switched on.</summary>
    public static bool OffersDontAskAgain(bool askBeforeOpening) => askBeforeOpening;

    /// <summary>Applies the dialog's answer.</summary>
    /// <param name="confirmed">"Öffnen" (true) or "Abbrechen"/Esc/closed (false).</param>
    /// <param name="dontAskAgain">State of the checkbox "Nicht mehr fragen" when the dialog closed.</param>
    /// <param name="askBeforeOpening">The setting before the dialog.</param>
    public static LinkDialogOutcome Resolve(bool confirmed, bool dontAskAgain, bool askBeforeOpening)
    {
        if (!confirmed)
        {
            return new LinkDialogOutcome(false, askBeforeOpening, false);
        }

        var ask = askBeforeOpening && !(dontAskAgain && OffersDontAskAgain(askBeforeOpening));
        return new LinkDialogOutcome(true, ask, ask != askBeforeOpening);
    }
}
