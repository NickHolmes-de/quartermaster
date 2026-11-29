using System.Globalization;

namespace Quartermaster.Ledger;

/// <summary>A run's figures (docs/ledger.md "The Measures").</summary>
/// <param name="Ship">The ship the player piloted longest during its work; null when it was not piloted.</param>
/// <param name="Hours">Its session time over its work, with time that runs share given equally.</param>
/// <param name="Profit">Its earnings, less its costs and the running costs counted against it, in aUEC.</param>
/// <param name="RunningCosts">The running costs counted against it, in aUEC.</param>
/// <param name="Rate">aUEC per hour; null for a run of less than a minute's work.</param>
internal sealed record RunFigure(LedgerRun Run, string? Ship, double Hours, long Profit, long RunningCosts, double? Rate);

/// <summary>The median and the quartiles of the runs' rates.</summary>
internal sealed record Spread(double Median, double LowerQuartile, double UpperQuartile);

/// <summary>The figures of one group of runs: an activity, a ship or a faction.</summary>
/// <param name="Name">The group; <see cref="LedgerMeasures.NoShip"/> and <see cref="LedgerMeasures.FactionUnknown"/> for the runs with none.</param>
/// <param name="Runs">How many closed runs are in it.</param>
/// <param name="Profit">Their profit together, in aUEC.</param>
/// <param name="Hours">Their hours together.</param>
/// <param name="Rate">The pooled rate, the profit over the hours, so that a long run weighs more than a short one; null with no hours.</param>
/// <param name="RunRates">The rate of each run that has one.</param>
/// <param name="Spread">Their median and quartiles, with at least four runs; with fewer, <paramref name="RunRates"/> is shown instead.</param>
internal sealed record GroupFigure(string Name, int Runs, long Profit, double Hours, double? Rate, IReadOnlyList<double> RunRates, Spread? Spread);

/// <summary>The figures of one period, in three cuts.</summary>
/// <param name="Period"><see cref="LedgerMeasures.AllTime"/>, or a calendar month in the PC's local time, <c>2026-01</c>.</param>
internal sealed record PeriodFigures(
    string Period,
    IReadOnlyList<GroupFigure> ByActivity,
    IReadOnlyList<GroupFigure> ByShip,
    IReadOnlyList<GroupFigure> ByFaction);

/// <summary>What the money report holds.</summary>
/// <param name="Runs">Each closed run's figures, by the time of its first entry.</param>
/// <param name="Periods">All time first, then each month with a run, oldest first.</param>
/// <param name="ApartSpent">The total of spending kept apart from the runs, as a positive number.</param>
/// <param name="ApartReceived">The total of income kept apart.</param>
/// <param name="RunningCostsOutsideRuns">The running costs that fall between runs and count against none, as a positive number.</param>
/// <param name="OpenRuns">The runs with costs and no earning yet, in no figure.</param>
/// <param name="RunningCostFigures">Each running cost with the runs it counts against.</param>
/// <param name="CostPeriods">Each ship's running costs by kind, all time and each month, with its hours flown.</param>
/// <param name="Unplaced">How many entries wait for the player's label.</param>
/// <param name="Unwatched">The changes made while the app was not watching.</param>
/// <param name="LabelsNotFound">How many labels for one entry match no entry.</param>
internal sealed record MoneyReport(
    IReadOnlyList<RunFigure> Runs,
    IReadOnlyList<PeriodFigures> Periods,
    long ApartSpent,
    long ApartReceived,
    long RunningCostsOutsideRuns,
    IReadOnlyList<LedgerRun> OpenRuns,
    IReadOnlyList<RunningCostFigure> RunningCostFigures,
    IReadOnlyList<CostPeriod> CostPeriods,
    int Unplaced,
    IReadOnlyList<LedgerEntry> Unwatched,
    int LabelsNotFound);

/// <summary>
/// Works out the money figures from the runs, in code (<c>CLAUDE.md</c> "Ground Rules"): aUEC per hour by activity,
/// ship and contract faction, each run's profit net of the running costs counted against it, and its hours. These are
/// the ledger's queries, which the console report prints and later phases call.
/// </summary>
internal static class LedgerMeasures
{
    public const string AllTime = "all";
    public const string NoShip = "no ship";
    public const string FactionUnknown = "faction unknown";

    /// <summary>A run of less work than this has no rate of its own, and still counts in the pooled rate.</summary>
    public static readonly TimeSpan LeastWork = TimeSpan.FromMinutes(1);

    /// <summary>With fewer runs than this, each run's rate is shown instead of a spread.</summary>
    private const int LeastForSpread = 4;

    /// <summary>
    /// The report for the ledger's records. <paramref name="local"/> says which calendar months the runs fall in.
    /// </summary>
    public static MoneyReport Report(IReadOnlyList<LedgerRecord> records, TimeZoneInfo local)
    {
        var set = LedgerRuns.Derive(records);
        var closed = set.Runs.Where(run => run.IsClosed && run.WorkEnd is not null).ToList();
        var hours = Hours(closed, LedgerSessions.Derive(records));
        var piloted = PilotedTime(records);
        var against = RunningCostsAgainst(set.RunningCosts, closed, records, out var outside);

        var figures = new List<RunFigure>();
        for (var index = 0; index < closed.Count; index++)
        {
            var run = closed[index];
            var work = run.WorkEnd!.Value - run.Start;
            var spent = against.GetValueOrDefault(index);
            var profit = run.Earnings - run.Costs - spent;
            var runHours = hours[index];
            figures.Add(new RunFigure(
                run,
                ShipOf(run, piloted),
                runHours,
                profit,
                spent,
                work >= LeastWork && runHours > 0 ? profit / runHours : null));
        }

        var periods = new List<PeriodFigures> { Period(AllTime, figures) };
        foreach (var month in figures.GroupBy(figure => Month(figure, local)).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            periods.Add(Period(month.Key, [.. month]));
        }

        var (costFigures, costPeriods) = LedgerRunningCosts.Work(set.RunningCosts, closed, records, piloted, local);

        return new MoneyReport(
            figures,
            periods,
            -set.Apart.Where(entry => entry.Entry.Amount < 0).Sum(entry => entry.Entry.Amount),
            set.Apart.Where(entry => entry.Entry.Amount > 0).Sum(entry => entry.Entry.Amount),
            outside,
            [.. set.Runs.Where(run => !run.IsClosed)],
            costFigures,
            costPeriods,
            set.Unplaced.Count,
            set.Unwatched,
            set.LabelsNotFound);
    }

    /// <summary>The month of a run's last earning, or for a run with none the end of its work, in the PC's local time.</summary>
    private static string Month(RunFigure figure, TimeZoneInfo local)
    {
        var earned = figure.Run.Entries.Where(entry => entry.Part == RunParts.Earning).Select(entry => (DateTimeOffset?)entry.Entry.Time).Max();
        var time = earned ?? figure.Run.WorkEnd!.Value;
        return TimeZoneInfo.ConvertTime(time, local).ToString("yyyy-MM", CultureInfo.InvariantCulture);
    }

    private static PeriodFigures Period(string period, IReadOnlyList<RunFigure> figures) => new(
        period,
        Groups(figures, figure => figure.Run.Activity),
        Groups(figures, figure => figure.Ship ?? NoShip),
        Groups(figures.Where(figure => figure.Run.Activity == Activities.Contract).ToList(), figure => figure.Run.Issuer ?? FactionUnknown));

    private static List<GroupFigure> Groups(IReadOnlyList<RunFigure> figures, Func<RunFigure, string> by) =>
        [
            .. figures
                .GroupBy(by, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => Group(group.Key, [.. group])),
        ];

    private static GroupFigure Group(string name, IReadOnlyList<RunFigure> figures)
    {
        var profit = figures.Sum(figure => figure.Profit);
        var hours = figures.Sum(figure => figure.Hours);
        var rates = figures.Where(figure => figure.Rate is not null).Select(figure => figure.Rate!.Value).Order().ToList();
        return new GroupFigure(
            name,
            figures.Count,
            profit,
            hours,
            hours > 0 ? profit / hours : null,
            rates,
            rates.Count >= LeastForSpread ? new Spread(Quantile(rates, 0.5), Quantile(rates, 0.25), Quantile(rates, 0.75)) : null);
    }

    /// <summary>A quantile of sorted values, by linear interpolation between the nearest two.</summary>
    internal static double Quantile(IReadOnlyList<double> sorted, double fraction)
    {
        var position = (sorted.Count - 1) * fraction;
        var below = (int)Math.Floor(position);
        var above = Math.Min(below + 1, sorted.Count - 1);
        return sorted[below] + ((sorted[above] - sorted[below]) * (position - below));
    }

    /// <summary>
    /// Each run's hours: the time within sessions, from the loading screen's close to the session's end, that its work
    /// covers. A minute that several runs share is split equally between them, so that each minute counts once.
    /// </summary>
    internal static double[] Hours(IReadOnlyList<LedgerRun> runs, IReadOnlyList<LedgerSession> sessions)
    {
        var played = sessions.Where(session => session.InGame is not null).Select(session => (From: session.InGame!.Value, To: session.End)).ToList();
        var bounds = runs.SelectMany(run => new[] { run.Start, run.WorkEnd!.Value })
            .Concat(played.SelectMany(span => new[] { span.From, span.To }))
            .Distinct()
            .Order()
            .ToList();
        var hours = new double[runs.Count];
        for (var i = 0; i + 1 < bounds.Count; i++)
        {
            var from = bounds[i];
            var to = bounds[i + 1];
            if (!played.Any(span => span.From <= from && to <= span.To))
            {
                continue;
            }

            var at = Enumerable.Range(0, runs.Count).Where(index => runs[index].Start <= from && to <= runs[index].WorkEnd!.Value).ToList();
            foreach (var index in at)
            {
                hours[index] += (to - from).TotalHours / at.Count;
            }
        }

        return hours;
    }

    /// <summary>
    /// The time the player piloted each ship: seated as the pilot, the ship's class known and the ship not landed.
    /// Time while the stream was down is not counted, since the ship is not known then (docs/ledger.md "Hours Flown").
    /// </summary>
    internal static List<(DateTimeOffset From, DateTimeOffset To, string Ship)> PilotedTime(IReadOnlyList<LedgerRecord> records)
    {
        var spans = new List<(DateTimeOffset, DateTimeOffset, string)>();
        (string Ship, DateTimeOffset Since)? current = null;
        foreach (var record in records)
        {
            var ship = record is { Session: not null, At: { Seat: "SEATED", Role: "PILOT", Landed: false, Ship: { } flown } }
                && record.Kind is not (LedgerKinds.AppStop or LedgerKinds.SessionEnd or LedgerKinds.GameStop)
                ? flown
                : null;
            if (current is { } open && ship != open.Ship)
            {
                spans.Add((open.Since, record.Time, open.Ship));
                current = null;
            }

            if (ship is not null && current is null)
            {
                current = (ship, record.Time);
            }
        }

        if (current is { } last && records.Count > 0)
        {
            spans.Add((last.Since, records[^1].Time, last.Ship));
        }

        return spans;
    }

    private static string? ShipOf(LedgerRun run, IReadOnlyList<(DateTimeOffset From, DateTimeOffset To, string Ship)> piloted)
    {
        var end = run.WorkEnd!.Value;
        return piloted
            .Select(span => (span.Ship, Time: Overlap(span.From, span.To, run.Start, end)))
            .Where(item => item.Time > TimeSpan.Zero)
            .GroupBy(item => item.Ship, StringComparer.Ordinal)
            .Select(group => (Ship: group.Key, Time: group.Aggregate(TimeSpan.Zero, (sum, item) => sum + item.Time)))
            .OrderByDescending(item => item.Time)
            .Select(item => item.Ship)
            .FirstOrDefault();
    }

    private static TimeSpan Overlap(DateTimeOffset from, DateTimeOffset to, DateTimeOffset start, DateTimeOffset end)
    {
        var low = from > start ? from : start;
        var high = to < end ? to : end;
        return high > low ? high - low : TimeSpan.Zero;
    }

    /// <summary>
    /// Counts each running cost against a run (docs/ledger.md "Running Costs"): the runs at work at its time, sharing it
    /// in whole aUEC; else the run whose work ended last, when it is paid at the first stop after that end, landed and
    /// before the next departure, in the same session; else it counts against none. The map is by index in
    /// <paramref name="runs"/>, in aUEC as a positive number.
    /// </summary>
    internal static Dictionary<int, long> RunningCostsAgainst(
        IReadOnlyList<RunningCostOf> costs,
        IReadOnlyList<LedgerRun> runs,
        IReadOnlyList<LedgerRecord> records,
        out long outside)
    {
        var against = new Dictionary<int, long>();
        outside = 0;
        foreach (var cost in costs)
        {
            var amount = -cost.Entry.Amount;
            var at = RunsAt(cost, runs, records);
            if (at.Count == 0)
            {
                outside += amount;
                continue;
            }

            for (var position = 0; position < at.Count; position++)
            {
                against[at[position]] = against.GetValueOrDefault(at[position]) + Share(amount, at.Count, position);
            }
        }

        return against;
    }

    /// <summary>
    /// The share of <paramref name="total"/> aUEC that the run at <paramref name="position"/> of <paramref name="count"/>
    /// runs, in time order, takes: each takes the whole part of an equal share, and the remainder goes one aUEC each to
    /// the first, so that the shares are whole, add back to the total exactly, and are the same at every load.
    /// </summary>
    internal static long Share(long total, int count, int position) =>
        (total / count) + (position < total % count ? 1 : 0);

    /// <summary>
    /// The runs a running cost counts against, by index in <paramref name="runs"/>: those at work at its time, else the
    /// run whose work ended last when it is paid at the first stop after that; none when it counts against no run.
    /// </summary>
    internal static List<int> RunsAt(RunningCostOf cost, IReadOnlyList<LedgerRun> runs, IReadOnlyList<LedgerRecord> records)
    {
        var time = cost.Entry.Time;
        var at = Enumerable.Range(0, runs.Count).Where(index => runs[index].Start <= time && time <= runs[index].WorkEnd!.Value).ToList();
        if (at.Count == 0 && AfterTheLastRun(cost, runs, records) is { } last)
        {
            at = [last];
        }

        return at;
    }

    /// <summary>The run whose work ended last before the cost, when the cost is paid in the first stop after it.</summary>
    private static int? AfterTheLastRun(RunningCostOf cost, IReadOnlyList<LedgerRun> runs, IReadOnlyList<LedgerRecord> records)
    {
        var time = cost.Entry.Time;
        int? last = null;
        for (var index = 0; index < runs.Count; index++)
        {
            if (runs[index].Session == cost.Entry.Session
                && runs[index].WorkEnd!.Value < time
                && (last is null || runs[index].WorkEnd > runs[last.Value].WorkEnd))
            {
                last = index;
            }
        }

        if (last is not { } found)
        {
            return null;
        }

        var end = runs[found].WorkEnd!.Value;
        var stops = records.Where(record => record.Kind == LedgerKinds.Landing && record.Session == cost.Entry.Session && record.Time >= end).ToList();
        var arrival = stops.FirstOrDefault(record => record.At?.Landed == true);
        if (arrival is null || arrival.Time > time)
        {
            return null;
        }

        var departure = stops.FirstOrDefault(record => record.At?.Landed == false && record.Time > arrival.Time);
        return departure is not null && departure.Time <= time ? null : found;
    }
}
