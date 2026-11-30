namespace Quartermaster.Ledger;

/// <summary>A run's place by rate among the last closed runs of its activity, itself included, and their median rate.</summary>
/// <param name="Place">1 for the best rate.</param>
/// <param name="Of">How many runs it is compared with, at most ten.</param>
public sealed record RunComparison(int Place, int Of, double MedianRate);

/// <summary>A session's figures for its debrief (docs/voice.md "What It Covers").</summary>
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

/// <summary>
/// The debriefs' figures, worked out in code from the same methods as the report (<c>CLAUDE.md</c> "Ground Rules",
/// docs/voice.md "What It Covers"): a run's place among the last ten of its activity, and a session's figures with its
/// rate, the derived reading "this session's aUEC per hour".
/// </summary>
public static class LedgerDebriefs
{
    /// <summary>How many runs a run is compared with, itself included.</summary>
    public const int LastRuns = 10;

    /// <summary>With fewer runs of its activity than this, a run has no comparison.</summary>
    public const int LeastForComparison = 4;

    /// <summary>
    /// The run's place by rate among the last ten closed runs of its activity that have a rate, by the end of their work,
    /// itself included, and their median rate; null with fewer than four such runs or a run with no rate.
    /// </summary>
    public static RunComparison? Compare(MoneyReport report, RunFigure run)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(run);
        if (run.Rate is not { } rate)
        {
            return null;
        }

        var last = report.Runs
            .Where(r => r.Run.Activity == run.Run.Activity && r.Rate is not null && r.Run.WorkEnd <= run.Run.WorkEnd)
            .OrderByDescending(r => r.Run.WorkEnd)
            .Take(LastRuns)
            .ToList();
        if (last.Count < LeastForComparison || !last.Contains(run))
        {
            return null;
        }

        var rates = last.Select(r => r.Rate!.Value).Order().ToList();
        return new RunComparison(1 + rates.Count(r => r > rate), last.Count, LedgerMeasures.Quantile(rates, 0.5));
    }

    /// <summary>The figures of the last session, or of the one that started at <paramref name="start"/>; null with none.</summary>
    public static SessionFigure? Session(IReadOnlyList<LedgerRecord> records, MoneyReport report, DateTimeOffset? start = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(report);
        var sessions = LedgerSessions.Derive(records);
        var session = start is { } named ? sessions.FirstOrDefault(s => s.Start == named) : sessions.Count > 0 ? sessions[^1] : null;
        if (session is null)
        {
            return null;
        }

        var hours = session.InGame is { } inGame && session.End > inGame ? (session.End - inGame).TotalHours : 0;
        var runs = report.Runs.Where(r => r.Run.Session == session.Start).OrderByDescending(r => r.Profit).ToList();
        var profit = runs.Sum(r => r.Profit);
        var costs = report.RunningCostFigures.Where(c => c.Time >= session.Start && c.Time <= session.End).Sum(c => c.Amount);
        var legs = LedgerLegs.Report(records).Legs.Count(leg => Departed(leg) is { } time && time >= session.Start && time <= session.End);
        return new SessionFigure(session.Start, session.How, hours, runs, profit, hours > 0 ? profit / hours : null, costs, legs, report.OpenRuns.Count, report.Unplaced);
    }

    private static DateTimeOffset? Departed(Leg leg) => leg switch
    {
        CountedLeg counted => counted.Departure.Time,
        SpoiledLeg spoiled => spoiled.Departure.Time,
        _ => null,
    };
}
