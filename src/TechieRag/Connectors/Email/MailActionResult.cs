namespace TechieRag.Connectors.Email;

/// <summary>What happened to one message (REQ-RAG-110 / BRD-169).</summary>
/// <param name="Action">The action this result answers.</param>
/// <param name="Outcome">Done, skipped or failed.</param>
/// <param name="Strategy">How the move was carried out, for a move or a Trash; otherwise <see cref="MailMoveStrategy.None"/>.</param>
/// <param name="TargetFolder">The folder the message was moved to (for Trash, the resolved Trash folder), or null.</param>
/// <param name="Code">A <see cref="MailActionCodes"/> value when the outcome is not <see cref="MailActionOutcome.Done"/>; switch on this, never on <paramref name="Reason"/>.</param>
/// <param name="Reason">An English explanation for logs and operators, or null.</param>
public sealed record MailActionResult(
    MailAction Action,
    MailActionOutcome Outcome,
    MailMoveStrategy Strategy = MailMoveStrategy.None,
    string? TargetFolder = null,
    string? Code = null,
    string? Reason = null)
{
    /// <summary>
    /// Gets the UID the target folder gave the message on a move or a Trash that was done, as the server
    /// reported it in <c>COPYUID</c> (RFC 4315 UIDPLUS); null when the server reported none or the action
    /// moved nothing (REQ-RAG-178, Sevak TR-RAG-066).
    /// </summary>
    /// <remarks>
    /// With <see cref="TargetFolder"/> and <see cref="NewUidValidity"/> it names the moved message, so a host
    /// can move it back without searching: <c>new MailMessageRef(TargetFolder, NewUid, NewUidValidity)</c>.
    /// </remarks>
    public string? NewUid { get; init; }

    /// <summary>Gets the target folder's UIDVALIDITY from the same <c>COPYUID</c>; null with <see cref="NewUid"/>.</summary>
    public string? NewUidValidity { get; init; }
}
