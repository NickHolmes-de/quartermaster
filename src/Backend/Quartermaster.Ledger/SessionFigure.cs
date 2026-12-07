namespace Quartermaster.Ledger;

/// <summary>A session's figures for its debrief (docs/voice-debriefs.md "What It Covers").</summary>
/// <param name="Start">When the session started, which names it among the runs' sessions.</param>
/// <param name="How">How it ended (<c>left</c>, <c>quit</c>, <c>game_stopped</c>); null while it goes on.</param>
/// <param name="Hours">Its time in the universe, from the loading screen's close to its end.</param>
/// <param name="Runs">The runs closed in it, the most profitable first.</param>
/// <param name="Rate">The profit of those runs over its hours, so that time between runs counts; null with no hours.</param>
/// <param name="RunningCosts">The running costs paid in it, in aUEC.</param>
/// <param name="Legs">The legs flown in it, counted or spoiled.</param>
/// <param name="OpenRuns">The runs still open, in any session.</param>
/// <param name="Unplaced">The entries waiting for the player's label.</param>
public sealed record SessionFigure(
    DateTimeOffset Start,
    string? How,
    double Hours,
    IReadOnlyList<RunFigure> Runs,
    long Profit,
    double? Rate,
    long RunningCosts,
    int Legs,
    int OpenRuns,
    int Unplaced);
