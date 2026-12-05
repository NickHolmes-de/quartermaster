namespace Quartermaster.Ledger;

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
