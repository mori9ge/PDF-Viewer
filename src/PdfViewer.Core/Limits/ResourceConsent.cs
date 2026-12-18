namespace PdfViewer.Core.Limits;

/// <summary>
/// Turns the verdicts of one opening operation into decisions (decision 108): allowed goes on, rejected stops, and a
/// question goes to <c>ask</c>, which shows it to the user and returns the answer. An answer is remembered per reason,
/// so a retry of the same operation (after a password prompt) does not ask again.
/// <para>
/// <c>ask</c> is called on the thread that checks, usually a worker; it may block until the user answers. Callers never
/// hold the PDFium lock while deciding.
/// </para>
/// </summary>
public sealed class ResourceConsent
{
    private readonly Func<ResourceVerdict, bool> _ask;
    private readonly Dictionary<string, bool> _answers = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public ResourceConsent(Func<ResourceVerdict, bool> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        _ask = ask;
    }

    /// <summary>Says yes to every question (diagnostics measure what a file costs); rejected stays rejected.</summary>
    public static ResourceConsent AnswerYes() => new(_ => true);

    /// <summary>Says no to every question (tests, and paths that cannot ask).</summary>
    public static ResourceConsent AnswerNo() => new(_ => false);

    /// <summary>Questions shown so far (remembered answers are not counted again).</summary>
    public int QuestionsAsked { get; private set; }

    public ResourceDecision Decide(ResourceVerdict verdict)
    {
        switch (verdict.Kind)
        {
            case ResourceVerdictKind.Allowed:
                return ResourceDecision.Proceed;
            case ResourceVerdictKind.Rejected:
                return ResourceDecision.Rejected;
        }

        lock (_sync)
        {
            if (!_answers.TryGetValue(verdict.Reason, out var yes))
            {
                yes = _ask(verdict);
                _answers[verdict.Reason] = yes;
                QuestionsAsked++;
            }

            return yes ? ResourceDecision.Proceed : ResourceDecision.Declined;
        }
    }
}
