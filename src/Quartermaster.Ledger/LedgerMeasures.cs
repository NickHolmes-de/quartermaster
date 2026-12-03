using Quartermaster.Calendar;

namespace Quartermaster.Ledger;

/// <summary>A run's figures (docs/ledger.md "The Measures").</summary>
/// <param name="Ship">The ship the player piloted longest during its work; null when it was not piloted.</param>
/// <param name="Hours">Its session time over its work, with time that runs share given equally.</param>
/// <param name="Profit">Its earnings, less its costs and the running costs counted against it, in aUEC.</param>
/// <param name="RunningCosts">The running costs counted against it, in aUEC.</param>
/// <param name="Rate">aUEC per hour; null for a run of less than a minute's work.</param>
public sealed record RunFigure(LedgerRun Run, string? Ship, double Hours, long Profit, long RunningCosts, double? Rate);

/// <summary>The median and the quartiles of the runs' rates.</summary>
public sealed record Spread(double Median, double LowerQuartile, double UpperQuartile);

/// <summary>The figures of one group of runs: an activity, a ship or a faction.</summary>
/// <param name="Name">The group; <see cref="LedgerMeasures.NoShip"/> and <see cref="LedgerMeasures.FactionUnknown"/> for the runs with none.</param>
/// <param name="Runs">How many closed runs are in it.</param>
/// <param name="Profit">Their profit together, in aUEC.</param>
/// <param name="Hours">Their hours together.</param>
/// <param name="Rate">The pooled rate, the profit over the hours, so that a long run weighs more than a short one; null with no hours.</param>
/// <param name="RunRates">The rate of each run that has one.</param>
/// <param name="Spread">Their median and quartiles, with at least four runs; with fewer, <paramref name="RunRates"/> is shown instead.</param>
public sealed record GroupFigure(string Name, int Runs, long Profit, double Hours, double? Rate, IReadOnlyList<double> RunRates, Spread? Spread);

/// <summary>The figures of the runs whose work ended at one stop (docs/ledger.md "Earnings by Place").</summary>
/// <param name="Stop">The stop's raw name, as the ledger keeps it, of the run whose work ended first; null for "no stop".</param>
/// <param name="Figures">Its runs, profit, hours, pooled rate and spread, as for any group of runs.</param>
public sealed record StopEarnings(string? Stop, GroupFigure Figures);

/// <summary>The figures of one period, in three cuts.</summary>
/// <param name="Period"><see cref="LedgerMeasures.AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time.</param>
public sealed record PeriodFigures(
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
/// <param name="Set">The runs and each entry's place the report was worked out from, the same instances as <paramref name="Runs"/>' and <paramref name="OpenRuns"/>', so that a caller needs no second derivation.</param>
/// <param name="Sessions">The sessions it was worked out from.</param>
public sealed record MoneyReport(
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
    int LabelsNotFound,
    LedgerRunSet Set,
    IReadOnlyList<LedgerSession> Sessions);

/// <summary>
/// Works out the money figures from the runs, in code (<c>CLAUDE.md</c> "Ground Rules"): aUEC per hour by activity,
/// ship and contract faction, each run's profit net of the running costs counted against it, and its hours. These are
/// the ledger's queries, which the console report prints and later phases call.
/// </summary>
public static class LedgerMeasures
{
    public const string AllTime = LocalCalendar.AllTime;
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
        var sessions = LedgerSessions.Derive(records);
        var hours = Hours(closed, sessions);
        var piloted = PilotedTime(records);
        var runsAt = RunsAt(set.RunningCosts, closed, records);
        var against = RunningCostsAgainst(set.RunningCosts, runsAt, out var outside);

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
        foreach (var month in figures.GroupBy(figure => MonthKey(EarnedOn(figure, local))).OrderBy(group => group.Key))
        {
            periods.Add(Period(MonthName(month.Key), [.. month]));
        }

        var (costFigures, costPeriods) = LedgerRunningCosts.Work(set.RunningCosts, closed, runsAt, piloted, local);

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
            set.LabelsNotFound,
            set,
            sessions);
    }

    /// <summary>
    /// The closed runs of <paramref name="report"/> by the stop in effect at the end of their work (docs/ledger.md
    /// "Earnings by Place", <see cref="LedgerLegs.StopAt"/>), grouped by the stop's key as the routes are, the largest
    /// profit first. A run with no stop at its end is in the group whose stop is null.
    /// </summary>
    /// <param name="records">The ledger's records, which say where the player was.</param>
    /// <param name="report">The report <see cref="Report"/> gave for the same records.</param>
    /// <param name="local">Says which day and month a run falls in, as the report's periods do.</param>
    /// <param name="period"><see cref="AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time.</param>
    /// <param name="stopKey">Maps a raw stop name to its key; without it, the key is the raw name.</param>
    /// <param name="keep">
    /// The raw stop names whose runs are kept, compared as the set compares them; without it, every run is. A run with
    /// no stop is kept only without it.
    /// </param>
    public static IReadOnlyList<StopEarnings> ByStop(
        IReadOnlyList<LedgerRecord> records,
        MoneyReport report,
        TimeZoneInfo local,
        string period,
        Func<string, string>? stopKey = null,
        IReadOnlySet<string>? keep = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        var stopAt = LedgerLegs.StopAt(records);
        var key = stopKey ?? (stop => stop);
        return [.. report.Runs
            .Where(figure => LocalCalendar.InPeriod(EarnedOn(figure, local), period))
            .Select(figure => (Figure: figure, Stop: stopAt(figure.Run.WorkEnd!.Value)))
            .Where(run => keep is null || (run.Stop is { } stop && keep.Contains(stop)))
            .GroupBy(run => run.Stop is { } stop ? key(stop) : null)
            .Select(group =>
            {
                var stop = group.OrderBy(run => run.Figure.Run.WorkEnd).First().Stop;
                return new StopEarnings(stop, Group(stop ?? string.Empty, [.. group.Select(run => run.Figure)]));
            })
            .OrderByDescending(stop => stop.Figures.Profit)
            .ThenBy(stop => stop.Stop, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The figures of the closed runs of <paramref name="report"/> in <paramref name="period"/>: <see cref="AllTime"/>, a
    /// calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time. A run falls on the day of its
    /// last earning, as it falls in that month. Null when no run falls in it.
    /// </summary>
    public static PeriodFigures? Over(MoneyReport report, TimeZoneInfo local, string period)
    {
        ArgumentNullException.ThrowIfNull(report);
        var figures = report.Runs.Where(figure => LocalCalendar.InPeriod(EarnedOn(figure, local), period)).ToList();
        return figures.Count == 0 ? null : Period(period, figures);
    }

    /// <summary>The day of a run's last earning, or for a run with none the end of its work, in the PC's local time.</summary>
    public static DateOnly EarnedOn(RunFigure figure, TimeZoneInfo local)
    {
        var earned = figure.Run.Entries.Where(entry => entry.Part == RunPart.Earning).Select(entry => (DateTimeOffset?)entry.Entry.Time).Max();
        return LocalCalendar.LocalDate(earned ?? figure.Run.WorkEnd!.Value, local);
    }

    /// <summary>The month of <paramref name="date"/> as a key that sorts as the months do, so that no name is formatted to compare.</summary>
    internal static (int Year, int Month) MonthKey(DateOnly date) => (date.Year, date.Month);

    /// <summary>The month's name as a period, <c>yyyy-MM</c>, formatted once for each month.</summary>
    internal static string MonthName((int Year, int Month) month) => LocalCalendar.MonthOf(new DateOnly(month.Year, month.Month, 1));

    private static PeriodFigures Period(string period, IReadOnlyList<RunFigure> figures) => new(
        period,
        Groups(figures, figure => figure.Run.Activity.Name),
        Groups(figures, figure => figure.Ship ?? NoShip),
        Groups(figures.Where(figure => figure.Run.Activity == RunActivity.Contract).ToList(), figure => figure.Run.Issuer ?? FactionUnknown));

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
    /// covers. A minute that several runs share is split equally between them, so that each minute counts once. The
    /// intervals between the bounds are taken in order, with the sessions played and the runs at work kept as they go,
    /// so that each interval is not tested against every session and run.
    /// </summary>
    internal static double[] Hours(IReadOnlyList<LedgerRun> runs, IReadOnlyList<LedgerSession> sessions)
    {
        var played = sessions.Where(session => session.InGame is not null).Select(session => (From: session.InGame!.Value, To: session.End)).OrderBy(span => span.From).ToList();
        var bounds = runs.SelectMany(run => new[] { run.Start, run.WorkEnd!.Value })
            .Concat(played.SelectMany(span => new[] { span.From, span.To }))
            .Distinct()
            .Order()
            .ToList();
        var byStart = Enumerable.Range(0, runs.Count).OrderBy(index => runs[index].Start).ToList();
        var playing = new List<(DateTimeOffset From, DateTimeOffset To)>();
        var atWork = new List<int>();
        var nextSpan = 0;
        var nextRun = 0;
        var hours = new double[runs.Count];
        for (var i = 0; i + 1 < bounds.Count; i++)
        {
            var from = bounds[i];
            var to = bounds[i + 1];

            // Every start and end is a bound, so an interval is wholly within a span or a run's work, or wholly outside.
            while (nextSpan < played.Count && played[nextSpan].From <= from)
            {
                playing.Add(played[nextSpan++]);
            }

            playing.RemoveAll(span => span.To < to);
            while (nextRun < byStart.Count && runs[byStart[nextRun]].Start <= from)
            {
                atWork.Add(byStart[nextRun++]);
            }

            atWork.RemoveAll(index => runs[index].WorkEnd!.Value < to);
            if (playing.Count == 0)
            {
                continue;
            }

            foreach (var index in atWork)
            {
                hours[index] += (to - from).TotalHours / atWork.Count;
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
            var ship = record is { Session: not null, At: { IsPilotSeated: true, Landed: false, Ship: { } flown } }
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
    /// before the next departure, in the same session; else it counts against none. The map is by index in the runs,
    /// in aUEC as a positive number.
    /// </summary>
    /// <param name="runsAt">For each cost, the runs it counts against, from <see cref="RunsAt"/>.</param>
    internal static Dictionary<int, long> RunningCostsAgainst(
        IReadOnlyList<RunningCostOf> costs,
        IReadOnlyList<IReadOnlyList<int>> runsAt,
        out long outside)
    {
        var against = new Dictionary<int, long>();
        outside = 0;
        for (var index = 0; index < costs.Count; index++)
        {
            var amount = -costs[index].Entry.Amount;
            var at = runsAt[index];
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
    /// For each running cost, the runs it counts against, by index in <paramref name="runs"/> and in that order: those
    /// at work at its time, else the run whose work ended last in its session when it is paid at the first stop after
    /// that; none when it counts against no run. Worked out once for all the costs, in one pass over them in time
    /// order, with the runs at work kept as the pass goes and the landings indexed by session, so that it stays close
    /// to linear in the ledger's size. The records are in time order, as the load gives them.
    /// </summary>
    internal static IReadOnlyList<int>[] RunsAt(IReadOnlyList<RunningCostOf> costs, IReadOnlyList<LedgerRun> runs, IReadOnlyList<LedgerRecord> records)
    {
        var landings = new Dictionary<SessionKey, SessionLandings>();
        foreach (var record in records.Where(record => record.Kind == LedgerKinds.Landing))
        {
            var key = new SessionKey(record.Session);
            if (!landings.TryGetValue(key, out var stops))
            {
                landings[key] = stops = new SessionLandings();
            }

            stops.Add(record);
        }

        foreach (var stops in landings.Values)
        {
            stops.Index();
        }

        var byStart = Enumerable.Range(0, runs.Count).OrderBy(index => runs[index].Start).ToList();
        var byEnd = Enumerable.Range(0, runs.Count).OrderBy(index => runs[index].WorkEnd!.Value).ToList();
        var atWork = new List<int>();
        var lastEnded = new Dictionary<SessionKey, int>();
        var started = 0;
        var ended = 0;
        var result = new IReadOnlyList<int>[costs.Count];
        foreach (var index in Enumerable.Range(0, costs.Count).OrderBy(index => costs[index].Entry.Time))
        {
            var time = costs[index].Entry.Time;
            while (started < byStart.Count && runs[byStart[started]].Start <= time)
            {
                atWork.Add(byStart[started++]);
            }

            atWork.RemoveAll(run => runs[run].WorkEnd!.Value < time);

            // The run whose work ended last before the cost in each session; of two that ended together, the first.
            while (ended < byEnd.Count && runs[byEnd[ended]].WorkEnd!.Value < time)
            {
                var run = byEnd[ended++];
                var session = new SessionKey(runs[run].Session);
                if (!lastEnded.TryGetValue(session, out var held) || runs[run].WorkEnd > runs[held].WorkEnd)
                {
                    lastEnded[session] = run;
                }
            }

            if (atWork.Count > 0)
            {
                result[index] = [.. atWork.Order()];
                continue;
            }

            var key = new SessionKey(costs[index].Entry.Session);
            result[index] = lastEnded.TryGetValue(key, out var last)
                && landings.TryGetValue(key, out var stops)
                && stops.IsAtTheFirstStopAfter(runs[last].WorkEnd!.Value, time)
                ? [last]
                : [];
        }

        return result;
    }

    /// <summary>A session, or none, as a key.</summary>
    private readonly record struct SessionKey(DateTimeOffset? Session);

    /// <summary>
    /// The <c>landing</c> records of one session, in time order, with the next arrival and the next departure from each,
    /// so that a cost finds its stop by one binary search.
    /// </summary>
    private sealed class SessionLandings
    {
        private readonly List<LedgerRecord> _landings = [];
        private int[] _nextArrival = [];
        private int[] _nextDeparture = [];

        public void Add(LedgerRecord landing) => _landings.Add(landing);

        public void Index()
        {
            _nextArrival = new int[_landings.Count + 1];
            _nextDeparture = new int[_landings.Count + 1];
            _nextArrival[^1] = _nextDeparture[^1] = -1;
            for (var index = _landings.Count - 1; index >= 0; index--)
            {
                var landed = _landings[index].At?.Landed;
                _nextArrival[index] = landed == true ? index : _nextArrival[index + 1];
                _nextDeparture[index] = landed == false ? index : _nextDeparture[index + 1];
            }
        }

        /// <summary>
        /// Whether <paramref name="time"/> is at the first stop from <paramref name="end"/>: after its arrival, the first
        /// at or after the end, and before the departure that follows.
        /// </summary>
        public bool IsAtTheFirstStopAfter(DateTimeOffset end, DateTimeOffset time)
        {
            var arrival = _nextArrival[From(end, after: false)];
            if (arrival < 0 || _landings[arrival].Time > time)
            {
                return false;
            }

            var departure = _nextDeparture[From(_landings[arrival].Time, after: true)];
            return departure < 0 || _landings[departure].Time > time;
        }

        /// <summary>The first landing at <paramref name="time"/> or later, or with <paramref name="after"/> later only.</summary>
        private int From(DateTimeOffset time, bool after)
        {
            var low = 0;
            var high = _landings.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                var before = after ? _landings[middle].Time <= time : _landings[middle].Time < time;
                if (before)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }
    }
}
