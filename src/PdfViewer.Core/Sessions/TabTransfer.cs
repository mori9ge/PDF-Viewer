namespace PdfViewer.Core.Sessions;

/// <summary>
/// All tabs of a window on their way into another window (decision 88): the sessions in tab order and which of them was
/// active (-1: none). Nothing in it is disposed or opened again.
/// </summary>
public sealed record TabBlock<TSession>(IReadOnlyList<TSession> Sessions, int ActiveIndex)
    where TSession : class, ITabSession;

/// <summary>What <see cref="TabManager{TSession}.TransferAllTo"/> did.</summary>
public enum TabTransferOutcome
{
    /// <summary>All tabs are in the target window; the source is empty and asked to close.</summary>
    Moved,

    /// <summary>Nothing happened: the same window, a closed window, or a tab that may not leave now.</summary>
    Refused,

    /// <summary>Taking them in failed half-way: every tab is back in the source window, in its order, nothing lost.</summary>
    RolledBack,
}

/// <summary>Result of moving all tabs of a window into another one.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Count">Number of tabs moved (0 unless <see cref="TabTransferOutcome.Moved"/>).</param>
/// <param name="Error">What went wrong for <see cref="TabTransferOutcome.RolledBack"/>.</param>
public readonly record struct TabTransferResult(TabTransferOutcome Outcome, int Count, Exception? Error);
