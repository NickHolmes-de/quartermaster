using Quartermaster.App;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Places;
using Quartermaster.Store.Sqlite;
using Quartermaster.Voice.Llm;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.App;

/// <summary>
/// <c>fuel_routes</c> and <c>usual_fuel</c> against made-up legs and made-up readings of the game now. Every field the
/// allow-list does not name carries a marker value, and no result may hold one (DATA-17).
/// </summary>
public sealed class LedgerQueriesFuelTests
{
    private const string Ship = "DRAK_Cutlass_Black";
    private const string Station = "Everus Harbor";
    private const string Outpost = "Lorville";

    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly List<LedgerRecord> _records = [new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL", Build = "MARKERBUILD" }];
    private TripNow _trip = new(Ship, Pilot: true, Station, Outpost, Hydrogen: 0.5, Quantum: null);
    private readonly LedgerQueries _queries;
    private int _legs;

    public LedgerQueriesFuelTests() =>
        _queries = new(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records), TimeZoneInfo.Utc, TimeProvider.System, () => _trip);

    [Fact]
    public async Task UsualFuel_ThreeLegs_GivesTheMedianTheMostAndWhatWouldBeLeft()
    {
        Legs(0.10, 0.30, 0.20);

        var result = await _queries.UsualFuelAsync(TestContext.Current.CancellationToken);

        Assert.Equal(("Cutlass Black", Station, Outpost, null), ((string?)result.Ship, (string?)result.From, (string?)result.To, result.Note));
        var hydrogen = Assert.Single(result.Kinds);
        Assert.Equal(("hydrogen", "3", "20%", "30%", "50%", "30%", "20%"), (hydrogen.Kind, hydrogen.Legs, hydrogen.Median, hydrogen.Most, hydrogen.InTank, hydrogen.LeftAfterMedian, hydrogen.LeftAfterMost));
        Assert.Null(hydrogen.Used);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public async Task UsualFuel_ATankThatWouldRunDry_GivesWhatIsLeftBelowZero()
    {
        Legs(0.40, 0.60, 0.50);
        _trip = _trip with { Hydrogen = 0.45 };

        var hydrogen = Assert.Single((await _queries.UsualFuelAsync(TestContext.Current.CancellationToken)).Kinds);

        Assert.Equal(("-5%", "-15%"), (hydrogen.LeftAfterMedian, hydrogen.LeftAfterMost));
    }

    [Fact]
    public async Task UsualFuel_FewerThanThreeLegs_GivesEachLegsAndNoMedian()
    {
        Legs(0.10, 0.20);

        var result = await _queries.UsualFuelAsync(TestContext.Current.CancellationToken);

        var hydrogen = Assert.Single(result.Kinds);
        Assert.Null(hydrogen.Median);
        Assert.Equal(["10%", "20%"], hydrogen.Used);
        Assert.Equal(LedgerQueries.FewLegsNote, result.Note);
    }

    [Theory]
    [InlineData(null, Station, Outpost, LedgerQueries.NoShipNote)]
    [InlineData(Ship, Station, null, LedgerQueries.NoTargetNote)]
    [InlineData(Ship, null, Outpost, LedgerQueries.NoStopNote)]
    [InlineData(Ship, Outpost, Station, LedgerQueries.NoRouteLegNote)]
    public async Task UsualFuel_NoReading_SaysWhy(string? ship, string? stop, string? target, string note)
    {
        Legs(0.10, 0.20, 0.30);
        _trip = new(ship, ship is not null, stop, target, 0.5, null);

        var result = await _queries.UsualFuelAsync(TestContext.Current.CancellationToken);

        Assert.Equal(note, result.Note);
        Assert.Empty(result.Kinds);
    }

    [Fact]
    public async Task FuelRoutes_TheCurrentShip_GivesItsRoutesAsShares()
    {
        Legs(0.10, 0.14, 0.12, 0.30);
        _records.AddRange(Leg(500, 0.25, "ANVL_Other"));

        var result = await _queries.FuelRoutesAsync(currentShip: true, null, null, TestContext.Current.CancellationToken);

        Assert.Equal("Cutlass Black", result.Ship);
        var route = Assert.Single(result.Routes);
        Assert.Equal(("Cutlass Black", Station, Outpost, "4"), (route.Ship, route.From, route.To, route.Legs));
        var hydrogen = Assert.Single(route.Kinds);
        Assert.Equal(("hydrogen", "4"), (hydrogen.Kind, hydrogen.Legs));
        Assert.NotNull(hydrogen.Spread);
        Assert.Null(hydrogen.Used);
        NoMarker(LlmAllowList.Bounded(result));
    }

    [Fact]
    public async Task FuelRoutes_All_GivesEveryShip_AndNoShipSeatedGivesNoneForCurrent()
    {
        Legs(0.10);
        _records.AddRange(Leg(500, 0.25, "ANVL_Other"));
        _trip = new(null, false, null, null, null, null);

        var all = await _queries.FuelRoutesAsync(currentShip: false, null, null, TestContext.Current.CancellationToken);
        var current = await _queries.FuelRoutesAsync(currentShip: true, null, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, all.Routes.Count);
        Assert.Equal(("2", (string?)null), (all.Count, current.Count));
        Assert.Equal(["10%"], all.Routes.Single(r => r.Ship == "Cutlass Black").Kinds[0].Used);
        Assert.Equal(LedgerQueries.NoShipNote, current.Note);
        Assert.Empty(current.Routes);
    }

    [Fact]
    public async Task FuelTools_NameTheStopsThroughTheStore_AndLeaveTheRestAsKept()
    {
        Legs(0.10, 0.30, 0.20);
        var named = new LedgerQueries(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            TimeZoneInfo.Utc,
            TimeProvider.System,
            () => _trip,
            stop => stop == Outpost ? "Port‮ Made-Up" : stop);

        var route = Assert.Single((await named.FuelRoutesAsync(currentShip: true, null, null, TestContext.Current.CancellationToken)).Routes);
        var usual = await named.UsualFuelAsync(TestContext.Current.CancellationToken);

        Assert.Equal((Station, "Port Made-Up"), (route.From, route.To));
        Assert.Equal((Station, "Port Made-Up", "20%"), (usual.From, usual.To, usual.Kinds[0].Median));
    }

    [Fact]
    public async Task FuelTools_TwoEntityNamesTheStoreMapsToOnePlace_AreOneRoute_AndUsualFuelDrawsOnBoth()
    {
        _records.AddRange([.. Leg(0, 0.10, to: "OOC_Port_A"), .. Leg(60, 0.30, to: "OOC_Port_B"), .. Leg(120, 0.20, to: "OOC_Port_A"), .. Leg(180, 0.50, to: "beacon_42")]);
        _trip = _trip with { Target = "OOC_Port_B" };
        var store = new PlaceIndex(new PlaceStore(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
        [
            new("StarMapObject.Port", "Made-Up Port", PlaceKind.Station, null, true, null, [], ["OOC_Port_A", "OOC_Port_B"]),
        ]));
        var queries = new LedgerQueries(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            TimeZoneInfo.Utc,
            TimeProvider.System,
            () => _trip,
            StopNames.Through(() => store),
            () => store);

        var routes = (await queries.FuelRoutesAsync(currentShip: true, null, null, TestContext.Current.CancellationToken)).Routes;
        var usual = await queries.UsualFuelAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, routes.Count);
        var port = routes.Single(r => r.To == "Made-Up Port");
        Assert.Equal("3", port.Legs);
        Assert.Equal(["10%", "20%", "30%"], port.Kinds[0].Used);
        Assert.Equal("1", routes.Single(r => r.To == "beacon_42").Legs);
        Assert.Equal(("Made-Up Port", "3", "20%"), (usual.To, usual.Kinds[0].Legs, usual.Kinds[0].Median));
        Assert.Single(TripFuelCheck.Kinds(_records, Ship, Station, "OOC_Port_B", _trip, StopNames.KeysThrough(() => store)));
        Assert.Empty(TripFuelCheck.Kinds(_records, Ship, Station, "OOC_Port_B", _trip));
    }

    [Fact]
    public async Task FuelTools_ASessionsFirstDepartureNamedByARoutesStart_IsShownAndKeyedByTheStoresName()
    {
        // Three sessions, each leaving the city it began at, and a fourth set from a planet, which names no stop.
        foreach (var (hour, used, start) in new[] { (0, 0.10, "Made-up City"), (1, 0.30, "made-up city"), (2, 0.20, "Made-up City"), (3, 0.40, "Made-Up Planet") })
        {
            var session = T0.AddHours(hour);
            LedgerRecord At(string kind, double minutes, LedgerContext context, string? state = null) =>
                new() { Kind = kind, Time = session.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = session, At = context, State = state };
            _records.AddRange(
            [
                new() { Kind = LedgerKinds.SessionStart, Time = session, Session = session },
                At(LedgerKinds.Landing, 1, Context(landed: false, 0.9)),
                At(LedgerKinds.Quantum, 2, Context(landed: false, null, "OOC_Port_A") with { Start = start }, QuantumStates.Targeted),
                At(LedgerKinds.Quantum, 3, Context(landed: false, null, "OOC_Port_A"), QuantumStates.Arrived),
                At(LedgerKinds.Landing, 5, Context(landed: true, 0.9 - used)),
            ]);
        }

        _records.Sort((a, b) => a.Time.CompareTo(b.Time));
        var store = new PlaceIndex(new PlaceStore(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
        [
            new("StarMapObject.City", "Made-Up City", PlaceKind.City, null, true, null, [], []),
            new("StarMapObject.Planet", "Made-Up Planet", PlaceKind.Planet, null, true, null, [], []),
            new("StarMapObject.Port", "Made-Up Port", PlaceKind.Station, null, true, null, [], ["OOC_Port_A"]),
        ]));
        _trip = new(Ship, Pilot: true, Stop: null, "OOC_Port_A", Hydrogen: 0.5, Quantum: null, Start: "Made-up City");
        var queries = new LedgerQueries(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            TimeZoneInfo.Utc,
            TimeProvider.System,
            () => _trip,
            StopNames.Through(() => store),
            () => store);

        var result = await queries.FuelRoutesAsync(currentShip: true, null, null, TestContext.Current.CancellationToken);
        var narrowed = await queries.FuelRoutesAsync(currentShip: true, "Made-Up City", null, TestContext.Current.CancellationToken);
        var usual = await queries.UsualFuelAsync(TestContext.Current.CancellationToken);

        var route = Assert.Single(result.Routes);
        Assert.Equal(("Made-Up City", "Made-Up Port", "3"), (route.From, route.To, route.Legs));
        Assert.Equal("a stop with no name", Assert.Single(result.Spoiled).Reason);
        Assert.Equal("3", Assert.Single(narrowed.Routes).Legs);
        Assert.Equal(("Made-Up City", "Made-Up Port", "20%"), (usual.From, usual.To, usual.Kinds[0].Median));

        // The callout waits for the route line that follows the target line, whose start names the stop.
        var callouts = new List<object>();
        using var log = new AppLog(new StringWriter(), TimeProvider.System, profile: null);
        var check = new TripFuelCheck(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            () => _trip,
            StopNames.KeysThrough(() => store),
            StopNames.StartsThrough(() => store),
            action => action(),
            input => callouts.Add(input.Value!),
            TimeProvider.System,
            log);

        var set = T0.AddHours(5);
        await check.Targeted(set);
        Assert.Empty(callouts);
        await check.Routed(set);
        Assert.Equal("OOC_Port_A", Assert.IsType<TripFuel>(Assert.Single(callouts)).Destination);

        // A route line at a fuel request, with no target set beside it, checks nothing.
        await check.Routed(set.AddMinutes(1));
        Assert.Single(callouts);

        // A route line just before its target line counts at the target.
        await check.Routed(set.AddMinutes(2));
        await check.Targeted(set.AddMinutes(2));
        Assert.Equal(2, callouts.Count);

        // A target with no route line beside it waits, and a later route line is not its own.
        await check.Targeted(set.AddMinutes(3));
        await check.Routed(set.AddMinutes(4));
        Assert.Equal(2, callouts.Count);
    }

    [Fact]
    public async Task DayRoute_Yesterday_GivesTheLegsInOrder_NamedThroughTheStore_WithNoTime()
    {
        Legs(0.10, 0.30);
        _records.AddRange(
        [
            Record(LedgerKinds.Landing, 400, Context(landed: false, 0.9)),
            Record(LedgerKinds.SessionEnd, 401, null),
        ]);
        var queries = new LedgerQueries(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
            TimeZoneInfo.Utc,
            new FixedTime(T0.AddDays(1)),
            () => _trip,
            stop => stop == Outpost ? "Port‮ Made-Up" : stop);

        var yesterday = await queries.DayRouteAsync(yesterday: true, TestContext.Current.CancellationToken);
        var today = await queries.DayRouteAsync(yesterday: false, TestContext.Current.CancellationToken);

        Assert.Equal("yesterday", yesterday.Period);
        Assert.Equal(
            [
                ("Cutlass Black", Station, "Port Made-Up", "10%", (string?)null),
                ("Cutlass Black", Station, "Port Made-Up", "30%", null),
                ("Cutlass Black", "Port Made-Up", null, null, "cut short"),
            ],
            yesterday.Legs.Select(l => ((string?)l.Ship, (string?)l.From, (string?)l.To, l.Hydrogen, l.Spoiled)));
        Assert.Null(yesterday.Note);
        Assert.Equal(("3", "0"), (yesterday.Count, today.Count));
        Assert.Empty(today.Legs);
        Assert.Equal(LedgerQueries.NoDayLegNote, today.Note);
        var json = LlmAllowList.Bounded(yesterday);
        NoMarker(json);
        Assert.DoesNotContain("T1", json, StringComparison.Ordinal);
        Assert.DoesNotContain("2026", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Day_TakesTheLegsDepartingOnTheLocalDay()
    {
        Legs(0.10, 0.30);
        var report = LedgerLegs.Report(_records);

        Assert.Equal(2, LedgerLegs.Day(report, new DateOnly(2026, 11, 2), TimeZoneInfo.Utc).Count);
        Assert.Empty(LedgerLegs.Day(report, new DateOnly(2026, 11, 3), TimeZoneInfo.Utc));

        // 12:00 and 13:00 UTC are 23:00 on the 2nd and 00:00 on the 3rd eleven hours ahead.
        var ahead = TimeZoneInfo.CreateCustomTimeZone("Made-Up +11", TimeSpan.FromHours(11), "Made-Up +11", "Made-Up +11");
        Assert.Single(LedgerLegs.Day(report, new DateOnly(2026, 11, 3), ahead));
    }

    [Fact]
    public async Task FuelRoutes_ASpoiledLeg_IsCountedByItsReason()
    {
        Legs(0.10);
        _records.AddRange(
        [
            Record(LedgerKinds.Landing, 400, Context(landed: false, 0.9)),
            Record(LedgerKinds.SessionEnd, 401, null),
        ]);

        var result = await _queries.FuelRoutesAsync(currentShip: false, null, null, TestContext.Current.CancellationToken);

        Assert.Contains(new SpoiledResult("cut short", "1"), result.Spoiled);
    }

    [Fact]
    public void TripKinds_ThreeLegsAndAReading_GiveWhatWouldBeLeftForTheCallout()
    {
        Legs(0.40, 0.60, 0.50);

        var kind = Assert.Single(TripFuelCheck.Kinds(_records, Ship, Station, Outpost, _trip with { Hydrogen = 0.55 }));

        // 0.55 in the tank less the median 0.50, and less the most 0.60.
        Assert.Equal(FuelKind.Hydrogen, kind.Kind);
        Assert.Equal(0.05, kind.LeftAfterMedian, 9);
        Assert.Equal(-0.05, kind.LeftAfterMost, 9);
    }

    [Fact]
    public void TripKinds_FewerThanThreeLegsOrNoReading_GiveNone()
    {
        Legs(0.40, 0.60);
        Assert.Empty(TripFuelCheck.Kinds(_records, Ship, Station, Outpost, _trip));

        Legs(0.50);
        Assert.Empty(TripFuelCheck.Kinds(_records, Ship, Station, Outpost, _trip with { Hydrogen = null }));
    }

    [Fact]
    public async Task TripFuelCheck_ThePilotAtANamedStop_HandsTheCalloutsTheTrip()
    {
        Legs(0.40, 0.60, 0.50);
        var callouts = new List<object>();
        using var log = new AppLog(new StringWriter(), TimeProvider.System, profile: null);
        var check = new TripFuelCheck(_ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records), () => _trip with { Hydrogen = 0.55 }, stop => stop, (_, _) => false, action => action(), input => callouts.Add(input.Value!), TimeProvider.System, log);

        await check.Targeted(T0);

        var fuel = Assert.IsType<TripFuel>(Assert.Single(callouts));
        Assert.Equal(Outpost, fuel.Destination);
        Assert.Equal(FuelKind.Hydrogen, Assert.Single(fuel.Kinds).Kind);
    }

    [Theory]
    [InlineData(false, Station)]
    [InlineData(true, null)]
    public async Task TripFuelCheck_NotThePilotOrNoStop_WorksNothingOut(bool pilot, string? stop)
    {
        Legs(0.40, 0.60, 0.50);
        var callouts = new List<object>();
        var read = 0;
        using var log = new AppLog(new StringWriter(), TimeProvider.System, profile: null);
        var check = new TripFuelCheck(
            _ =>
            {
                read++;
                return Task.FromResult<IReadOnlyList<LedgerRecord>>(_records);
            },
            () => _trip with { Pilot = pilot, Stop = stop, Hydrogen = 0.55 },
            s => s,
            (_, _) => false,
            action => action(),
            input => callouts.Add(input.Value!),
            TimeProvider.System,
            log);

        await check.Targeted(T0);
        await check.Routed(T0);

        Assert.Equal(0, read);
        Assert.Empty(callouts);
    }

    [Theory]
    [InlineData(new double[] { 0.10, 0.30, 0.20 }, 0.5, null)]
    [InlineData(new double[] { 0.40, 0.60, 0.50 }, 0.45, null)]
    [InlineData(new double[] { 0.10, 0.20 }, 0.5, LedgerQueries.FewLegsNote)]
    [InlineData(new double[] { 0.10, 0.20, 0.30 }, null, null)]
    [InlineData(new double[0], 0.5, LedgerQueries.NoRouteLegNote)]
    public async Task TripFuelView_GivesWhatUsualFuelGives_ForTheSameTripAndLedger(double[] used, double? hydrogen, string? note)
    {
        Legs(used);
        _trip = _trip with { Hydrogen = hydrogen };

        await AssertSameAsUsualFuel(note);
    }

    [Theory]
    [InlineData(null, Station, Outpost, LedgerQueries.NoShipNote)]
    [InlineData(Ship, Station, null, LedgerQueries.NoTargetNote)]
    [InlineData(Ship, null, Outpost, LedgerQueries.NoStopNote)]
    [InlineData(Ship, Outpost, Station, LedgerQueries.NoRouteLegNote)]
    public async Task TripFuelView_NoReading_GivesUsualFuelsReasonAndNoFigure(string? ship, string? stop, string? target, string note)
    {
        Legs(0.10, 0.20, 0.30);
        _trip = new(ship, ship is not null, stop, target, 0.5, null);

        await AssertSameAsUsualFuel(note);
    }

    [Fact]
    public async Task TripFuelView_AStopNamedByTheRoutesStart_IsTheStopTheLegsAreFoundFrom()
    {
        Legs(0.10, 0.30, 0.20);
        _trip = _trip with { Stop = null, Start = Station };

        await AssertSameAsUsualFuel(null);
        Assert.Equal(Station, TripFuelRow(_trip)[1]);
    }

    [Fact]
    public void TripFuelView_WithNoLedger_GivesTheReasonThereIsNoLegOfTheRoute()
    {
        var row = TripFuelRow(_trip, noLedger: true);

        Assert.Equal(LedgerQueries.NoRouteLegNote, row[3]);
        Assert.All(row.Skip(4), Assert.Null);
    }

    /// <summary>Writes the trip's fuel as <see cref="NowAdapter"/> does and checks each of its figures against <c>usual_fuel</c>'s result, rounded as it rounds.</summary>
    private async Task AssertSameAsUsualFuel(string? note)
    {
        var result = await _queries.UsualFuelAsync(TestContext.Current.CancellationToken);
        var row = TripFuelRow(_trip);

        Assert.Equal(note, result.Note);
        Assert.Equal(result.Note, row[3]);
        Assert.Equal((string?)result.Ship, Cleaned(row[0]));
        Assert.Equal((string?)result.From, Cleaned(row[1]));
        Assert.Equal((string?)result.To, Cleaned(row[2]));
        SameKind(result.Kinds.FirstOrDefault(k => k.Kind == "hydrogen"), row[4..10]);
        SameKind(result.Kinds.FirstOrDefault(k => k.Kind == "quantum"), row[10..16]);
        NoMarker(string.Join('|', row));
    }

    private static string? Cleaned(object? name) => name is string text ? (string?)GameName.Of(text) : null;

    private static void SameKind(UsualKindResult? kind, object?[] columns)
    {
        string? Share(object? value) => value is double share ? Figures.Share(share) : null;
        Assert.Equal(kind?.Legs, columns[0] is long legs ? Figures.Count((int)legs) : null);
        Assert.Equal(kind?.Median, Share(columns[1]));
        Assert.Equal(kind?.Most, Share(columns[2]));
        Assert.Equal(kind?.InTank, Share(columns[3]));
        Assert.Equal(kind?.LeftAfterMedian, Share(columns[4]));
        Assert.Equal(kind?.LeftAfterMost, Share(columns[5]));
    }

    /// <summary>The one row of <c>now.trip_fuel</c> after <see cref="NowAdapter"/> writes it for the trip, read back through the store.</summary>
    private object?[] TripFuelRow(TripNow trip, bool noLedger = false)
    {
        using var store = CrewStore.Open();
        store.Write(NowAdapter.Rows(trip, places: null, noLedger ? null : _records));
        using var reader = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Uri);
        foreach (var (schema, uri) in store.Databases)
        {
            reader.Execute($"ATTACH '{uri}' AS {schema}");
        }

        using var statement = reader.Prepare("SELECT * FROM now.trip_fuel");
        Assert.True(statement.Step());
        var row = new object?[statement.ColumnCount];
        for (var i = 0; i < row.Length; i++)
        {
            row[i] = statement.Kind(i) switch
            {
                SqliteValueKind.WholeNumber => statement.GetInt64(i),
                SqliteValueKind.Real => statement.GetDouble(i),
                SqliteValueKind.Null => null,
                _ => statement.GetText(i),
            };
        }

        Assert.False(statement.Step());
        return row;
    }

    /// <summary>A leg from the station to the outpost for each share of the tank used, an hour apart.</summary>
    private void Legs(params double[] used)
    {
        foreach (var share in used)
        {
            _records.AddRange(Leg(_legs++ * 60, share));
        }
    }


    private static List<LedgerRecord> Leg(double start, double used, string ship = Ship, string to = Outpost) =>
    [
        Record(LedgerKinds.Quantum, start, Context(landed: false, null, Station, ship), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 1, Context(landed: true, 0.9, ship: ship)),
        Record(LedgerKinds.Landing, start + 10, Context(landed: false, 0.9, ship: ship)),
        Record(LedgerKinds.Quantum, start + 11, Context(landed: false, null, to, ship), QuantumStates.Targeted),
        Record(LedgerKinds.Quantum, start + 12, Context(landed: false, null, to, ship), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 15, Context(landed: true, 0.9 - used, ship: ship)),
    ];

    private static LedgerContext Context(bool landed, double? hydrogen, string? destination = null, string ship = Ship) =>
        new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = ship, Landed = landed, Power = true, Hydrogen = hydrogen, Destination = destination, Armistice = "MARKERZONE" };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at, string? state = null) =>
        new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };

    private static void NoMarker(string json) => Assert.DoesNotContain("MARKER", json, StringComparison.Ordinal);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
