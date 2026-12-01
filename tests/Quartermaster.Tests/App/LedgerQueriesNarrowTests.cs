using System.Text.Json;
using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Places;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// <c>costs_by_stop</c>, <c>earnings_by_place</c> and <c>fuel_routes</c> narrowed by a place's name (docs/voice.md "A
/// Place to Narrow By"), each called through <see cref="Answers"/> against made-up records and a made-up store. Every
/// field the allow-list does not name carries a marker value, and no result may hold one (DATA-17).
/// </summary>
public sealed class LedgerQueriesNarrowTests : IDisposable
{
    private const string Ship = "DRAK_Cutlass_Black";
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = Ship, Landed = false, Armistice = "MARKERZONE" };

    /// <summary>
    /// A made-up system: a planet with a port on it (OOC_Port_A), a moon with an outpost on it (OOC_Outpost), and a yard
    /// beside the star (OOC_Port_B). The keys and entity names carry markers, so that none may be sent.
    /// </summary>
    private static readonly PlaceIndex Store = new(new PlaceStore(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
    [
        new("MARKERKEY_Sys", "Made-Up System", PlaceKind.System, null, true, null, [], []),
        new("MARKERKEY_Star", "Made-Up Star", PlaceKind.Star, "MARKERKEY_Sys", true, null, [], []),
        new("MARKERKEY_Planet", "Made-Up Planet", PlaceKind.Planet, "MARKERKEY_Star", true, null, [], []),
        new("MARKERKEY_Port", "Made-Up Port", PlaceKind.Station, "MARKERKEY_Planet", true, null, [], ["OOC_Port_A"]),
        new("MARKERKEY_Moon", "Made-Up Moon", PlaceKind.Moon, "MARKERKEY_Star", true, null, [], []),
        new("MARKERKEY_Outpost", "Made-Up Outpost", PlaceKind.Outpost, "MARKERKEY_Moon", true, null, [], ["OOC_Outpost"]),
        new("MARKERKEY_Yard", "Made-Up Yard", PlaceKind.Station, "MARKERKEY_Star", true, null, [], ["OOC_Port_B"]),
    ]));

    private readonly FakeLlmClient _llm = new();
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;

    public LedgerQueriesNarrowTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose() => _logText.Dispose();

    [Fact]
    public async Task CostsByStop_WithAPlace_KeepsTheStopsUnderIt()
    {
        var all = await Ask(Costs(), "costs_by_stop", """{"period": "all", "kind": "any"}""");
        var planet = await Ask(Costs(), "costs_by_stop", """{"period": "all", "kind": "any", "place": "Made-Up Planet"}""");
        var yard = await Ask(Costs(), "costs_by_stop", """{"period": "all", "kind": "any", "place": "Made-Up Yard"}""");

        Assert.Equal(["Made-Up Port", "Made-Up Yard", "beacon_7"], Rows(all, "stops", "stop"));
        Assert.False(all.TryGetProperty("place", out _));
        Assert.Equal(["Made-Up Port"], Rows(planet, "stops", "stop"));
        Assert.Equal(("Made-Up Planet", "Made-Up System", "3,000", "1"), (Text(planet, "place"), Text(planet, "system"), Text(planet, "total_paid"), Text(planet, "count")));
        Assert.Equal(["Made-Up Yard"], Rows(yard, "stops", "stop"));
    }

    [Fact]
    public async Task EarningsByPlace_WithAPlace_KeepsTheStopsUnderIt_OrTheirBodies()
    {
        var all = await Ask(Earnings(), "earnings_by_place", """{"period": "all", "by": "stop"}""");
        var byStop = await Ask(Earnings(), "earnings_by_place", """{"period": "all", "by": "stop", "place": "Made-Up Planet"}""");
        var byBody = await Ask(Earnings(), "earnings_by_place", """{"period": "all", "by": "body", "place": "Made-Up Planet"}""");

        Assert.Equal(3, Rows(all, "places", "profit").Count);
        Assert.Equal(["Made-Up Port"], Rows(byStop, "places", "stop"));
        Assert.Equal(["12,400"], Rows(byStop, "places", "profit"));
        Assert.Equal(["Made-Up Planet"], Rows(byBody, "places", "body"));
        Assert.Equal(("Made-Up Planet", "Made-Up System"), (Text(byBody, "place"), Text(byBody, "system")));
    }

    [Fact]
    public async Task FuelRoutes_WithFromAndTo_KeepsTheRoutesBetweenThem_EitherWay()
    {
        var all = await Ask(Routes(), "fuel_routes", """{"ship": "all"}""");
        var toMoon = await Ask(Routes(), "fuel_routes", """{"ship": "all", "to": "Made-Up Moon"}""");
        var between = await Ask(Routes(), "fuel_routes", """{"ship": "all", "from": "Made-Up Moon", "to": "Made-Up Port"}""");
        var none = await Ask(Routes(), "fuel_routes", """{"ship": "all", "from": "Made-Up Moon", "to": "Made-Up Yard"}""");

        Assert.Equal("3", Text(all, "count"));
        Assert.Equal([("Made-Up Outpost", "Made-Up Port"), ("Made-Up Port", "Made-Up Outpost")], Routes(toMoon));
        Assert.Equal(("Made-Up Moon", "Made-Up System"), (Text(toMoon.GetProperty("to_place"), "place"), Text(toMoon.GetProperty("to_place"), "system")));
        Assert.Equal([("Made-Up Outpost", "Made-Up Port"), ("Made-Up Port", "Made-Up Outpost")], Routes(between));
        Assert.Equal("Made-Up Moon", Text(between.GetProperty("from_place"), "place"));
        Assert.Empty(Routes(none));
        Assert.Equal(LedgerQueries.NoLegNote, Text(none, "note"));
    }

    [Theory]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "any", "place": "Zzyzx Qwerty"}""", "stops")]
    [InlineData("earnings_by_place", """{"period": "all", "by": "stop", "place": "Zzyzx Qwerty"}""", "places")]
    [InlineData("fuel_routes", """{"ship": "all", "from": "Made-Up Moon", "to": "Zzyzx Qwerty"}""", "routes")]
    public async Task AName_TheStoreDoesntKnow_GivesNoSuchPlaceAndNoRows(string tool, string input, string rows)
    {
        var records = tool switch { "costs_by_stop" => Costs(), "earnings_by_place" => Earnings(), _ => Routes() };

        var result = await Ask(records, tool, input);

        Assert.Empty(result.GetProperty(rows).EnumerateArray());
        Assert.Contains(PlaceQueries.NoSuchPlaceNote, result.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("costs_by_stop", """{"period": "all", "kind": "any", "place": "Made-Up Planet"}""", "stops")]
    [InlineData("earnings_by_place", """{"period": "all", "by": "stop", "place": "Made-Up Planet"}""", "places")]
    [InlineData("fuel_routes", """{"ship": "all", "from": "Made-Up Planet"}""", "routes")]
    public async Task APlace_WithNoStore_GivesNoPlaceDataAndNoRows(string tool, string input, string rows)
    {
        var records = tool switch { "costs_by_stop" => Costs(), "earnings_by_place" => Earnings(), _ => Routes() };

        var result = await Ask(records, tool, input, withStore: false);

        Assert.Empty(result.GetProperty(rows).EnumerateArray());
        Assert.Contains(PlaceQueries.NoPlaceDataNote, result.GetRawText(), StringComparison.Ordinal);
    }

    /// <summary>Calls the tool through <see cref="Answers"/>, as the LLM would, and gives the result it sent back.</summary>
    private async Task<JsonElement> Ask(List<LedgerRecord> records, string tool, string input, bool withStore = true)
    {
        var places = withStore ? Store : null;
        var queries = new LedgerQueries(
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(records),
            TimeZoneInfo.Utc,
            TimeProvider.System,
            () => new TripNow(null, false, null, null, null, null),
            StopNames.Through(() => places),
            () => places);
        var keys = new FakeKeyStore { Keys = { ["anthropic"] = "sk-ant-api03-MARKERkey000000000000" } };
        var time = new TimerTime();
        var answers = new Answers(new LlmSender(_llm, keys, time, _log), queries, new FakePlaceQueries(), new FakeGameReadings(), new ExchangeBudget(TimeProvider.System), _ => { }, (_, _) => { }, time, _log);
        _llm.Call((tool, input));
        _llm.Answer("Done.");

        await answers.AskAsync("a question", TestContext.Current.CancellationToken);

        var result = Assert.IsType<ToolResultBlock>(Assert.Single(_llm.Requests[^1].Messages[^1].Content).Value);
        Assert.False(result.IsError);
        Assert.DoesNotContain("MARKER", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("OOC_", result.Content, StringComparison.Ordinal);
        return JsonElement.Parse(result.Content);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static List<string?> Rows(JsonElement result, string rows, string field) =>
        [.. result.GetProperty(rows).EnumerateArray().Select(row => Text(row, field))];

    private static List<(string?, string?)> Routes(JsonElement result) =>
        [.. result.GetProperty("routes").EnumerateArray().Select(route => (Text(route, "from"), Text(route, "to"))).Order()];

    /// <summary>Payments at the port (1,000 and 2,000), the yard (500) and a beacon the store doesn't know (500).</summary>
    private static List<LedgerRecord> Costs()
    {
        var landed = InFlight with { Landed = true, Armistice = "inside", Destination = null };
        return
        [
            new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL" },
            new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
            Arrived(1, "OOC_Port_A"),
            Balance(2, 10_000) with { At = landed },
            Balance(5, 9_000) with { At = landed },
            Balance(8, 7_000) with { At = landed },
            Arrived(20, "OOC_Port_B"),
            Balance(22, 6_500) with { At = landed },
            Arrived(40, "beacon_7"),
            Balance(42, 6_000) with { At = landed },
        ];
    }

    /// <summary>Three contract runs, ending at the port (12,437), the yard (6,563) and a beacon (5,000).</summary>
    private static List<LedgerRecord> Earnings() =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL" },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        Contract(0, "1", ContractStates.Tracked),
        Balance(0, 1_000),
        Arrived(5, "OOC_Port_A"),
        Balance(36, 13_437),
        Contract(36, "1", "completed"),
        Contract(40, "2", ContractStates.Tracked),
        Arrived(50, "OOC_Port_B"),
        Balance(70, 20_000),
        Contract(70, "2", "completed"),
        Contract(80, "3", ContractStates.Tracked),
        Arrived(90, "beacon_42"),
        Balance(100, 25_000),
        Contract(100, "3", "completed"),
    ];

    /// <summary>Legs from the port to the outpost and back, and from the port to the yard.</summary>
    private static List<LedgerRecord> Routes() =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL", Build = "MARKERBUILD" },
        .. Leg(0, "OOC_Port_A", "OOC_Outpost", 0.10),
        .. Leg(60, "OOC_Outpost", "OOC_Port_A", 0.12),
        .. Leg(120, "OOC_Port_A", "OOC_Port_B", 0.20),
    ];

    private static List<LedgerRecord> Leg(double start, string from, string to, double used) =>
    [
        Record(LedgerKinds.Quantum, start, Context(landed: false, null, from), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 1, Context(landed: true, 0.9)),
        Record(LedgerKinds.Landing, start + 10, Context(landed: false, 0.9)),
        Record(LedgerKinds.Quantum, start + 11, Context(landed: false, null, to), QuantumStates.Targeted),
        Record(LedgerKinds.Quantum, start + 12, Context(landed: false, null, to), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 15, Context(landed: true, 0.9 - used)),
    ];

    private static LedgerContext Context(bool landed, double? hydrogen, string? destination = null) =>
        new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = Ship, Landed = landed, Power = true, Hydrogen = hydrogen, Destination = destination, Armistice = "MARKERZONE" };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at, string? state = null) =>
        new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };

    private static LedgerRecord Arrived(double minutes, string to) =>
        new() { Kind = LedgerKinds.Quantum, Time = T0.AddMinutes(minutes), State = QuantumStates.Arrived, At = InFlight with { Destination = to }, Session = T0 };

    private static LedgerRecord Contract(double minutes, string id, string state) =>
        new() { Kind = LedgerKinds.Contract, Time = T0.AddMinutes(minutes), State = state, Title = "MARKERTITLE", Issuer = "Crusader Security", Contract = "MARKER" + id, Session = T0 };

    private static LedgerRecord Balance(double minutes, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(minutes), Value = value, At = InFlight, Session = T0 };
}
