namespace Quartermaster.Ledger;

/// <summary>
/// A session, derived from the ledger's records, never stored (docs/ledger.md "A Session").
/// </summary>
/// <param name="Start">The <c>&lt;Join PU&gt;</c> line's time, which names the session.</param>
/// <param name="InGame">When the loading screen closed in the universe; null when it never did.</param>
/// <param name="End">When it ended, or, for a session cut short, the time of its last record.</param>
/// <param name="How">How it ended, as <see cref="SessionEnds"/> says; null for one cut short.</param>
/// <param name="Game">The game's version it was played on, where a record names it.</param>
/// <param name="Gaps">The spans in which the app was not watching, so that what was not seen is never counted as seen.</param>
public sealed record LedgerSession(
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
