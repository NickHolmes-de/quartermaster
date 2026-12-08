using Mags.App;
using Mags.GameState;
using Mags.Ledger;
using Mags.Logging;
using Mags.Places;
using Mags.Store.Sqlite;
using Mags.Voice.Llm;
using Mags.Voice.Speaking;

namespace Mags.Tests.App;

/// <summary>
/// <c>now.trip_fuel</c> and the trip's fuel callout against made-up legs and made-up readings of the game now. Every
/// field the store does not take carries a marker value, and no row may hold one (DATA-17).
/// </summary>
public sealed class TripFuelTests
{
    private const string Ship = "DRAK_Cutlass_Black";
    private const string Station = "Everus Harbor";
    private const string Outpost = "Lorville";

    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly List<LedgerRecord> _records = [new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL", Build = "MARKERBUILD" }];
    private TripNow _trip = new(Ship, Pilot: true, Station, Outpost, Hydrogen: 0.5, Quantum: null);
    private int _legs;

    [Fact]
    public void TripFuelView_ThreeLegs_GivesTheMedianTheMostAndWhatWouldBeLeft()
    {
        Legs(0.10, 0.30, 0.20);

        var row = Assert.Single(TripFuelRows(_trip));

        Assert.Equal(("Cutlass Black", Station, Outpost, FuelKind.Hydrogen.Name, null, StoreTables.Yes), (Cleaned(row[0]), Cleaned(row[1]), Cleaned(row[2]), row[3], row[4], row[5]));
        Assert.Equal(("3", "20%", "30%", "50%", "30%", "20%"), FuelFigures(row));
        Assert.Equal((null, null), ShortFigures(row));
        NoMarker(string.Join('|', row));
    }

    [Fact]
    public void TripFuelView_BothFuels_GivesARowForEach()
    {
        Legs((0.10, 0.02), (0.30, 0.04), (0.20, 0.03));

        var rows = TripFuelRows(_trip with { Quantum = 0.80 });

        Assert.Equal([FuelKind.Hydrogen.Name, FuelKind.Quantum.Name], rows.Select(r => r[3]));
        Assert.Equal(("3", "20%", "30%", "50%", "30%", "20%"), FuelFigures(rows[0]));
        Assert.Equal(("3", "3%", "4%", "80%", "77%", "76%"), FuelFigures(rows[1]));
        Assert.All(rows, r => Assert.Null(r[4]));
    }

    [Fact]
    public void TripFuelView_OnlyTheQuantumFuelHasLegs_GivesItsRowAlone()
    {
        Legs((null, 0.02), (null, 0.04), (null, 0.03));

        var row = Assert.Single(TripFuelRows(_trip with { Quantum = 0.80 }));

        Assert.Equal(FuelKind.Quantum.Name, row[3]);
        Assert.Equal(("3", "3%", "4%", "80%", "77%", "76%"), FuelFigures(row));
    }

    [Fact]
    public void TripFuelView_AUsualLegWouldRunTheTankDry_IsNo_AndGivesWhatItWouldBeShortBy()
    {
        Legs(0.40, 0.60, 0.50);

        var row = Assert.Single(TripFuelRows(_trip with { Hydrogen = 0.45 }));

        Assert.Equal(StoreTables.No, row[5]);
        Assert.Equal((null, null), (FuelFigures(row).LeftAfterMedian, FuelFigures(row).LeftAfterMost));
        Assert.Equal(("5%", "15%"), ShortFigures(row));
    }

    [Fact]
    public void TripFuelView_OnlyTheMostWouldRunTheTankDry_IsTight_AndGivesWhatIsLeftAfterTheUsual()
    {
        Legs(0.40, 0.60, 0.50);

        var row = Assert.Single(TripFuelRows(_trip with { Hydrogen = 0.55 }));

        Assert.Equal(StoreTables.Tight, row[5]);
        Assert.Equal(("5%", null), (FuelFigures(row).LeftAfterMedian, FuelFigures(row).LeftAfterMost));
        Assert.Equal((null, "5%"), ShortFigures(row));
    }

    [Fact]
    public void TripFuelView_UnderHalfAPercentLeftAfterTheMost_IsYes_AndReadsZeroPercentLeft()
    {
        Legs(0.40, 0.497, 0.45);

        var row = Assert.Single(TripFuelRows(_trip));

        Assert.Equal(StoreTables.Yes, row[5]);
        Assert.Equal(("5%", "0%"), (FuelFigures(row).LeftAfterMedian, FuelFigures(row).LeftAfterMost));
        Assert.Equal((null, null), ShortFigures(row));
    }

    [Theory]
    [InlineData(0.30, StoreTables.Yes)]
    [InlineData(0.15, StoreTables.Tight)]
    public void TripFuelView_FewerThanThreeLegs_IsYesOrTightByTheMost(double inTank, string enough)
    {
        Legs(0.10, 0.20);

        var row = Assert.Single(TripFuelRows(_trip with { Hydrogen = inTank }));

        Assert.Equal(enough, row[5]);
        Assert.Null(FuelFigures(row).LeftAfterMedian);
        Assert.Null(ShortFigures(row).AfterMedian);
    }

    [Fact]
    public void TripFuelView_AShortfallUnderOnePercent_IsGivenAsOnePercent()
    {
        Legs(0.40, 0.503, 0.45);

        var row = Assert.Single(TripFuelRows(_trip));

        Assert.Equal(StoreTables.Tight, row[5]);
        Assert.Equal(1.0 / 100, (double)row[13]!, 9);
        Assert.Equal((null, "1%"), ShortFigures(row));
    }

    [Fact]
    public void TripFuelView_FewerThanThreeLegs_GivesNoMedian_AndSaysWhy()
    {
        Legs(0.10, 0.20);

        var row = Assert.Single(TripFuelRows(_trip));

        Assert.Equal(NowAdapter.FewLegsNote, row[4]);
        Assert.Equal(("2", null), (FuelFigures(row).Legs, FuelFigures(row).Median));
    }

    [Fact]
    public void TripFuelView_NoReading_GivesTheLegsButNothingLeftAndNoWord()
    {
        Legs(0.10, 0.20, 0.30);

        var row = Assert.Single(TripFuelRows(_trip with { Hydrogen = null }));

        Assert.Equal((null, null), (row[4], row[5]));
        Assert.Equal(("3", "20%", "30%", null, null, null), FuelFigures(row));
        Assert.Equal((null, null), ShortFigures(row));
    }

    [Fact]
    public void LegsRoutesAndTripFuel_ASmallRiseOverALeg_AreGivenAsNoneUsed()
    {
        Legs(-0.01, -0.01, -0.01, -0.01);

        var trip = Assert.Single(TripFuelRows(_trip));
        var history = HistoryAdapter.Rows(_records, TimeZoneInfo.Utc, places: null);

        // What would be left is what is in the tank, never more.
        Assert.Equal(("4", "0%", "0%", "50%", "50%", "50%"), FuelFigures(trip));
        Assert.Equal(StoreTables.Yes, trip[5]);
        Assert.All(history.Of(StoreTables.Legs), leg => Assert.Equal(0.0, leg[9]));
        var route = Assert.Single(history.Of(StoreTables.Routes));
        Assert.Equal(new object?[] { 0.0, 0.0, 0.0 }, route[5..]);
    }

    [Theory]
    [InlineData(null, Station, Outpost, NowAdapter.NoShipNote)]
    [InlineData(Ship, Station, null, NowAdapter.NoTargetNote)]
    [InlineData(Ship, null, Outpost, NowAdapter.NoStopNote)]
    [InlineData(Ship, Outpost, Station, NowAdapter.NoRouteLegNote)]
    public void TripFuelView_NoTrip_GivesTheReasonAndNoFuel(string? ship, string? stop, string? target, string note)
    {
        Legs(0.10, 0.20, 0.30);

        var row = Assert.Single(TripFuelRows(new(ship, ship is not null, stop, target, 0.5, null)));

        Assert.Null(row[3]);
        Assert.Equal(note, row[4]);
        Assert.All(row[5..], Assert.Null);
    }

    [Fact]
    public void TripFuelView_AStopNamedByTheRoutesStart_IsTheStopTheLegsAreFoundFrom()
    {
        Legs(0.10, 0.30, 0.20);

        var row = Assert.Single(TripFuelRows(_trip with { Stop = null, Start = Station }));

        Assert.Equal(Station, row[1]);
        Assert.Equal("20%", FuelFigures(row).Median);
    }

    [Fact]
    public void TripFuelView_WithNoLedger_GivesTheReasonThereIsNoLegOfTheRoute()
    {
        var row = Assert.Single(TripFuelRows(_trip, noLedger: true));

        Assert.Equal((null, NowAdapter.NoRouteLegNote), (row[3], row[4]));
        Assert.All(row.Skip(5), Assert.Null);
    }

    [Fact]
    public void TripKinds_ThreeLegsAndAReading_GiveWhatWouldBeLeftForTheCallout()
    {
        Legs(0.40, 0.60, 0.50);

        var kind = Assert.Single(TripFuelCheck.Kinds(_records, Ship, Station, Outpost, _trip with { Hydrogen = 0.55 }));

        // 0.55 in the tank less the median 0.50, and less the most 0.60.
        Assert.Equal(FuelKind.Hydrogen, kind.Kind);
        Assert.Equal(3, kind.Legs);
        Assert.Equal(0.50, kind.Median, 9);
        Assert.Equal(0.60, kind.Most, 9);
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
    public void TripKinds_TwoEntityNamesTheStoreMapsToOnePlace_DrawOnBoth()
    {
        _records.AddRange([.. Leg(0, 0.10, to: "OOC_Port_A"), .. Leg(60, 0.30, to: "OOC_Port_B"), .. Leg(120, 0.20, to: "OOC_Port_A"), .. Leg(180, 0.50, to: "beacon_42")]);
        var store = new PlaceIndex(new PlaceStore("LIVE", "made-up", "0.0", "0", T0,
        [
            new("StarMapObject.Port", "Made-Up Port", PlaceKind.Station, null, true, null, [], ["OOC_Port_A", "OOC_Port_B"]),
        ]));

        Assert.Single(TripFuelCheck.Kinds(_records, Ship, Station, "OOC_Port_B", _trip, StopNames.KeysThrough(() => store)));
        Assert.Empty(TripFuelCheck.Kinds(_records, Ship, Station, "OOC_Port_B", _trip));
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

    [Fact]
    public async Task TripFuelCheck_ASessionsFirstDepartureNamedByARoutesStart_WaitsForTheRouteLine()
    {
        // Three sessions, each leaving the city it began at.
        foreach (var (hour, used, start) in new[] { (0, 0.10, "Made-up City"), (1, 0.30, "made-up city"), (2, 0.20, "Made-up City") })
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
        var store = new PlaceIndex(new PlaceStore("LIVE", "made-up", "0.0", "0", T0,
        [
            new("StarMapObject.City", "Made-Up City", PlaceKind.City, null, true, null, [], []),
            new("StarMapObject.Port", "Made-Up Port", PlaceKind.Station, null, true, null, [], ["OOC_Port_A"]),
        ]));
        _trip = new(Ship, Pilot: true, Stop: null, "OOC_Port_A", Hydrogen: 0.5, Quantum: null, Start: "Made-up City");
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

        // The callout waits for the route line that follows the target line, whose start names the stop.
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

    private static string? Cleaned(object? name) => name is string text ? (string?)GameName.Of(text) : null;

    private static string? Share(object? value) => value is double share ? Figures.Share(share) : null;

    /// <summary>A fuel's figures: the legs, the median, the most, what is in the tank, and what would be left after the median and the most.</summary>
    private static (string? Legs, string? Median, string? Most, string? InTank, string? LeftAfterMedian, string? LeftAfterMost) FuelFigures(object?[] row) =>
        (row[6] is long legs ? Figures.Count((int)legs) : null, Share(row[7]), Share(row[8]), Share(row[9]), Share(row[10]), Share(row[11]));

    /// <summary>What the tank would be short by after the median and the most.</summary>
    private static (string? AfterMedian, string? AfterMost) ShortFigures(object?[] row) => (Share(row[12]), Share(row[13]));

    /// <summary>The rows of <c>now.trip_fuel</c> after <see cref="NowAdapter"/> writes them for the trip, read back through the store in order.</summary>
    private List<object?[]> TripFuelRows(TripNow trip, bool noLedger = false)
    {
        using var store = CrewStore.Open();
        store.Write(NowAdapter.Rows(trip, places: null, noLedger ? null : _records));
        using var reader = SqliteConnection.Open(":memory:", SqliteOpenOptions.ReadWrite | SqliteOpenOptions.Uri);
        foreach (var (schema, uri) in store.Databases)
        {
            reader.Execute($"ATTACH '{uri}' AS {schema}");
        }

        using var statement = reader.Prepare("SELECT * FROM now.trip_fuel ORDER BY rowid");
        var rows = new List<object?[]>();
        while (statement.Step())
        {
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

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>A leg from the station to the outpost for each share of the hydrogen used, an hour apart.</summary>
    private void Legs(params double[] used) => Legs([.. used.Select(u => ((double?)u, (double?)null))]);

    /// <summary>A leg from the station to the outpost for each share of each fuel used, null for a fuel with no figure, an hour apart.</summary>
    private void Legs(params (double? Hydrogen, double? Quantum)[] used)
    {
        foreach (var (hydrogen, quantum) in used)
        {
            _records.AddRange(Leg(_legs++ * 60, hydrogen, quantum: quantum));
        }
    }

    private static List<LedgerRecord> Leg(double start, double? used, string ship = Ship, string to = Outpost, double? quantum = null) =>
    [
        Record(LedgerKinds.Quantum, start, Context(landed: false, null, Station, ship), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 1, Context(landed: true, used is null ? null : 0.9, ship: ship, quantum: quantum is null ? null : 0.9)),
        Record(LedgerKinds.Landing, start + 10, Context(landed: false, used is null ? null : 0.9, ship: ship, quantum: quantum is null ? null : 0.9)),
        Record(LedgerKinds.Quantum, start + 11, Context(landed: false, null, to, ship), QuantumStates.Targeted),
        Record(LedgerKinds.Quantum, start + 12, Context(landed: false, null, to, ship), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 15, Context(landed: true, 0.9 - used, ship: ship, quantum: 0.9 - quantum)),
    ];

    private static LedgerContext Context(bool landed, double? hydrogen, string? destination = null, string ship = Ship, double? quantum = null) =>
        new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = ship, Landed = landed, Power = true, Hydrogen = hydrogen, Quantum = quantum, Destination = destination, Armistice = "MARKERZONE" };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at, string? state = null) =>
        new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };

    private static void NoMarker(string text) => Assert.DoesNotContain("MARKER", text, StringComparison.Ordinal);
}
