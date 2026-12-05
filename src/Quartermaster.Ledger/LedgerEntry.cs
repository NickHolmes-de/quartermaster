namespace Quartermaster.Ledger;

/// <summary>
/// A change of the balance, derived from two <c>balance</c> records in a row and never stored (docs/ledger.md "An
/// Entry").
/// </summary>
/// <param name="Time">The later record's time. For an unwatched entry the change was made somewhere in <paramref name="From"/> to this.</param>
/// <param name="From">The earlier record's time.</param>
/// <param name="Amount">The later balance less the earlier: positive for a credit, negative for a debit.</param>
/// <param name="IsWatched">Whether the app watched the whole span: no <c>telemetry</c> down, <c>app.stop</c>, <c>app.start</c> or game start or stop between the records.</param>
/// <param name="Session">The later record's session.</param>
/// <param name="Context">The later record's context; none for an unwatched entry, since nothing says what it was for.</param>
/// <param name="PilotedShip">The ship the player last piloted in the session, as of the later record, for a cost paid on foot.</param>
public sealed record LedgerEntry(
    DateTimeOffset Time,
    DateTimeOffset From,
    long Amount,
    bool IsWatched,
    DateTimeOffset? Session,
    LedgerContext? Context,
    string? PilotedShip)
{
    public bool IsCredit => Amount > 0;
}
