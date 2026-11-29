namespace Quartermaster.Ledger;

/// <summary>A span of a session in which the app was not watching.</summary>
internal readonly record struct Unwatched(DateTimeOffset From, DateTimeOffset To);

/// <summary>
/// A session, derived from the ledger's records, never stored (docs/ledger.md "A Session").
/// </summary>
/// <param name="Start">The <c>&lt;Join PU&gt;</c> line's time, which names the session.</param>
/// <param name="InGame">When the loading screen closed in the universe; null when it never did.</param>
/// <param name="End">When it ended, or, for a session cut short, the time of its last record.</param>
/// <param name="How">How it ended, as <see cref="SessionEnds"/> says; null for one cut short.</param>
/// <param name="Game">The game's version it was played on, where a record names it.</param>
/// <param name="Gaps">The spans in which the app was not watching, so that what was not seen is never counted as seen.</param>
internal sealed record LedgerSession(
    DateTimeOffset Start,
    DateTimeOffset? InGame,
    DateTimeOffset End,
    string? How,
    string? Game,
    IReadOnlyList<Unwatched> Gaps)
{
    /// <summary>Whether the app or the PC stopped before the session's end was written.</summary>
    public bool IsCutShort => How is null;
}

/// <summary>
/// Works out the sessions from the records in the order they were written.
/// </summary>
internal static class LedgerSessions
{
    public static IReadOnlyList<LedgerSession> Derive(IEnumerable<LedgerRecord> records)
    {
        var sessions = new List<LedgerSession>();
        Open? open = null;

        foreach (var record in records)
        {
            switch (record.Kind)
            {
                case LedgerKinds.SessionStart when open is not null && record.Time == open.Start:
                    // A repeat of the open session's start, as a write that failed part-way can leave.
                    continue;
                case LedgerKinds.SessionStart:
                    // A session still open when another starts never saw its end.
                    Close(ref open, sessions, how: null, at: null);
                    open = new Open(record.Time, record.Game, record.Time);
                    continue;
                case LedgerKinds.SessionEnd when open is not null && record.Session == open.Start:
                    Close(ref open, sessions, record.How, record.Time);
                    continue;
            }

            if (open is null)
            {
                continue;
            }

            switch (record.Kind)
            {
                case LedgerKinds.SessionInGame when record.Session == open.Start:
                    open.InGame ??= record.Time;
                    break;
                case LedgerKinds.AppStop:
                case LedgerKinds.Telemetry when record.State == TelemetryStates.Down:
                    open.LostAt ??= record.Time;
                    break;
                case LedgerKinds.AppStart:
                    // The app starts after a stop or after a crash, which wrote nothing: the gap runs from the
                    // last thing it saw.
                    open.Gaps.Add(new Unwatched(open.LostAt ?? open.Last, record.Time));
                    open.LostAt = null;
                    break;
                case LedgerKinds.Telemetry when record.State == TelemetryStates.Up && open.LostAt is { } lost:
                    open.Gaps.Add(new Unwatched(lost, record.Time));
                    open.LostAt = null;
                    break;
            }

            if (record.Session == open.Start || record.Kind == LedgerKinds.AppStart)
            {
                open.Last = record.Time;
            }
        }

        Close(ref open, sessions, how: null, at: null);
        return sessions;
    }

    private static void Close(ref Open? open, List<LedgerSession> sessions, string? how, DateTimeOffset? at)
    {
        if (open is null)
        {
            return;
        }

        sessions.Add(new LedgerSession(open.Start, open.InGame, at ?? open.Last, how, open.Game, open.Gaps));
        open = null;
    }

    private sealed class Open(DateTimeOffset start, string? game, DateTimeOffset last)
    {
        public DateTimeOffset Start { get; } = start;

        public string? Game { get; } = game;

        public DateTimeOffset? InGame { get; set; }

        public DateTimeOffset Last { get; set; } = last;

        public DateTimeOffset? LostAt { get; set; }

        public List<Unwatched> Gaps { get; } = [];
    }
}
