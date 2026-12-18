namespace PdfViewer.Core.Limits;

/// <summary>What a resource check allows (decision 108).</summary>
public enum ResourceVerdictKind
{
    /// <summary>Within the limits: open without asking.</summary>
    Allowed,

    /// <summary>Unusually expensive or unusual: open only if the user agrees (<see cref="ResourceVerdict.Reason"/> says why).</summary>
    Ask,

    /// <summary>Beyond the limits: never opened (<see cref="ResourceVerdict.Reason"/> says why).</summary>
    Rejected,
}

/// <summary>
/// The result of a check in <see cref="ResourceLimits"/>: allowed, ask the user with a reason, or rejected with a reason.
/// The reason is a complete German sentence for the user.
/// </summary>
public readonly record struct ResourceVerdict(ResourceVerdictKind Kind, string Reason)
{
    public static ResourceVerdict Allowed { get; } = new(ResourceVerdictKind.Allowed, string.Empty);

    public bool IsAllowed => Kind == ResourceVerdictKind.Allowed;

    public bool IsRejected => Kind == ResourceVerdictKind.Rejected;

    public bool NeedsQuestion => Kind == ResourceVerdictKind.Ask;

    public static ResourceVerdict Ask(string reason) => new(ResourceVerdictKind.Ask, reason);

    public static ResourceVerdict Reject(string reason) => new(ResourceVerdictKind.Rejected, reason);

    /// <summary>
    /// The stricter of two verdicts (rejected before ask before allowed). Two questions become one with both reasons, so
    /// the user is asked once per file.
    /// </summary>
    public static ResourceVerdict Combine(ResourceVerdict first, ResourceVerdict second)
    {
        if (first.Kind != second.Kind)
        {
            return first.Kind > second.Kind ? first : second;
        }

        return first.Kind == ResourceVerdictKind.Ask && first.Reason != second.Reason
            ? Ask(first.Reason + " " + second.Reason)
            : first;
    }
}

/// <summary>What happens with a verdict after the user was asked (if needed).</summary>
public enum ResourceDecision
{
    /// <summary>Allowed, or the user agreed.</summary>
    Proceed,

    /// <summary>The user said no: stop without an error message.</summary>
    Declined,

    /// <summary>Beyond the limits: stop and show the reason.</summary>
    Rejected,
}
