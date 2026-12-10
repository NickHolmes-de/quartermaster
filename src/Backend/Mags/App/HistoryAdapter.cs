using Mags.Calendar;
using Mags.GameState;
using Mags.Ledger;
using Mags.Places;
using Mags.Store.Queries;
using Mags.Voice.Llm;

namespace Mags.App;

/// <summary>
/// Maps the model the ledger derives into the store's <c>history</c> tables (ADR 0026, docs/crew-member-store.md "The
/// Tables"): the sessions, the closed and open runs, the entries, the legs, the stops' arrivals, the running costs, the
/// purchases and the losses,
/// worked out by the ledger's own code, so that the tables and the console report agree. It holds no logic of the
/// store's or the ledger's: it numbers the rows, gives each its local date and month, names each stop through the store
/// of places (<see cref="StopNames"/>), and each ship by its name beside its class.
/// </summary>
internal static class HistoryAdapter
{
    /// <summary>How a session that ended with no end written is said.</summary>
    public const string CutShort = "cut short";

    /// <summary>The places an entry has, as the <c>entries</c> table says them (docs/ledger-runs.md "The Runs").</summary>
    public const string InRunPlace = "run";
    public const string RunningCostPlace = "running cost";
    public const string ApartPlace = "kept apart";
    public const string UnplacedPlace = "unplaced";
    public const string UnwatchedPlace = "unwatched";

    /// <param name="records">The ledger's records.</param>
    /// <param name="local">The PC's time zone, which the dates and months are in.</param>
    /// <param name="places">The store of places, which names the stops and keys the routes; null for none, and then the raw names.</param>
    /// <param name="time">The clock an open run's age is told by; the system's by default.</param>
    /// <param name="factions">The universe's files' factions of contracts (docs/ledger-runs.md "A Contract's Faction"); none by default.</param>
    public static StoreRows Rows(IReadOnlyList<LedgerRecord> records, TimeZoneInfo local, PlaceIndex? places, TimeProvider? time = null, ContractFactions? factions = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        var rows = new StoreRows(StoreTables.History);
        var report = LedgerMeasures.Report(records, local, factions);
        var now = (time ?? TimeProvider.System).GetUtcNow();
        var sessions = Sessions(rows, report.Sessions, local);
        var stopAt = LedgerLegs.StopAt(records);
        (string? Name, string? Body) Stop(string? raw) => Named(raw, places);

        // The closed runs, numbered in the report's order, then the open ones in theirs.
        var closed = new Dictionary<LedgerRun, long>(ReferenceEqualityComparer.Instance);
        foreach (var figure in report.Runs)
        {
            var number = closed.Count + 1L;
            closed.Add(figure.Run, number);
            var day = LedgerMeasures.EarnedOn(figure, local);
            var (stop, body) = Stop(stopAt(figure.Run.WorkEnd!.Value));
            rows.Add(StoreTables.Runs,
                number, SessionOf(figure.Run, sessions), figure.Run.Activity.Name, ShipName(figure.Ship), figure.Ship, Faction(figure.Run), figure.Run.Difficulty,
                LocalCalendar.DayOf(day), LocalCalendar.MonthOf(day), stop, body,
                figure.Run.Earnings, figure.Run.Costs, figure.RunningCosts, Outcomes.Positive(figure.Profit), figure.Hours, Outcomes.Positive(figure.Rate),
                (long)figure.Kills, Outcomes.Of(figure.Profit));
        }

        var open = new Dictionary<LedgerRun, long>(ReferenceEqualityComparer.Instance);
        foreach (var run in report.OpenRuns)
        {
            var number = open.Count + 1L;
            open.Add(run, number);
            rows.Add(StoreTables.OpenRuns,
                number, SessionOf(run, sessions), run.Activity.Name, Faction(run), run.Difficulty,
                LocalCalendar.DayOf(LocalCalendar.LocalDate(run.Start, local)), run.Costs, AgeDays(run, now));
        }

        rows.Add(StoreTables.Books,
            (long)report.OpenRuns.Count, report.OpenRuns.Sum(r => r.Costs), report.ApartSpent, report.ApartReceived, (long)report.Unplaced);
        ShipMonths(rows, report);

        Entries(rows, report.Set, closed, open, local);
        var legs = Legs(rows, records, local, places);
        Routes(rows, legs, places);

        var cost = 0L;
        foreach (var figure in report.RunningCostFigures)
        {
            var ship = figure.Ship == LedgerMeasures.NoShip ? null : figure.Ship;
            var date = LocalCalendar.LocalDate(figure.Time, local);
            var (stop, body) = Stop(stopAt(figure.Time));
            rows.Add(StoreTables.RunningCosts,
                ++cost, ShipName(ship), ship, stop, body, figure.Kind.Name, figure.Amount,
                LocalCalendar.DayOf(date), LocalCalendar.MonthOf(date), figure.Runs.Count > 0 ? StoreTables.Yes : StoreTables.No);
        }

        var purchase = 0L;
        foreach (var bought in LedgerPurchases.Derive(records, report.Set.Entries))
        {
            var date = LocalCalendar.LocalDate(bought.Time, local);
            var (stop, body) = Stop(stopAt(bought.Time));
            rows.Add(StoreTables.Purchases,
                ++purchase, LocalCalendar.DayOf(date), LocalCalendar.MonthOf(date), stop, body, bought.Shop, bought.Item,
                (long?)bought.Quantity, bought.Price);
        }

        var loss = 0L;
        foreach (var lost in report.Losses)
        {
            var ship = lost.Ship == LedgerMeasures.NoShip ? null : lost.Ship;
            var date = LocalCalendar.LocalDate(lost.Time, local);
            var (stop, body) = Stop(lost.Stop);
            long? run = lost.RunsAtWork.Select(r => closed.TryGetValue(r, out var n) ? n : (long?)null).FirstOrDefault(n => n is not null);
            rows.Add(StoreTables.Losses,
                ++loss, LocalCalendar.DayOf(date), LocalCalendar.MonthOf(date), stop, body, ShipName(ship), ship,
                LossReason(lost.Reason), run, lost.ClaimFee, (long)lost.Failed.Count, lost.UsualRewardLost,
                lost.Cost, lost.IsWhole ? StoreTables.Yes : StoreTables.No);
        }

        return rows;
    }

    /// <summary>
    /// A loss's reason as the fixed word <c>losses</c> gives (docs/crew-member-query.md "The Views"): <c>combat</c>,
    /// <c>collision</c>, <c>self_destruct</c>, <c>boundary</c>, <c>critical_failure</c>, else <c>other</c>; null where
    /// the line gave none.
    /// </summary>
    internal static string? LossReason(string? reason) => reason switch
    {
        null => null,
        "Combat" => "combat",
        "Collision" => "collision",
        "SelfDestruct" => "self_destruct",
        "BoundaryViolation" => "boundary",
        "ShipItemCritical" => "critical_failure",
        _ => "other",
    };

    /// <summary>Each session once, by its start, numbered in order; its hours are those in the universe, from its loading screen's close to its end.</summary>
    private static Dictionary<DateTimeOffset, long> Sessions(StoreRows rows, IReadOnlyList<LedgerSession> sessions, TimeZoneInfo local)
    {
        var numbers = new Dictionary<DateTimeOffset, long>();
        foreach (var session in sessions)
        {
            // A session that is there twice keeps its first (docs/app-files.md "The Ledger's File").
            var number = numbers.Count + 1L;
            if (!numbers.TryAdd(session.Start, number))
            {
                continue;
            }

            var date = LocalCalendar.LocalDate(session.Start, local);
            var hours = session.InGame is { } inGame && session.End > inGame ? (session.End - inGame).TotalHours : 0.0;
            rows.Add(StoreTables.Sessions,
                number, LocalCalendar.DayOf(date), LocalCalendar.MonthOf(date), hours, session.How ?? CutShort, LedgerLegs.VersionOf(session.Game));
        }

        return numbers;
    }

    /// <summary>
    /// Every entry, in time order, with its place. A run's entry names its run, closed or open, by the run's own
    /// instance in the set the report was worked out from; a run in neither, closed with no end of its work, names none.
    /// </summary>
    private static void Entries(
        StoreRows rows,
        LedgerRunSet set,
        Dictionary<LedgerRun, long> closed,
        Dictionary<LedgerRun, long> open,
        TimeZoneInfo local)
    {
        var entries = new List<(LedgerEntry Entry, string Place, LedgerRun? Run, string? Activity, string? Part, string? Kind, string? Ship)>();
        entries.AddRange(set.Runs.SelectMany(run => run.Entries.Select(e => (e.Entry, InRunPlace, (LedgerRun?)run, (string?)e.Activity.Name, (string?)e.Part.Name, (string?)null, e.Entry.Context?.Ship))));
        entries.AddRange(set.RunningCosts.Select(e => (e.Entry, RunningCostPlace, (LedgerRun?)null, (string?)null, (string?)null, (string?)e.Kind.Name, e.Ship)));
        entries.AddRange(set.Apart.Select(e => (e.Entry, ApartPlace, (LedgerRun?)null, (string?)null, (string?)null, (string?)null, e.Entry.Context?.Ship)));
        entries.AddRange(set.Unplaced.Select(e => (e.Entry, UnplacedPlace, (LedgerRun?)null, (string?)null, (string?)null, (string?)null, e.Entry.Context?.Ship)));
        entries.AddRange(set.Unwatched.Select(e => (e, UnwatchedPlace, (LedgerRun?)null, (string?)null, (string?)null, (string?)null, (string?)null)));

        var number = 0L;
        foreach (var (entry, place, run, activity, part, kind, ship) in entries.OrderBy(e => e.Entry.Time))
        {
            long? inClosed = run is not null && closed.TryGetValue(run, out var c) ? c : null;
            long? inOpen = run is not null && open.TryGetValue(run, out var o) ? o : null;
            var date = LocalCalendar.LocalDate(entry.Time, local);
            rows.Add(StoreTables.Entries,
                ++number, inClosed, inOpen, LocalCalendar.DayOf(date), LocalCalendar.MonthOf(date), entry.Amount,
                place, activity, part, kind, ShipName(ship), ship);
        }
    }

    /// <summary>
    /// Every leg, by its departure, worked out on the stops' keys (docs/ledger-legs.md "Routes"), and each arrival as a stop.
    /// </summary>
    /// <returns>The fuel report the legs were worked out in, with the stops' keys it was keyed by.</returns>
    private static (LegReport Report, Func<string, string> Key) Legs(StoreRows rows, IReadOnlyList<LedgerRecord> records, TimeZoneInfo local, PlaceIndex? places)
    {
        PlaceIndex? Store() => places;
        var key = StopNames.KeysThrough(Store);
        var report = LedgerLegs.Report(records, key, StopNames.StartsThrough(Store));
        var number = 0L;
        var arrival = 0L;
        foreach (var leg in report.Legs)
        {
            number++;
            var departed = LocalCalendar.LocalDate(leg.Departure.Time, local);
            var (from, fromBody) = Named(leg.Departure.Name, places);
            var (to, toBody) = Named(leg.Arrival?.Name, places);
            rows.Add(StoreTables.Legs,
                number, ShipName(leg.Ship), leg.Ship, from, fromBody, to, toBody,
                LocalCalendar.DayOf(departed), LocalCalendar.MonthOf(departed), Used(leg.Hydrogen, leg.Spoiled), Used(leg.Quantum, leg.Spoiled),
                leg.Spoiled?.Words, leg.Version);
            if (leg.Arrival is { } end)
            {
                var arrived = LocalCalendar.LocalDate(end.Time, local);
                rows.Add(StoreTables.Stops,
                    ++arrival, number, to, toBody, ShipName(leg.Ship), leg.Ship, LocalCalendar.DayOf(arrived), LocalCalendar.MonthOf(arrived));
            }
        }

        return (report, key);
    }

    /// <summary>
    /// Each ship's month as the ledger's earnings by ship and running costs give it, for every month with a run or a cost:
    /// the runs, profit and hours of <c>Periods</c>, and the costs and hours flown of <c>CostPeriods</c>, which count
    /// time flown between runs too. A ship with a cost or flown time in a month but no run has no runs and no profit.
    /// </summary>
    private static void ShipMonths(StoreRows rows, MoneyReport report)
    {
        var months = report.Periods.Select(p => p.Period).Concat(report.CostPeriods.Select(p => p.Period))
            .Where(period => period != LedgerMeasures.AllTime)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        foreach (var month in months)
        {
            var earned = report.Periods.FirstOrDefault(p => p.Period == month)?.ByShip.ToDictionary(g => g.Name, StringComparer.Ordinal) ?? [];
            var paid = report.CostPeriods.FirstOrDefault(p => p.Period == month)?.Ships.ToDictionary(s => s.Ship, StringComparer.Ordinal) ?? [];
            foreach (var ship in earned.Keys.Union(paid.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                earned.TryGetValue(ship, out var group);
                paid.TryGetValue(ship, out var costs);
                var profit = group?.Profit ?? 0;
                var outside = costs?.OutsideRuns ?? 0;
                rows.Add(StoreTables.ShipMonths,
                    ShipName(ship) ?? ship, month, (long)(group?.Runs ?? 0), Math.Abs(profit), costs?.Total ?? 0, outside, Math.Abs(profit - outside), costs?.HoursFlown ?? 0.0,
                    group is null ? null : Outcomes.Of(profit), Outcomes.Of(profit - outside));
            }
        }
    }

    /// <summary>
    /// Each route one way, by ship, on the stops' keys: its legs with a hydrogen figure and
    /// the spread of them from four legs, and with it the legs spoiled between its two stops, which are in no figure. A
    /// route with only spoiled legs has none counted.
    /// </summary>
    private static void Routes(StoreRows rows, (LegReport Report, Func<string, string> Key) legs, PlaceIndex? places)
    {
        var (report, key) = legs;
        var spoiled = report.Legs
            .Where(l => l.Spoiled is not null && l.Ship is not null && l.Departure.Name is not null && l.Arrival?.Name is not null)
            .GroupBy(l => (Ship: l.Ship!, From: key(l.Departure.Name!), To: key(l.Arrival!.Name!)))
            .ToDictionary(g => g.Key, g => (Count: g.Count(), From: g.First().Departure.Name!, To: g.First().Arrival!.Name!));
        var counted = new HashSet<(string, string, string)>();
        foreach (var route in report.Routes)
        {
            var hydrogen = route.Kinds.FirstOrDefault(k => k.Kind == FuelKind.Hydrogen);
            var routeKey = (route.Ship, key(route.From), key(route.To));
            counted.Add(routeKey);
            AddRoute(rows, route.Ship, route.From, route.To, hydrogen?.Legs ?? 0, spoiled.TryGetValue(routeKey, out var s) ? s.Count : 0, hydrogen?.Spread, places);
        }

        foreach (var (routeKey, only) in spoiled.Where(s => !counted.Contains(s.Key)))
        {
            AddRoute(rows, routeKey.Ship, only.From, only.To, 0, only.Count, null, places);
        }
    }

    private static void AddRoute(StoreRows rows, string ship, string from, string to, int legs, int spoiled, Spread? spread, PlaceIndex? places) =>
        rows.Add(StoreTables.Routes,
            ShipName(ship), Named(from, places).Name, Named(to, places).Name, (long)legs, (long)spoiled,
            Used(spread?.Median), Used(spread?.LowerQuartile), Used(spread?.UpperQuartile));

    /// <summary>
    /// A leg's fuel used as the LLM is given it, never below 0: a fuel that rose over a leg by the reading's noise was used
    /// at 0 (docs/voice-llm-readings.md "A Reading Whose Sign Matters"). The ledger keeps the sign.
    /// </summary>
    internal static double? Used(double? used) => used is { } u ? Math.Max(u, 0) : null;

    /// <summary>
    /// A leg's fuel used as the LLM is given it: as <see cref="Used(double?)"/>, but null where a spoiled leg's fuel rose,
    /// since a refill on the way, not the reading's noise, is what raised it, and 0% would say the leg took no fuel.
    /// </summary>
    private static double? Used(double? used, LegSpoiler? spoiled) => spoiled is not null && used < 0 ? null : Used(used);

    /// <summary>An open run's age in whole days.</summary>
    private static long AgeDays(LedgerRun run, DateTimeOffset now) => (long)(now - run.Start).TotalDays;

    /// <summary>
    /// A stop's name as it is shown, and the planet or moon it is on or around: the store of places' where it knows the
    /// place, else the raw name with no body (docs/locations.md "Stops Named by the Store").
    /// </summary>
    internal static (string? Name, string? Body) Named(string? raw, PlaceIndex? places)
    {
        if (raw is null)
        {
            return (null, null);
        }

        return places is not null && StopNames.PlaceOf(raw, places) is { } place
            ? (place.Name, places.BodyOf(place)?.Name)
            : (raw, null);
    }

    /// <summary>A ship's name as it is said, from its class; null for none.</summary>
    internal static string? ShipName(string? shipClass) => GameName.OfShip(shipClass)?.Text;

    /// <summary>A run's faction: the universe's store's name, else the issuer, else the giver (docs/ledger-runs.md "A Contract's Faction"), or for a contract with none "faction unknown", as the report groups it.</summary>
    private static string? Faction(LedgerRun run) =>
        run.Faction ?? (run.Activity == RunActivity.Contract ? LedgerMeasures.FactionUnknown : null);

    private static long? SessionOf(LedgerRun run, Dictionary<DateTimeOffset, long> sessions) =>
        run.Session is { } start && sessions.TryGetValue(start, out var number) ? number : null;
}
