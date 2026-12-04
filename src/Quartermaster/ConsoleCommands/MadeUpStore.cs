using Quartermaster.App;
using Quartermaster.Calendar;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Store.Queries;
using Quartermaster.Voice.Llm;

namespace Quartermaster.ConsoleCommands;

/// <summary>
/// A made-up crew member's store for <c>measure-llm</c>: the app's own tables (<see cref="CrewStore"/>), filled with
/// invented runs, legs, stops and running costs, the player at Everus Harbor in the Cutlass, and the made-up ledger's
/// places written by the app's own <see cref="PlacesAdapter"/>, so that the place tools and the views know the same
/// places; read through the app's own views (<see cref="QueryViews"/>) and places' functions
/// (<see cref="PlaceFunctions"/>) on the guarded connection. No player's data
/// reaches the API while <c>query</c> is measured. Its figures are its own, not the made-up ledger's fixed results: a
/// line whose answer must hold a figure is one only <c>query</c> answers. Its dates are set from the clock: this month's
/// work on its first day and today, last month's on its 15th.
/// </summary>
internal sealed class MadeUpStore : IDisposable
{
    private readonly CrewStore _store;
    private readonly PlaceFunctions? _functions;

    public MadeUpStore(TimeProvider? time = null, Action<StoreQueryRun>? ran = null)
    {
        var clock = time ?? TimeProvider.System;
        var today = LocalCalendar.LocalDate(clock.GetUtcNow(), clock.LocalTimeZone);
        _store = CrewStore.Open();
        try
        {
            var history = History(today);
            _store.Write(history);
            _store.Write(Now(history));
            var places = new PlaceIndex(MadeUpLedger.MadeUpPlaces());
            _store.Write(PlacesAdapter.Rows(places));
            _functions = PlaceFunctions.On(_store.Databases, () => places);
            Connection = QueryViews.Open(_store.Databases, _functions.All);
        }
        catch
        {
            Dispose();
            throw;
        }

        Tool = new StoreQueryTool(Connection, ran);
    }

    /// <summary>The guarded connection the queries run on.</summary>
    public QueryConnection Connection { get; } = null!;

    /// <summary>The <c>query</c> tool over it.</summary>
    public StoreQueryTool Tool { get; }

    public void Dispose()
    {
        Connection?.Dispose();
        _functions?.Dispose();
        _store.Dispose();
    }

    private const string Cutlass = "Cutlass Black";
    private const string CutlassClass = "DRAK_Cutlass_Black";
    private const string Prospector = "Prospector";
    private const string ProspectorClass = "MISC_Prospector";
    private const string Security = "Crusader Security";
    private const string Covalex = "Covalex Shipping";
    private const string Everus = "Everus Harbor";
    private const string Lorville = "Lorville";
    private const string Millers = "Miller's Rest";
    private const string GreenGlade = "Green Glade Station";
    private const string Version = "4.10.0";

    /// <summary>The body each made-up stop is on or around, as the made-up places have it; none for a station in open space.</summary>
    private static string? BodyOf(string stop) => stop switch
    {
        Lorville or Everus => "Hurston",
        Millers => "Arial",
        "Orison" => "Crusader",
        _ => null,
    };

    private static string ClassOf(string ship) => ship == Cutlass ? CutlassClass : ProspectorClass;

    private static StoreRows History(DateOnly today)
    {
        var day = LocalCalendar.DayOf(today);
        var first = LocalCalendar.DayOf(new DateOnly(today.Year, today.Month, 1));
        var lastMonth = today.AddMonths(-1);
        var fifteenth = LocalCalendar.DayOf(new DateOnly(lastMonth.Year, lastMonth.Month, 15));
        var rows = new StoreRows(StoreTables.History);

        (string Activity, string Ship, string? Faction, string Day, string Stop, long Profit, double Hours, long RunningCosts)[] runs =
        [
            ("contract", Cutlass, Security, fifteenth, Lorville, 22_000, 1.0, 1_500),
            ("trade", Cutlass, null, fifteenth, "Orison", 8_450, 0.8, 700),
            ("mining", Prospector, null, fifteenth, Everus, 14_000, 1.0, 0),
            ("contract", Cutlass, Security, first, Lorville, 30_000, 1.2, 1_200),
            ("contract", Cutlass, Security, first, Lorville, 26_000, 1.0, 0),
            ("contract", Cutlass, Covalex, first, Millers, 18_000, 1.0, 950),
            ("mining", Prospector, null, first, Everus, 16_000, 1.0, 0),
            ("mining", Prospector, null, day, Everus, 25_000, 1.5, 800),
            ("contract", Cutlass, Security, day, Lorville, 12_400, 0.6, 2_000),
        ];
        for (var i = 0; i < runs.Length; i++)
        {
            var run = runs[i];
            rows.Add(StoreTables.Runs,
                i + 1L, 1L, run.Activity, run.Ship, ClassOf(run.Ship), run.Faction, run.Day, Month(run.Day), run.Stop, BodyOf(run.Stop),
                run.Profit + run.RunningCosts, 0L, run.RunningCosts, run.Profit, run.Hours, (long)Math.Round(run.Profit / run.Hours));
        }

        rows.Add(StoreTables.OpenRuns, 10L, 1L, "contract", Security, day, 2_300L, 0L);
        rows.Add(StoreTables.Books, 1L, 2_300L, 45_000L, 0L, 3L);

        (string From, string To, string Day, double? Hydrogen)[] legs =
        [
            (Everus, Lorville, fifteenth, 0.10),
            (Lorville, Everus, fifteenth, 0.09),
            (Everus, Lorville, fifteenth, 0.14),
            (Lorville, Everus, fifteenth, 0.13),
            (Everus, GreenGlade, fifteenth, 0.05),
            (GreenGlade, Everus, fifteenth, 0.05),
            (Everus, Lorville, first, 0.12),
            (Lorville, Everus, first, 0.11),
            (Everus, Lorville, first, 0.11),
            (Lorville, Millers, first, 0.04),
            (Millers, Everus, first, 0.06),
            (Everus, Lorville, day, 0.12),
            (Lorville, Millers, day, null),
            (Millers, Everus, day, 0.11),
        ];
        for (var i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            var number = i + 1L;
            rows.Add(StoreTables.Legs,
                number, Cutlass, CutlassClass, leg.From, BodyOf(leg.From), leg.To, BodyOf(leg.To), leg.Day, Month(leg.Day),
                leg.Hydrogen, null, leg.Hydrogen is null ? "refilled on the way" : null, Version);
            rows.Add(StoreTables.Stops, number, number, leg.To, BodyOf(leg.To), Cutlass, CutlassClass, leg.Day, Month(leg.Day));
        }

        (string Ship, string Stop, string Kind, long Amount, string Day, bool AgainstRun)[] costs =
        [
            (Cutlass, Lorville, "fuel", 1_200, first, true),
            (Cutlass, Lorville, "repair", 4_200, first, false),
            (Prospector, Everus, "fuel", 800, day, true),
            (Cutlass, Lorville, "repair", 2_000, day, true),
            (Cutlass, Millers, "ammunition", 950, first, true),
            (Cutlass, Everus, "fuel", 600, day, false),
            (Cutlass, Lorville, "ammunition", 1_500, fifteenth, true),
            (Cutlass, Everus, "repair", 3_050, fifteenth, false),
            (Cutlass, "Orison", "fuel", 700, fifteenth, true),
        ];
        for (var i = 0; i < costs.Length; i++)
        {
            var cost = costs[i];
            rows.Add(StoreTables.RunningCosts,
                i + 1L, cost.Ship, ClassOf(cost.Ship), cost.Stop, BodyOf(cost.Stop), cost.Kind, cost.Amount, cost.Day, Month(cost.Day),
                cost.AgainstRun ? StoreTables.Yes : StoreTables.No);
        }

        ShipMonths(rows, runs.Select(r => (r.Ship, Month(r.Day), r.Profit, r.Hours)).ToList());
        Routes(rows, legs.Select(l => (l.From, l.To, l.Hydrogen)).ToList());
        return rows;
    }

    /// <summary>
    /// Each ship's month, worked out as the ledger does from the made-up runs and running costs; the hours flown are
    /// invented, a fifth more than the runs' hours, for the time flown between runs.
    /// </summary>
    private static void ShipMonths(StoreRows rows, List<(string Ship, string Month, long Profit, double Hours)> runs)
    {
        var costs = rows.Of(StoreTables.RunningCosts);
        var months = runs.Select(r => (r.Ship, r.Month)).Union(costs.Select(c => ((string)c[1]!, (string)c[8]!))).Order();
        foreach (var (ship, month) in months)
        {
            var mine = runs.Where(r => r.Ship == ship && r.Month == month).ToList();
            var paid = costs.Where(c => (string)c[1]! == ship && (string)c[8]! == month).ToList();
            var outside = paid.Where(c => (string)c[9]! == StoreTables.No).Sum(c => (long)c[6]!);
            var profit = mine.Sum(r => r.Profit);
            rows.Add(StoreTables.ShipMonths,
                ship, month, (long)mine.Count, profit, paid.Sum(c => (long)c[6]!), outside, profit - outside, Math.Round(mine.Sum(r => r.Hours) * 1.2, 1));
        }
    }

    /// <summary>Each route one way in the Cutlass: its legs with a figure, those spoiled, and the spread from four legs, interpolated as the ledger's are.</summary>
    private static void Routes(StoreRows rows, List<(string From, string To, double? Hydrogen)> legs)
    {
        foreach (var route in legs.GroupBy(l => (l.From, l.To)).OrderBy(g => g.Key))
        {
            var used = route.Where(l => l.Hydrogen is not null).Select(l => l.Hydrogen!.Value).Order().ToList();
            double? Quantile(double q)
            {
                var position = q * (used.Count - 1);
                var below = (int)Math.Floor(position);
                var above = Math.Min(below + 1, used.Count - 1);
                return used[below] + ((used[above] - used[below]) * (position - below));
            }

            var spread = used.Count >= 4;
            rows.Add(StoreTables.Routes,
                Cutlass, route.Key.From, route.Key.To, (long)used.Count, (long)(route.Count() - used.Count),
                spread ? Quantile(0.5) : null, spread ? Quantile(0.25) : null, spread ? Quantile(0.75) : null);
        }
    }

    /// <summary>
    /// The player at Everus Harbor, seated as the pilot of the Cutlass with 40% hydrogen, its target Lorville, and the
    /// fuel for that trip from the made-up legs between the two: their median and most, from three legs.
    /// </summary>
    private static StoreRows Now(StoreRows history)
    {
        const double inTank = 0.40;
        var rows = new StoreRows(StoreTables.Now);
        rows.Add(StoreTables.State, Everus, "Hurston", "Stanton", Cutlass, CutlassClass, StoreTables.Yes, inTank, null, Lorville, StoreTables.No, null);

        // The Cutlass's legs from Everus to Lorville that have a hydrogen figure and are not spoiled; five, so the median is the middle one.
        var used = history.Of(StoreTables.Legs)
            .Where(l => (string)l[1]! == Cutlass && (string)l[3]! == Everus && (string)l[5]! == Lorville && l[9] is double && l[11] is null)
            .Select(l => (double)l[9]!)
            .Order()
            .ToList();
        var usual = used.Count >= 3 ? used[used.Count / 2] : (double?)null;
        var most = used[^1];
        rows.Add(StoreTables.TripFuel,
            Cutlass, Everus, Lorville, usual is null ? "fewer than three legs" : null,
            (long)used.Count, usual, most, inTank, inTank - usual, inTank - most,
            null, null, null, null, null, null);

        // The invented player and ship, as the app writes them: the food is given the low band the made-up ledger's tool gives it,
        // since no threshold is set before #356.
        var readings = new NowReadings(MadeUpLedger.Player, MadeUpLedger.Ship, new HydrogenNow(CutlassClass, Pilot: true, Landed: false, InTank: inTank, MinutesLeft: 23.4));
        var written = NowAdapter.Rows(new TripNow(null, false, null, null, null, null), places: null, records: null, readings);
        foreach (var table in new[] { StoreTables.Player, StoreTables.Ship, StoreTables.Warnings })
        {
            foreach (var row in written.Of(table))
            {
                if (table == StoreTables.Player)
                {
                    row[StoreTables.Player.Columns.Select(c => c.Name).ToList().IndexOf("food_band")] = "low";
                }

                rows.Add(table, row);
            }
        }

        return rows;
    }

    private static string Month(string day) => day[..7];
}
