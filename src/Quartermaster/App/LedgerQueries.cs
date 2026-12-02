using Quartermaster.Calendar;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// The ledger's queries as the LLM's tools (docs/voice.md "The Ledger's Queries as Tools"): each reads the ledger's
/// file, works out the console report's figures with <see cref="LedgerMeasures"/>, and returns only the allow-list's
/// records (DATA-13), with every figure rounded as it is to be spoken (<see cref="Figures"/>), every name from the game
/// cleaned and cut as a <see cref="GameName"/>, a ship's class as its name, and every row, the largest first, which
/// the allow-list caps and counts (<see cref="LlmAllowList.Bounded{T}"/>).
/// </summary>
/// <param name="load">Reads the ledger's records, at each query: <see cref="FromFile"/>.</param>
/// <param name="local">The PC's time zone, which the periods and dates are in.</param>
/// <param name="stopName">
/// A stop's name as it is sent: the store of places' name for it (<see cref="StopNames"/>); null sends it as the ledger
/// keeps it. The legs are worked out on the stops' keys, and only the result is named.
/// </param>
/// <param name="places">
/// The store of places now, which <c>last_visit</c> finds a place in, and through which the routes are worked out on the
/// stops' keys (<see cref="StopNames.KeyOf"/>); null, or one giving none, for no store, and then on the raw names.
/// </param>
internal sealed class LedgerQueries(
    Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
    TimeZoneInfo local,
    TimeProvider time,
    Func<TripNow> trip,
    Func<string, string>? stopName = null,
    Func<PlaceIndex?>? places = null) : ILedgerQueries
{
    public const string NeverVisitedNote = "never visited";

    private readonly Func<string, string> _stopName = stopName ?? (stop => stop);
    private readonly Func<PlaceIndex?> _places = places ?? (() => null);
    private readonly Func<string, string> _stopKey = StopNames.KeysThrough(places ?? (() => null));
    private readonly Func<string, string?, bool> _startNamesStop = StopNames.StartsThrough(places ?? (() => null));

    public const string NoRunNote = "no run in this period";
    public const string NoCostNote = "no running cost in this period";
    public const string NoShipNote = "no ship seated";
    public const string NoLegNote = "no leg between named stops";
    public const string NoStopNote = "the stop the ship is at has no name";
    public const string NoTargetNote = "no quantum target set";
    public const string FewLegsNote = "fewer than three legs";
    public const string NoRouteLegNote = "no leg of this route in this ship";

    public async Task<EarningsResult> EarningsAsync(LedgerPeriod period, EarningsBy by, CancellationToken cancellation)
    {
        var records = await LoadAsync(cancellation);
        var report = LedgerMeasures.Report(records, local);
        var month = Span(period);
        var grouping = by switch
        {
            EarningsBy.Activity => "activity",
            EarningsBy.Ship => "ship",
            EarningsBy.Faction => "faction",
            _ => by.ToString().ToLowerInvariant(),
        };
        if (LedgerMeasures.Over(report, local, month) is not { } figures)
        {
            return new EarningsResult(Label(period, month), grouping, [], null, "0", "0", "0.0", null, NoRunNote, "0");
        }

        var groups = (by switch
        {
            EarningsBy.Activity => figures.ByActivity,
            EarningsBy.Ship => figures.ByShip,
            EarningsBy.Faction => figures.ByFaction,

            // Only a value cast from a number no member has reaches here (CS8524).
            _ => throw new ArgumentOutOfRangeException(nameof(by), by, "Not a grouping of the runs"),
        }).OrderByDescending(g => g.Profit).ToList();
        var profit = figures.ByActivity.Sum(g => g.Profit);
        var hours = figures.ByActivity.Sum(g => g.Hours);

        // By ship, each group carries what the ship paid outside runs in the period, and its profit after it.
        var outside = by == EarningsBy.Ship
            ? LedgerRunningCosts.Over(records, report, local, month).Ships.ToDictionary(s => s.Ship, s => s.OutsideRuns, StringComparer.Ordinal)
            : null;
        return new EarningsResult(
            Label(period, month),
            grouping,
            [.. groups.Select(g => Group(g, by, outside))],
            null,
            Figures.Count(figures.ByActivity.Sum(g => g.Runs)),
            Figures.Aeuc(profit),
            Figures.Hours(hours),
            hours > 0 ? Figures.Aeuc(profit / hours) : null,
            groups.Count == 0 ? NoRunNote : null,
            Figures.Count(groups.Count));
    }

    public async Task<RecentRunsResult> RecentRunsAsync(int count, string? activity, CancellationToken cancellation)
    {
        var report = LedgerMeasures.Report(await LoadAsync(cancellation), local);
        var runs = report.Runs
            .Where(r => activity is null || r.Run.Activity.Name == activity)
            .OrderByDescending(r => r.Run.WorkEnd)
            .Take(count)
            .Select(r => Run(r, local))
            .ToList();
        return new RecentRunsResult(runs, runs.Count == 0 ? "no closed run" : null, Figures.Count(runs.Count));
    }

    public async Task<RunningCostsResult> RunningCostsAsync(LedgerPeriod period, CancellationToken cancellation)
    {
        var records = await LoadAsync(cancellation);
        var report = LedgerMeasures.Report(records, local);
        var month = Span(period);
        var ships = LedgerRunningCosts.Over(records, report, local, month).Ships.OrderByDescending(s => s.Total).ToList();
        return new RunningCostsResult(
            Label(period, month),
            [.. ships.Select(Ship)],
            null,
            ships.Count == 0 ? NoCostNote : null,
            Figures.Count(ships.Count),
            ships.Count == 0 ? null : Totals(ships));
    }

    /// <summary>The running costs of every ship together: by kind, in the order the ships give the kinds, and in all.</summary>
    private static CostTotalsResult Totals(List<ShipCosts> ships) => new(
        [.. ships.SelectMany(s => s.ByKind).GroupBy(k => k.Kind).Select(g => new KindCostResult(g.Key.Name, Figures.Aeuc(g.Sum(k => k.Amount))))],
        Figures.Aeuc(ships.Sum(s => s.Total)),
        Figures.Aeuc(ships.Sum(s => s.AgainstRuns)),
        Figures.Aeuc(ships.Sum(s => s.OutsideRuns)));

    public async Task<LedgerStatusResult> StatusAsync(CancellationToken cancellation)
    {
        var report = LedgerMeasures.Report(await LoadAsync(cancellation), local);
        var now = time.GetUtcNow();
        var open = report.OpenRuns.OrderByDescending(r => r.Costs).ToList();
        return new LedgerStatusResult(
            [.. open.Select(r => new OpenRunResult(r.Activity.Name, Figures.Aeuc(r.Costs), Figures.Count((long)(now - r.Start).TotalDays)))],
            null,
            Figures.Aeuc(report.ApartSpent),
            Figures.Aeuc(report.ApartReceived),
            Figures.Count(report.Unplaced),
            Figures.Count(open.Count));
    }

    public async Task<FuelRoutesResult> FuelRoutesAsync(bool currentShip, string? fromName, string? toName, CancellationToken cancellation)
    {
        string? ship = null;
        if (currentShip)
        {
            ship = trip().Ship;
            if (ship is null)
            {
                return new FuelRoutesResult(null, [], null, [], NoShipNote);
            }
        }

        var fromPlace = fromName is null ? null : Narrow(fromName);
        var toPlace = toName is null ? null : Narrow(toName);
        FoundPlaceResult? Found(Narrowed? narrowed) => narrowed?.Place is { } place ? new FoundPlaceResult(place, narrowed.System) : null;
        if ((fromPlace?.Note ?? toPlace?.Note) is { } note)
        {
            return new FuelRoutesResult(null, [], null, [], note, null, Found(fromPlace), Found(toPlace));
        }

        var (fromNames, toNames) = (fromPlace?.Names, toPlace?.Names);
        var report = LedgerLegs.Report(await LoadAsync(cancellation), _stopKey, _startNamesStop);
        var routes = report.Routes.Where(r => (ship is null || r.Ship == ship) && LedgerLegs.Between(r.From, r.To, fromNames, toNames)).ToList();
        var spoiled = report.Legs
            .Where(l => l.Spoiled is not null && (ship is null || l.Ship == ship) && LedgerLegs.Between(l.Departure.Name, l.Arrival?.Name, fromNames, toNames))
            .GroupBy(l => l.Spoiled!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new SpoiledResult(g.Key.Words, Figures.Count(g.Count())))
            .ToList();
        return new FuelRoutesResult(
            ship is null ? null : GameName.OfShip(ship),
            [.. routes.Select(r => Route(r, _stopName))],
            null,
            spoiled,
            routes.Count == 0 ? NoLegNote : null,
            Figures.Count(routes.Count),
            Found(fromPlace),
            Found(toPlace));
    }

    /// <summary>
    /// A place named to narrow a query by (docs/voice.md "The Ledger's Queries as Tools"): found in the store of places alone, as
    /// <see cref="LastVisitAsync"/> finds it, the best match taken, with the entity names and the names of it and of every
    /// place under it, so that a stop a route's start named is among them, compared with case ignored as <see cref="LedgerLegs.Visits"/> compares them. The ledger is searched only for
    /// those names, never for the text given. Or the note "no place data" or "no such place".
    /// </summary>
    private sealed record Narrowed(GameName? Place, GameName? System, HashSet<string>? Names, string? Note);

    private Narrowed Narrow(string name)
    {
        if (_places() is not { } store)
        {
            return new Narrowed(null, null, null, PlaceQueries.NoPlaceDataNote);
        }

        if (store.Find(name) is not [var found, ..])
        {
            return new Narrowed(null, null, null, PlaceQueries.NoSuchPlaceNote);
        }

        return new Narrowed(
            GameName.Of(found.Name),
            store.SystemOf(found) is { } system ? GameName.Of(system.Name) : null,
            new HashSet<string>(store.Within(found).SelectMany(p => p.EntityNames.Append(p.Name)), StringComparer.OrdinalIgnoreCase),
            null);
    }

    public async Task<UsualFuelResult> UsualFuelAsync(CancellationToken cancellation)
    {
        var now = trip();
        if (now.Ship is not { } ship)
        {
            return new UsualFuelResult(null, null, null, [], NoShipNote);
        }

        // A stop no jump named is the route's start, keyed the same way (docs/ledger.md "A Stop's Name").
        var name = GameName.OfShip(ship);
        var stop = now.Stop ?? now.Start;
        var from = stop is not null ? GameName.Of(_stopName(stop)) : null;
        var to = now.Target is { } target ? GameName.Of(_stopName(target)) : null;
        if (now.Target is null)
        {
            return new UsualFuelResult(name, from, null, [], NoTargetNote);
        }

        if (stop is null)
        {
            return new UsualFuelResult(name, null, to, [], NoStopNote);
        }

        var usual = LedgerLegs.Usual(await LoadAsync(cancellation), ship, stop, now.Target, now.Hydrogen, now.Quantum, _stopKey, _startNamesStop) ?? [];
        var kinds = usual.Select(u => Kind(u, u.Kind == FuelKind.Hydrogen ? now.Hydrogen : now.Quantum)).ToList();
        var note = usual.Count == 0 ? NoRouteLegNote : usual.All(u => u.Median is null) ? FewLegsNote : null;
        return new UsualFuelResult(name, from, to, kinds, note);
    }

    public async Task<LastVisitResult> LastVisitAsync(string place, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (_places() is not { } store)
        {
            return new LastVisitResult(null, null, null, null, null, null, PlaceQueries.NoPlaceDataNote);
        }

        if (store.Find(place) is not [var found, ..])
        {
            return new LastVisitResult(null, null, null, null, null, null, PlaceQueries.NoSuchPlaceNote);
        }

        // The ledger is searched only for the store's entity names, of the place and of every place under it.
        var name = GameName.Of(found.Name);
        var system = store.SystemOf(found) is { } inSystem ? GameName.Of(inSystem.Name) : null;
        var visits = LedgerLegs.Visits(await LoadAsync(cancellation), store.Within(found).SelectMany(p => p.EntityNames));
        if (visits is null)
        {
            return new LastVisitResult(name, system, null, null, null, Figures.Count(0), NeverVisitedNote);
        }

        var date = LocalCalendar.LocalDate(visits.Last, local);
        var today = Today();
        return new LastVisitResult(
            name,
            system,
            LocalCalendar.DayOf(date),
            Figures.Count(today.DayNumber - date.DayNumber),
            visits.Ship is { } ship ? GameName.OfShip(ship) : null,
            Figures.Count(visits.Visits),
            null);
    }

    public async Task<EarningsByPlaceResult> EarningsByPlaceAsync(LedgerPeriod period, bool byBody, string? place, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(period);
        var month = Span(period);
        var narrowed = place is null ? null : Narrow(place);
        if (narrowed?.Note is { } note)
        {
            return new EarningsByPlaceResult(Label(period, month), byBody ? "body" : "stop", [], null, note);
        }

        var records = await LoadAsync(cancellation);
        var stops = LedgerMeasures.ByStop(records, LedgerMeasures.Report(records, local), local, month, _stopKey, narrowed?.Names);

        // By body, the groups by stop are summed through the store, each stop to the planet or moon it is on or around;
        // a stop the store doesn't know, or one around no planet or moon, stays a group of its own.
        List<(string? Stop, string? Body, int Runs, long Profit, double Hours)> places;
        if (byBody)
        {
            var store = _places();
            places = [.. stops
                .Select(s => (Stop: s, Body: s.Stop is { } raw && store?.ForEntity(raw) is { } place ? store.BodyOf(place) : null))
                .GroupBy(s => s.Body is { } body ? "body:" + body.Key : "stop:" + (s.Stop.Stop is { } raw ? _stopKey(raw) : null))
                .Select(g => (
                    g.First().Body is null ? g.First().Stop.Stop ?? (string?)NoStop : null,
                    g.First().Body?.Name,
                    g.Sum(s => s.Stop.Figures.Runs),
                    g.Sum(s => s.Stop.Figures.Profit),
                    g.Sum(s => s.Stop.Figures.Hours)))];
        }
        else
        {
            places = [.. stops.Select(s => (s.Stop ?? (string?)NoStop, (string?)null, s.Figures.Runs, s.Figures.Profit, s.Figures.Hours))];
        }

        var ordered = places.OrderByDescending(p => p.Profit).ToList();
        return new EarningsByPlaceResult(
            Label(period, month),
            byBody ? "body" : "stop",
            [.. ordered.Select(p => new PlaceEarningsResult(
                p.Stop is null ? null : GameName.Of(p.Stop == NoStop ? NoStop : _stopName(p.Stop)),
                p.Body is null ? null : GameName.Of(p.Body),
                Figures.Count(p.Runs),
                Figures.Aeuc(p.Profit),
                Figures.Hours(p.Hours),
                p.Hours > 0 ? Figures.Aeuc(p.Profit / p.Hours) : null))],
            null,
            ordered.Count == 0 ? NoRunNote : null,
            Figures.Count(ordered.Count),
            narrowed?.Place,
            narrowed?.System);
    }

    public const string NoDayLegNote = "no leg flown on this day";

    public async Task<DayRouteResult> DayRouteAsync(bool yesterday, CancellationToken cancellation)
    {
        var today = Today();
        var legs = LedgerLegs.Day(LedgerLegs.Report(await LoadAsync(cancellation), startNamesStop: _startNamesStop), yesterday ? today.AddDays(-1) : today, local);
        GameName? Stop(string? raw) => raw is null ? null : GameName.Of(_stopName(raw));
        return new DayRouteResult(
            yesterday ? "yesterday" : "today",
            [.. legs.Select(leg => new DayLegResult(
                leg.Ship is { } ship ? GameName.OfShip(ship) : null,
                Stop(leg.Departure.Name),
                Stop(leg.Arrival?.Name),
                leg.Spoiled is null && leg.Hydrogen is { } used ? Figures.Share(used) : null,
                leg.Spoiled is { } reason ? reason.Words : null))],
            null,
            legs.Count == 0 ? NoDayLegNote : null,
            Figures.Count(legs.Count));
    }

    public const string OwnPaymentsNote = "your own past payments, not today's prices";
    public const string NoKindYetNote = "some costs have no kind yet";
    public const string NoStop = "no stop";

    public async Task<CostsByStopResult> CostsByStopAsync(LedgerPeriod period, string kind, string? place, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(kind);
        var month = Span(period);
        var narrowed = place is null ? null : Narrow(place);
        if (narrowed?.Note is { } note)
        {
            return new CostsByStopResult(Label(period, month), kind, [], null, null, [OwnPaymentsNote, note]);
        }

        var records = await LoadAsync(cancellation);
        var costs = LedgerMeasures.Report(records, local).RunningCostFigures;
        var ledgerKind = kind == "any" ? null : RunningCostKind.FromName(kind);
        var stops = LedgerRunningCosts.ByStop(records, costs, local, month, ledgerKind, _stopKey, narrowed?.Names);

        // With a kind asked for, the payments of unknown kind at the same stops are counted, since on 4.10 a running cost
        // has no kind until the player labels it.
        int? unknown = null;
        if (ledgerKind is not null)
        {
            var keys = stops.Select(s => s.Stop is { } stop ? _stopKey(stop) : null).ToHashSet();
            unknown = LedgerRunningCosts.ByStop(records, costs, local, month, RunningCostKind.Unknown, _stopKey, narrowed?.Names)
                .Where(s => keys.Contains(s.Stop is { } stop ? _stopKey(stop) : null))
                .Sum(s => s.Payments);
        }

        List<string> notes = [OwnPaymentsNote];
        if (unknown > 0)
        {
            notes.Add(NoKindYetNote);
        }

        if (stops.Count == 0)
        {
            notes.Add(NoCostNote);
        }

        return new CostsByStopResult(
            Label(period, month),
            kind,
            [.. stops.Select(s => new StopCostResult(
                GameName.Of(s.Stop is { } stop ? _stopName(stop) : NoStop),
                kind,
                Figures.Count(s.Payments),
                Figures.Aeuc(s.Total),
                Figures.Aeuc(s.Median),
                LocalCalendar.DayOf(LocalCalendar.LocalDate(s.Last, local))))],
            null,
            unknown > 0 ? Figures.Count(unknown.Value) : null,
            notes,
            Figures.Count(stops.Count),
            stops.Count == 0 ? null : Figures.Count(stops.Sum(s => s.Payments)),
            stops.Count == 0 ? null : Figures.Aeuc(stops.Sum(s => s.Total)),
            narrowed?.Place,
            narrowed?.System);
    }

    /// <summary>A spoiled leg's reason, as the tool gives it: from a fixed set in the code.</summary>

    private static RouteResult Route(RouteFigure route, Func<string, string> stopName) => new(
        GameName.OfShip(route.Ship),
        GameName.Of(stopName(route.From)),
        GameName.Of(stopName(route.To)),
        Figures.Count(route.Legs),
        [.. route.Kinds.Select(k => new RouteKindResult(
            k.Kind.Name,
            Figures.Count(k.Legs),
            k.Spread is { } spread ? new SpreadResult(Figures.Share(spread.Median), Figures.Share(spread.LowerQuartile), Figures.Share(spread.UpperQuartile)) : null,
            k.Spread is null ? [.. k.Used.Select(Figures.Share)] : null))],
        route.Versions.Count > 0 ? route.Versions : null);

    private static UsualKindResult Kind(UsualFuel usual, double? inTank) => new(
        usual.Kind.Name,
        Figures.Count(usual.Used.Count),
        usual.Median is { } median ? Figures.Share(median) : null,
        Figures.Share(usual.Most),
        usual.Median is null ? [.. usual.Used.Select(Figures.Share)] : null,
        inTank is { } tank ? Figures.Share(tank) : null,
        usual.LeftAfterMedian is { } afterMedian ? Figures.Share(afterMedian) : null,
        usual.LeftAfterMost is { } afterMost ? Figures.Share(afterMost) : null);

    /// <summary>
    /// The span a period stands for, as the ledger's measures name it: <c>all</c>, a month as <c>yyyy-MM</c>, or a day
    /// as <c>yyyy-MM-dd</c>, in the PC's local time.
    /// </summary>
    internal string Span(LedgerPeriod period)
    {
        var today = Today();
        return period.Value switch
        {
            LedgerPeriod.All => LedgerMeasures.AllTime,
            LedgerPeriod.Today => LocalCalendar.DayOf(today),
            LedgerPeriod.Yesterday => LocalCalendar.DayOf(today.AddDays(-1)),
            LedgerPeriod.ThisMonth => LocalCalendar.MonthOf(today),
            LedgerPeriod.LastMonth => LocalCalendar.MonthOf(today.AddMonths(-1)),
            var month => month,
        };
    }

    /// <summary>Today, in the PC's local time.</summary>
    private DateOnly Today() => LocalCalendar.LocalDate(time.GetUtcNow(), local);

    private static string Label(LedgerPeriod period, string month) =>
        period.Value == month ? month : $"{period.Value} ({month})";

    /// <param name="outside">By ship, each ship's running costs outside runs in the period; null by activity or faction.</param>
    private static EarningsGroup Group(GroupFigure group, EarningsBy by, Dictionary<string, long>? outside)
    {
        var name = group.Name;
        var costs = outside is null ? (long?)null : outside.GetValueOrDefault(name);
        return new EarningsGroup(
            by == EarningsBy.Activity ? name : null,
            by == EarningsBy.Ship ? (name == LedgerMeasures.NoShip ? GameName.Of(name) : GameName.OfShip(name)) : null,
            by == EarningsBy.Faction ? GameName.Of(name) : null,
            Figures.Count(group.Runs),
            Figures.Aeuc(group.Profit),
            Figures.Hours(group.Hours),
            group.Rate is { } rate ? Figures.Aeuc(rate) : null,
            group.Spread is { } spread ? new SpreadResult(Figures.Aeuc(spread.Median), Figures.Aeuc(spread.LowerQuartile), Figures.Aeuc(spread.UpperQuartile)) : null,
            group.Spread is null ? [.. group.RunRates.Select(r => Figures.Aeuc(r))] : null,
            costs is { } paid ? Figures.Aeuc(paid) : null,
            costs is { } after ? Figures.Aeuc(group.Profit - after) : null);
    }

    /// <summary>A closed run as <c>recent_runs</c> and a run's debrief give it, its date in <paramref name="local"/> time.</summary>
    internal static RunResult Run(RunFigure figure, TimeZoneInfo local) => new(
        figure.Run.Activity.Name,
        figure.Ship is { } ship ? GameName.OfShip(ship) : null,
        figure.Run.Issuer is { } issuer ? GameName.Of(issuer) : null,
        LocalCalendar.DayOf(LocalCalendar.LocalDate(figure.Run.WorkEnd!.Value, local)),
        Figures.Aeuc(figure.Profit),
        Figures.Hours(figure.Hours),
        figure.Rate is { } rate ? Figures.Aeuc(rate) : null,
        Figures.Aeuc(figure.RunningCosts));

    private static ShipCostResult Ship(ShipCosts ship) => new(
        GameName.OfShip(ship.Ship),
        [.. ship.ByKind.Select(k => new KindCostResult(k.Kind.Name, Figures.Aeuc(k.Amount)))],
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
