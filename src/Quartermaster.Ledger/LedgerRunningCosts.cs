using Quartermaster.Calendar;

namespace Quartermaster.Ledger;

/// <summary>An amount spent on one kind of running cost.</summary>
/// <param name="Kind">One of <see cref="RunningCosts"/>.</param>
/// <param name="Amount">In aUEC, as a positive number.</param>
public sealed record KindCost(string Kind, long Amount);

/// <summary>One running cost with the run or runs it counts against (docs/ledger.md "Running Costs").</summary>
/// <param name="Ship">The ship it is kept against; <see cref="LedgerMeasures.NoShip"/> for none.</param>
/// <param name="Kind">One of <see cref="RunningCosts"/>.</param>
/// <param name="Amount">In aUEC, as a positive number.</param>
/// <param name="Runs">The runs it counts against, the amount shared equally between them in whole aUEC (<see cref="LedgerMeasures.Share"/>); empty for a cost outside the runs.</param>
public sealed record RunningCostFigure(DateTimeOffset Time, string Ship, string Kind, long Amount, IReadOnlyList<LedgerRun> Runs);

/// <summary>One ship's running costs in one period.</summary>
/// <param name="ByKind">Each kind with a cost, in the order fuel, ammunition, repair, unknown.</param>
/// <param name="Total">All its running costs, in aUEC.</param>
/// <param name="AgainstRuns">The part of the total that counts against a run.</param>
/// <param name="OutsideRuns">The part of the total that counts against none.</param>
/// <param name="HoursFlown">The time it was piloted and not landed (docs/ledger.md "Hours Flown").</param>
/// <param name="PerHourFlown">The total over the hours flown; null when it was not flown.</param>
public sealed record ShipCosts(
    string Ship,
    IReadOnlyList<KindCost> ByKind,
    long Total,
    long AgainstRuns,
    long OutsideRuns,
    double HoursFlown,
    double? PerHourFlown);

/// <summary>The ships' running costs over one period.</summary>
/// <param name="Period"><see cref="LedgerMeasures.AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time.</param>
/// <param name="Ships">Each ship with a cost or flown time in it, by name.</param>
public sealed record CostPeriod(string Period, IReadOnlyList<ShipCosts> Ships);

/// <summary>
/// The running costs of one kind paid at one stop over a period (docs/ledger.md "Running Costs by Stop"): the player's
/// own past payments, never a price per unit or the market's.
/// </summary>
/// <param name="Stop">The stop's raw name, as the ledger keeps it, of its first payment; null for "no stop".</param>
/// <param name="Kind">One of <see cref="RunningCosts"/>, or null for every kind together.</param>
/// <param name="Payments">How many payments.</param>
/// <param name="Total">Their total, in aUEC.</param>
/// <param name="Median">The median payment, in aUEC.</param>
/// <param name="Last">The time of the last payment.</param>
public sealed record StopCosts(string? Stop, string? Kind, int Payments, long Total, double Median, DateTimeOffset Last);

/// <summary>
/// Works out each ship's running costs over time (docs/ledger.md "Running Costs Over Time"), from the costs the runs
/// placed and the time the ships were flown, and the running costs by stop.
/// </summary>
public static class LedgerRunningCosts
{
    /// <summary>
    /// The running costs by stop (docs/ledger.md "Running Costs by Stop"): each cost placed at the stop in effect at its
    /// time (<see cref="LedgerLegs.StopAt"/>), grouped by the stop's key, as the routes are (docs/ledger.md "Routes"), the
    /// most paid first.
    /// </summary>
    /// <param name="records">The ledger's records, which say where the player was.</param>
    /// <param name="costs">The running costs <see cref="LedgerMeasures.Report"/> placed.</param>
    /// <param name="local">Says which day and month a cost falls in.</param>
    /// <param name="period"><see cref="LedgerMeasures.AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time.</param>
    /// <param name="kind">One of <see cref="RunningCosts"/>, or null for every kind together, unknown included.</param>
    /// <param name="stopKey">Maps a raw stop name to its key; without it, the key is the raw name.</param>
    /// <param name="keep">
    /// The raw stop names whose costs are kept, compared as the set compares them; without it, every cost is. A cost
    /// with no stop is kept only without it.
    /// </param>
    public static IReadOnlyList<StopCosts> ByStop(
        IReadOnlyList<LedgerRecord> records,
        IReadOnlyList<RunningCostFigure> costs,
        TimeZoneInfo local,
        string period,
        string? kind,
        Func<string, string>? stopKey = null,
        IReadOnlySet<string>? keep = null)
    {
        ArgumentNullException.ThrowIfNull(costs);
        var stopAt = LedgerLegs.StopAt(records);
        var key = stopKey ?? (stop => stop);
        return [.. costs
            .Where(cost => (kind is null || cost.Kind == kind) && LocalCalendar.InPeriod(cost.Time, local, period))
            .Select(cost => (Cost: cost, Stop: stopAt(cost.Time)))
            .Where(paid => keep is null || (paid.Stop is { } stop && keep.Contains(stop)))
            .GroupBy(paid => paid.Stop is { } stop ? key(stop) : null)
            .Select(group =>
            {
                var amounts = group.Select(paid => (double)paid.Cost.Amount).Order().ToList();
                return new StopCosts(
                    group.OrderBy(paid => paid.Cost.Time).First().Stop,
                    kind,
                    amounts.Count,
                    group.Sum(paid => paid.Cost.Amount),
                    LedgerMeasures.Quantile(amounts, 0.5),
                    group.Max(paid => paid.Cost.Time));
            })
            .OrderByDescending(stop => stop.Total)
            .ThenBy(stop => stop.Stop, StringComparer.Ordinal)];
    }

    private static readonly string[] KindOrder = [RunningCosts.Fuel, RunningCosts.Ammunition, RunningCosts.Repair, RunningCosts.Unknown];

    /// <param name="costs">The running costs the runs placed.</param>
    /// <param name="runs">The closed runs, which a cost counts against.</param>
    /// <param name="runsAt">For each cost, the runs it counts against, from <see cref="LedgerMeasures.RunsAt"/>.</param>
    /// <param name="piloted">The time each ship was piloted and not landed.</param>
    /// <param name="local">Says which calendar months the costs and the flown time fall in.</param>
    internal static (List<RunningCostFigure> Costs, List<CostPeriod> Periods) Work(
        IReadOnlyList<RunningCostOf> costs,
        IReadOnlyList<LedgerRun> runs,
        IReadOnlyList<IReadOnlyList<int>> runsAt,
        IReadOnlyList<(DateTimeOffset From, DateTimeOffset To, string Ship)> piloted,
        TimeZoneInfo local)
    {
        var figures = costs
            .Select((cost, index) => new RunningCostFigure(
                cost.Entry.Time,
                cost.Ship ?? LedgerMeasures.NoShip,
                cost.Kind,
                -cost.Entry.Amount,
                [.. runsAt[index].Select(run => runs[run])]))
            .ToList();

        var flown = Flown(piloted, local);
        var periods = new List<CostPeriod> { Period(LedgerMeasures.AllTime, figures, flown) };
        // Each cost and each day flown grouped by its month once, so that no month rescans them.
        var figuresBy = figures.ToLookup(figure => LedgerMeasures.MonthKey(LocalCalendar.LocalDate(figure.Time, local)));
        var flownBy = flown.ToLookup(item => LedgerMeasures.MonthKey(item.Day));
        foreach (var month in figuresBy.Select(group => group.Key).Union(flownBy.Select(group => group.Key)).Order())
        {
            periods.Add(Period(LedgerMeasures.MonthName(month), [.. figuresBy[month]], [.. flownBy[month]]));
        }

        return (figures, periods);
    }

    /// <summary>
    /// The ships' running costs over <paramref name="period"/>, worked out as the report's months are: <see
    /// cref="LedgerMeasures.AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local
    /// time, so that a day has its costs and its hours flown as a month has.
    /// </summary>
    /// <param name="records">The ledger's records, which say when each ship was piloted.</param>
    /// <param name="report">The report <see cref="LedgerMeasures.Report"/> gave for the same records.</param>
    public static CostPeriod Over(IReadOnlyList<LedgerRecord> records, MoneyReport report, TimeZoneInfo local, string period)
    {
        ArgumentNullException.ThrowIfNull(report);
        var flown = Flown(LedgerMeasures.PilotedTime(records), local);
        return Period(
            period,
            [.. report.RunningCostFigures.Where(figure => LocalCalendar.InPeriod(figure.Time, local, period))],
            [.. flown.Where(item => LocalCalendar.InPeriod(item.Day, period))]);
    }

    /// <summary>The time each ship was piloted, cut at the local midnights, with the hours on each day.</summary>
    private static List<(DateOnly Day, string Ship, double Hours)> Flown(
        IReadOnlyList<(DateTimeOffset From, DateTimeOffset To, string Ship)> piloted,
        TimeZoneInfo local)
    {
        var flown = new List<(DateOnly Day, string Ship, double Hours)>();
        foreach (var (from, to, ship) in piloted)
        {
            foreach (var (day, hours) in LocalCalendar.Days(from, to, local))
            {
                flown.Add((day, ship, hours));
            }
        }

        return flown;
    }

    private static CostPeriod Period(
        string period,
        IReadOnlyList<RunningCostFigure> figures,
        IReadOnlyList<(DateOnly Day, string Ship, double Hours)> flown)
    {
        var ships = figures.Select(figure => figure.Ship).Concat(flown.Select(item => item.Ship)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return new CostPeriod(
            period,
            [
                .. ships.Select(ship =>
                {
                    var own = figures.Where(figure => figure.Ship == ship).ToList();
                    var total = own.Sum(figure => figure.Amount);
                    var hours = flown.Where(item => item.Ship == ship).Sum(item => item.Hours);
                    return new ShipCosts(
                        ship,
                        [
                            .. KindOrder
                                .Select(kind => new KindCost(kind, own.Where(figure => figure.Kind == kind).Sum(figure => figure.Amount)))
                                .Where(kind => kind.Amount > 0),
                        ],
                        total,
                        own.Where(figure => figure.Runs.Count > 0).Sum(figure => figure.Amount),
                        own.Where(figure => figure.Runs.Count == 0).Sum(figure => figure.Amount),
                        hours,
                        hours > 0 ? total / hours : null);
                }),
            ]);
    }

}
