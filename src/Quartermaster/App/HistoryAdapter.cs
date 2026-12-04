using Quartermaster.Calendar;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the model the ledger derives into the store's <c>history</c> tables (ADR 0026, docs/crew-member.md "The
/// Tables"): the sessions, the closed and open runs, the entries, the legs, the stops' arrivals and the running costs,
/// worked out by the ledger's own code, so that the tables and the console report agree. It holds no logic of the
/// store's or the ledger's: it numbers the rows, gives each its local date and month, names each stop through the store
/// of places (<see cref="StopNames"/>), and each ship by its name beside its class.
/// </summary>
internal static class HistoryAdapter
{
    /// <summary>How a session that ended with no end written is said.</summary>
    public const string CutShort = "cut short";

    /// <summary>The places an entry has, as the <c>entries</c> table says them (docs/ledger.md "The Runs").</summary>
    public const string InRunPlace = "run";
    public const string RunningCostPlace = "running cost";
    public const string ApartPlace = "kept apart";
    public const string UnplacedPlace = "unplaced";
    public const string UnwatchedPlace = "unwatched";

    /// <param name="records">The ledger's records.</param>
    /// <param name="local">The PC's time zone, which the dates and months are in.</param>
    /// <param name="places">The store of places, which names the stops and keys the routes; null for none, and then the raw names.</param>
    public static StoreRows Rows(IReadOnlyList<LedgerRecord> records, TimeZoneInfo local, PlaceIndex? places)
    {
        ArgumentNullException.ThrowIfNull(records);
        var rows = new StoreRows(StoreTables.History);
        var report = LedgerMeasures.Report(records, local);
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
                number, SessionOf(figure.Run, sessions), figure.Run.Activity.Name, ShipName(figure.Ship), figure.Ship, Faction(figure.Run),
                LocalCalendar.DayOf(day), LocalCalendar.MonthOf(day), stop, body,
                figure.Run.Earnings, figure.Run.Costs, figure.RunningCosts, figure.Profit, figure.Hours, figure.Rate);
        }

        var open = new Dictionary<LedgerRun, long>(ReferenceEqualityComparer.Instance);
        foreach (var run in report.OpenRuns)
        {
            var number = open.Count + 1L;
            open.Add(run, number);
            rows.Add(StoreTables.OpenRuns,
                number, SessionOf(run, sessions), run.Activity.Name, Faction(run),
                LocalCalendar.DayOf(LocalCalendar.LocalDate(run.Start, local)), run.Costs);
        }

        Entries(rows, report.Set, closed, open, local);
        Legs(rows, records, local, places);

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

        return rows;
    }

    /// <summary>Each session once, by its start, numbered in order; its hours are those in the universe, from its loading screen's close to its end.</summary>
    private static Dictionary<DateTimeOffset, long> Sessions(StoreRows rows, IReadOnlyList<LedgerSession> sessions, TimeZoneInfo local)
    {
        var numbers = new Dictionary<DateTimeOffset, long>();
        foreach (var session in sessions)
        {
            // A session that is there twice keeps its first (docs/app.md "The Ledger's File").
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

    /// <summary>Every leg, by its departure, worked out on the stops' keys (docs/ledger.md "Routes"), and each arrival as a stop.</summary>
    private static void Legs(StoreRows rows, IReadOnlyList<LedgerRecord> records, TimeZoneInfo local, PlaceIndex? places)
    {
        PlaceIndex? Store() => places;
        var report = LedgerLegs.Report(records, StopNames.KeysThrough(Store), StopNames.StartsThrough(Store));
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
                LocalCalendar.DayOf(departed), LocalCalendar.MonthOf(departed), leg.Hydrogen, leg.Quantum,
                leg.Spoiled?.Words, leg.Version);
            if (leg.Arrival is { } end)
            {
                var arrived = LocalCalendar.LocalDate(end.Time, local);
                rows.Add(StoreTables.Stops,
                    ++arrival, number, to, toBody, ShipName(leg.Ship), leg.Ship, LocalCalendar.DayOf(arrived), LocalCalendar.MonthOf(arrived));
            }
        }
    }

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

    /// <summary>A run's faction: the contract's issuer, or for a contract with none "faction unknown", as the report groups it.</summary>
    private static string? Faction(LedgerRun run) =>
        run.Issuer ?? (run.Activity == RunActivity.Contract ? LedgerMeasures.FactionUnknown : null);

    private static long? SessionOf(LedgerRun run, Dictionary<DateTimeOffset, long> sessions) =>
        run.Session is { } start && sessions.TryGetValue(start, out var number) ? number : null;
}
