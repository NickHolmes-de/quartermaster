using System.Globalization;
using Quartermaster.Ledger;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.App;

/// <summary>
/// The ledger's queries as the LLM's tools (docs/voice.md "The Ledger's Queries as Tools"): each reads the ledger's
/// file, works out the console report's figures with <see cref="LedgerMeasures"/>, and returns only the allow-list's
/// records (DATA-13), with every figure rounded as it is to be spoken (<see cref="Figures"/>), every name from the game
/// cleaned and cut at 64 characters, a ship's class as its name, and at most 20 rows, the largest first.
/// </summary>
/// <param name="load">Reads the ledger's records, at each query: <see cref="FromFile"/>.</param>
/// <param name="local">The PC's time zone, which the periods and dates are in.</param>
internal sealed class LedgerQueries(Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load, TimeZoneInfo local, TimeProvider time) : ILedgerQueries
{
    public const string NoRunNote = "no run in this period";
    public const string NoCostNote = "no running cost in this period";

    public async Task<EarningsResult> EarningsAsync(LedgerPeriod period, EarningsBy by, CancellationToken cancellation)
    {
        var report = LedgerMeasures.Report(await LoadAsync(cancellation), local);
        var month = Month(period);
        var grouping = by.ToString().ToLowerInvariant();
        if (report.Periods.FirstOrDefault(p => p.Period == month) is not { } figures)
        {
            return new EarningsResult(Label(period, month), grouping, [], null, "0", "0", "0.0", null, NoRunNote);
        }

        var groups = (by switch
        {
            EarningsBy.Activity => figures.ByActivity,
            EarningsBy.Ship => figures.ByShip,
            _ => figures.ByFaction,
        }).OrderByDescending(g => g.Profit).ToList();
        var profit = figures.ByActivity.Sum(g => g.Profit);
        var hours = figures.ByActivity.Sum(g => g.Hours);
        return new EarningsResult(
            Label(period, month),
            grouping,
            [.. groups.Take(LlmAllowList.MostRows).Select(g => Group(g, by))],
            groups.Count > LlmAllowList.MostRows ? groups.Count - LlmAllowList.MostRows : null,
            Figures.Count(figures.ByActivity.Sum(g => g.Runs)),
            Figures.Aeuc(profit),
            Figures.Hours(hours),
            hours > 0 ? Figures.Aeuc(profit / hours) : null,
            groups.Count == 0 ? NoRunNote : null);
    }

    public async Task<RecentRunsResult> RecentRunsAsync(int count, string? activity, CancellationToken cancellation)
    {
        var report = LedgerMeasures.Report(await LoadAsync(cancellation), local);
        var runs = report.Runs
            .Where(r => activity is null || r.Run.Activity == activity)
            .OrderByDescending(r => r.Run.WorkEnd)
            .Take(count)
            .Select(r => Run(r, local))
            .ToList();
        return new RecentRunsResult(runs, runs.Count == 0 ? "no closed run" : null);
    }

    public async Task<RunningCostsResult> RunningCostsAsync(LedgerPeriod period, CancellationToken cancellation)
    {
        var report = LedgerMeasures.Report(await LoadAsync(cancellation), local);
        var month = Month(period);
        var ships = report.CostPeriods.FirstOrDefault(p => p.Period == month)?.Ships.OrderByDescending(s => s.Total).ToList() ?? [];
        return new RunningCostsResult(
            Label(period, month),
            [.. ships.Take(LlmAllowList.MostRows).Select(Ship)],
            ships.Count > LlmAllowList.MostRows ? ships.Count - LlmAllowList.MostRows : null,
            ships.Count == 0 ? NoCostNote : null);
    }

    public async Task<LedgerStatusResult> StatusAsync(CancellationToken cancellation)
    {
        var report = LedgerMeasures.Report(await LoadAsync(cancellation), local);
        var now = time.GetUtcNow();
        var open = report.OpenRuns.OrderByDescending(r => r.Costs).ToList();
        return new LedgerStatusResult(
            [.. open.Take(LlmAllowList.MostRows).Select(r => new OpenRunResult(r.Activity, Figures.Aeuc(r.Costs), Figures.Count((long)(now - r.Start).TotalDays)))],
            open.Count > LlmAllowList.MostRows ? open.Count - LlmAllowList.MostRows : null,
            Figures.Aeuc(report.ApartSpent),
            Figures.Aeuc(report.ApartReceived),
            Figures.Count(report.Unplaced));
    }

    /// <summary>The month a period stands for, as the report names it: <c>all</c> or <c>yyyy-MM</c>.</summary>
    internal string Month(LedgerPeriod period)
    {
        var today = TimeZoneInfo.ConvertTime(time.GetUtcNow(), local);
        return period.Value switch
        {
            LedgerPeriod.All => LedgerMeasures.AllTime,
            LedgerPeriod.ThisMonth => today.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            LedgerPeriod.LastMonth => today.AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture),
            var month => month,
        };
    }

    private static string Label(LedgerPeriod period, string month) =>
        period.Value == month ? month : $"{period.Value} ({month})";

    private static EarningsGroup Group(GroupFigure group, EarningsBy by)
    {
        var name = group.Name;
        return new EarningsGroup(
            by == EarningsBy.Activity ? name : null,
            by == EarningsBy.Ship ? (name == LedgerMeasures.NoShip ? name : SpokenText.ShipName(name)) : null,
            by == EarningsBy.Faction ? SpokenText.Name(name) : null,
            Figures.Count(group.Runs),
            Figures.Aeuc(group.Profit),
            Figures.Hours(group.Hours),
            group.Rate is { } rate ? Figures.Aeuc(rate) : null,
            group.Spread is { } spread ? new SpreadResult(Figures.Aeuc(spread.Median), Figures.Aeuc(spread.LowerQuartile), Figures.Aeuc(spread.UpperQuartile)) : null,
            group.Spread is null ? [.. group.RunRates.Select(r => Figures.Aeuc(r))] : null);
    }

    /// <summary>A closed run as <c>recent_runs</c> and a run's debrief give it, its date in <paramref name="local"/> time.</summary>
    internal static RunResult Run(RunFigure figure, TimeZoneInfo local) => new(
        figure.Run.Activity,
        figure.Ship is { } ship ? SpokenText.ShipName(ship) : null,
        figure.Run.Issuer is { } issuer ? SpokenText.Name(issuer) : null,
        TimeZoneInfo.ConvertTime(figure.Run.WorkEnd!.Value, local).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Figures.Aeuc(figure.Profit),
        Figures.Hours(figure.Hours),
        figure.Rate is { } rate ? Figures.Aeuc(rate) : null,
        Figures.Aeuc(figure.RunningCosts));

    private static ShipCostResult Ship(ShipCosts ship) => new(
        SpokenText.ShipName(ship.Ship),
        [.. ship.ByKind.Select(k => new KindCostResult(k.Kind, Figures.Aeuc(k.Amount)))],
        Figures.Aeuc(ship.Total),
        Figures.Hours(ship.HoursFlown),
        ship.PerHourFlown is { } perHour ? Figures.Aeuc(perHour) : null,
        Figures.Aeuc(ship.AgainstRuns),
        Figures.Aeuc(ship.OutsideRuns));

    /// <summary>
    /// Reads the ledger's file at <paramref name="path"/>; no records when it is missing or can't be read, so that a
    /// query answers empty.
    /// </summary>
    public static Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> FromFile(string path) => async cancellation =>
    {
        try
        {
            return (await LedgerFile.ReadAsync(path, Task.Delay, cancellation)).Records;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    };

    private Task<IReadOnlyList<LedgerRecord>> LoadAsync(CancellationToken cancellation) => load(cancellation);
}
