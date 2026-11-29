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
internal sealed record LedgerEntry(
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

/// <summary>Works out the entries from the records in the order they were written.</summary>
internal static class LedgerEntries
{
    /// <summary>
    /// The entries. The first balance in the ledger is no entry, only the start, and neither is a balance that
    /// did not change, as the first one after the stream answers again often is.
    /// </summary>
    public static IReadOnlyList<LedgerEntry> Derive(IEnumerable<LedgerRecord> records)
    {
        var entries = new List<LedgerEntry>();
        var piloted = new Dictionary<DateTimeOffset, string>();
        long? last = null;
        var lastTime = default(DateTimeOffset);
        var gap = false;

        foreach (var record in records)
        {
            if (record.Kind is LedgerKinds.AppStop or LedgerKinds.AppStart or LedgerKinds.GameStart or LedgerKinds.GameStop
                || record is { Kind: LedgerKinds.Telemetry, State: TelemetryStates.Down })
            {
                gap = true;
            }

            if (record is { Session: { } session, At: { Role: CrewRoles.Pilot, Ship: { } ship } })
            {
                piloted[session] = ship;
            }

            if (record is not { Kind: LedgerKinds.Balance, Value: { } value })
            {
                continue;
            }

            if (last is { } before && value != before)
            {
                var watched = !gap;
                entries.Add(new LedgerEntry(
                    record.Time,
                    lastTime,
                    value - before,
                    watched,
                    record.Session,
                    watched ? record.At : null,
                    record.Session is { } at && piloted.TryGetValue(at, out var pilotedShip) ? pilotedShip : null));
            }

            last = value;
            lastTime = record.Time;
            gap = false;
        }

        return entries;
    }
}
