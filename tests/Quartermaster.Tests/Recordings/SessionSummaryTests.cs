using Quartermaster.Game.Telemetry;
using Quartermaster.Recordings;

namespace Quartermaster.Tests.Recordings;

/// <summary>The recordings are made up, in the shapes of docs/telemetry-stream.md, docs/game-log-lines.md and docs/game-log-travel.md.</summary>
public class SessionSummaryTests
{
    private const string Handle = "MadeUpHandle";
    private const string Address = "192.0.2.77";
    private const string Shard = "shard_secret_42";
    private const string Place = "Madeupplace";
    private const string Ship = "MADE_UP_SHIP_9876543210";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static string Stamp(double seconds) =>
        $"<{Start.AddSeconds(seconds):yyyy-MM-ddTHH:mm:ss.fffZ}> ";

    private static CaptureContent Capture(params (double Seconds, string Path, string? Value)[] records) =>
        new(Start, records.Select(r => new CaptureRecord(TimeSpan.FromSeconds(r.Seconds), r.Path, r.Value)).ToList(), 0);

    private static string[] SessionLog() =>
    [
        Stamp(0) + "[CGlobalGameUI::OpenLoadingScreen] Started",
        Stamp(2) + "Loading screen for Frontend_Main : SC_Frontend closed after 1.50 seconds",
        Stamp(10) + $"[Notice] <Join PU> address[{Address}] port[1000] shard[{Shard}] locationId[555] [Team_GameServices]",
        Stamp(40) + $"Loading screen for {Place} : SC_Frontend closed after 30.00 seconds",
        Stamp(50) + $"[Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [9001], LandingArea: {Handle}'s",
        Stamp(60) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue.",
        Stamp(100) + $"[Notice] <Player Selected Quantum Target - Local> [ItemNavigation] | NOT AUTH | {Ship}[1]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point {Place} as their destination",
        Stamp(200) + $"[Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation] | NOT AUTH | {Ship}[1]|CSCItemNavigation::OnQuantumDriveArrived|arrived",
        Stamp(300) + "[Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" nickname=\"" + Handle + "\"",
        Stamp(301) + $"<Update Inventory Location> something about {Handle}",
        "a line without a time " + Handle,
    ];

    [Fact]
    public void Build_ABalanceChange_ShowsTheAmountAndNeverTheBalance()
    {
        var capture = Capture(
            (1, "actor.state.uec_balance", "123456"),
            (5, "actor.state.locomotion", "ACTOR_LOCOMOTION_SEATED"),
            (5, "vehicle.state.class_name", "TEST_SHIP"),
            (6, "vehicle.state.flight.instruments.hydrogen_fuel", "0.82"),
            (20, "actor.state.uec_balance", "124456"),
            (30, "actor.state.uec_balance", "124106"));

        var text = SessionSummary.Build(capture, null);

        Assert.Contains("balance +1000 aUEC", text, StringComparison.Ordinal);
        Assert.Contains("balance -350 aUEC", text, StringComparison.Ordinal);
        Assert.DoesNotContain("123456", text, StringComparison.Ordinal);
        Assert.DoesNotContain("124456", text, StringComparison.Ordinal);
        Assert.DoesNotContain("124106", text, StringComparison.Ordinal);
        Assert.Contains("2 of the balance", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_AMissingBalance_ClearsTheBaselineAndNeverShowsTheBalance()
    {
        var capture = Capture(
            (1, "actor.state.uec_balance", "123456"),
            (2, "actor.state.uec_balance", null),
            (3, "actor.state.uec_balance", "123456"),
            (4, "actor.state.uec_balance", "123556"));

        var text = SessionSummary.Build(capture, null);

        Assert.DoesNotContain("123456", text, StringComparison.Ordinal);
        Assert.Contains("balance +100 aUEC", text, StringComparison.Ordinal);
        Assert.Contains("1 of the balance", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ABalanceChange_ShowsSeatShipZoneFuelAndFieldsChangedAround()
    {
        var capture = Capture(
            (1, "actor.state.uec_balance", "1000"),
            (2, "actor.state.locomotion", "ACTOR_LOCOMOTION_SEATED"),
            (2, "vehicle", "present"),
            (2, "vehicle.state.class_name", "TEST_SHIP"),
            (3, "vehicle.state.flight.instruments.hydrogen_fuel", "0.82"),
            (10, "actor.state.uec_balance", "1500"),
            (11, "vehicle.state.lights_enabled", "true"),
            (60, "vehicle.state.power.engines", "true"));
        var log = new[] { Stamp(5) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered Monitored Space: \" [5] to queue." };

        var text = SessionSummary.Build(capture, log);

        Assert.Contains("balance +500 aUEC; seated, ship TEST_SHIP, armistice zone unknown, monitored space inside; fuel hydrogen 0.82, quantum unknown; changed within 2 s: vehicle.state.lights_enabled=true", text, StringComparison.Ordinal);
        Assert.DoesNotContain("power.engines", text.Split('\n').Single(line => line.Contains("balance +500", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_FuelAtEachTenthAndAtZoneChanges_IsShown()
    {
        var capture = Capture(
            (1, "vehicle", "present"),
            (1, "vehicle.state.flight.instruments.hydrogen_fuel", "0.95"),
            (2, "vehicle.state.flight.instruments.hydrogen_fuel", "0.91"),
            (3, "vehicle.state.flight.instruments.hydrogen_fuel", "0.89"),
            (4, "vehicle.state.flight.instruments.hydrogen_fuel", "0.62"),
            (5, "vehicle.state.quantum_travel.state", "QUANTUM_TRAVEL_STATE_TRAVELING"),
            (9, "vehicle.state.quantum_travel.state", "QUANTUM_TRAVEL_STATE_COOLDOWN"));
        var log = new[] { Stamp(7) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \" [5] to queue." };

        var lines = SessionSummary.Build(capture, log).Split('\n');

        Assert.Single(lines, line => line.Contains("fuel step: hydrogen 0.89", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("fuel step: hydrogen 0.62", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("fuel step: hydrogen 0.91", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("quantum travel started; fuel hydrogen 0.62", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("quantum travel ended", StringComparison.Ordinal));
        Assert.Single(lines, line => line.Contains("left an armistice zone; fuel hydrogen 0.62", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_AFuelOutOfRange_IsUnknown()
    {
        var capture = Capture((1, "vehicle.state.flight.instruments.hydrogen_fuel", "3.4028235E+38"), (2, "actor.state.uec_balance", "1"), (3, "actor.state.uec_balance", "2"));

        Assert.Contains("fuel hydrogen unknown", SessionSummary.Build(capture, null), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheLog_HasNoIdentifierNameOrAddress()
    {
        var text = SessionSummary.Build(null, SessionLog());

        foreach (var secret in new[] { Handle, Address, Shard, Place, Ship, "9001", "555" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }

        Assert.Contains("joined a server (address <address-1>, port <port-1>, shard <shard-1>, location <location-1>)", text, StringComparison.Ordinal);
        Assert.Contains("in the universe, spawn <location-2>, loading took 30.0 s", text, StringComparison.Ordinal);
        Assert.Contains("ship called (vehicle <vehicle-1>, landing area of <player-1>)", text, StringComparison.Ordinal);
        Assert.Contains("quantum target set, ship <ship-1>, destination <location-2>", text, StringComparison.Ordinal);
        Assert.Contains("quantum drive arrived, ship <ship-1>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheLog_CountsLinesItDoesNotKnowAndListsNone()
    {
        var text = SessionSummary.Build(null, SessionLog());

        Assert.Contains("9 events, 1 lines of no known kind (not listed), 1 lines without a time", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Inventory", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheLog_GivesThePhasesAndTimesSinceTheJoin()
    {
        var text = SessionSummary.Build(null, SessionLog());

        Assert.Contains("- -00:00:10.0  loading, 2 s", text, StringComparison.Ordinal);
        Assert.Contains("- -00:00:08.0  menu, 8 s", text, StringComparison.Ordinal);
        Assert.Contains("- +00:00:00.0  loading, 30 s", text, StringComparison.Ordinal);
        Assert.Contains("- +00:00:30.0  in game, 260 s", text, StringComparison.Ordinal);
        Assert.Contains("- +00:04:50.0  loading, 0 s", text, StringComparison.Ordinal);
        Assert.Contains("+00:01:30.0  log: quantum target set", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheSamePlaceTwice_GetsTheSameNumber()
    {
        var log = new[]
        {
            Stamp(0) + "<Join PU> address[a] port[1] shard[s] locationId[1]",
            Stamp(5) + "<Join PU> address[b] port[1] shard[s] locationId[1]",
        };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("address <address-1>, port <port-1>, shard <shard-1>, location <location-1>", text, StringComparison.Ordinal);
        Assert.Contains("address <address-2>, port <port-1>, shard <shard-1>, location <location-1>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheContractLines_ShowEachIdAndDefinitionAsAPlaceholder()
    {
        const string Contract = "0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
        const string DefinitionId = "7d6c5b4a-3f2e-4d1c-9b8a-7f6e5d4c3b2a";
        var log = new[]
        {
            Stamp(0) + $"[Notice] <CLocalMissionPhaseMarker::CreateMarker> Creating objective marker: missionId [{Contract}], generator name [Madeupgenerator], contract [Madeup_Bounty_Nyx_Hard], contractDefinitionId[{DefinitionId}], objectiveId [1] [Team_MissionFeatures][Missions]",
            Stamp(1) + $"[Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted: Madeuptitle: \" [5] to queue. New queue size: 1, MissionId: [{Contract}], ObjectiveId: [1] [Team_CoreGameplayFeatures][Missions][Comms]",
            Stamp(9) + $"[Notice] <EndMission> Ending mission for player. MissionId[{Contract}] Player[{Handle}] PlayerId[555] CompletionType[Fail] Reason[Madeupreason] [Team_MissionFeatures][Missions]",
        };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("objective marked, contract <contract-1>, definition <definition-1>, definition id <definition-id-1>", text, StringComparison.Ordinal);
        Assert.Contains("contract accepted, contract <contract-1>", text, StringComparison.Ordinal);
        Assert.Contains("contract ended, contract <contract-1>, failed", text, StringComparison.Ordinal);
        foreach (var secret in new[] { Contract, DefinitionId, "Madeup_Bounty", "Madeuptitle", "Madeupgenerator", "Madeupreason", Handle, "555" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Build_APurchaseABlueprintAndAClaim_ShowEachNameAsAPlaceholder()
    {
        var log = new[]
        {
            Stamp(0) + "[Notice] <CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[555] shopId[666] shopName[Madeup_Shop] kioskId[777] client_price[12.500000] itemClassGUID[0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b] itemName[madeup_item] quantity[3]  [Team_X][Shops][UI]",
            Stamp(1) + "[Notice] <CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[555] shopId[666] shopName[Madeup_Shop] kioskId[777] kioskState[Open] result[Success] type[Buying] [Team_X][Shops][UI]",
            Stamp(2) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Received Blueprint: Madeup Blueprint: \" [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: []",
            Stamp(3) + "[Notice] <Claim request sent> Sending claim request [888] to server for Madeupship",
            Stamp(4) + "[Notice] <RmTokenResponseClaim> Received claim response [888] from server, result: Success",
        };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("purchase confirmed, shop <shop-1>, item <item-1>, quantity 3, client price 12.5", text, StringComparison.Ordinal);
        Assert.Contains("blueprint received, item <item-2>", text, StringComparison.Ordinal);
        Assert.Contains("claim confirmed", text, StringComparison.Ordinal);
        Assert.Contains("Game.log: 5 events", text, StringComparison.Ordinal);
        foreach (var secret in new[] { "Madeup", "555", "666", "777", "888", "0b9e6f3a" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Build_AShipLostAKillTheCrimeStatAndTheWounds_ShowNoOwnerDriverOrKiller()
    {
        const string Player = "200000000123";
        const string Other = "200000000456";
        var log = new[]
        {
            Stamp(0) + $"[Notice] <AccountLoginCharacterStatus_Character> Character: createdAt 1 - updatedAt 2 - geid {Player} - accountId 777 - name {Handle} - state STATE_CURRENT",
            Stamp(1) + $"[Notice] <Vehicle Destroyed> Vehicle 'MADEUP_Ship_99' [99] class 'EXMP_Ship' (owner player [{Player}], driver [{Player}]) destroyed: reason [Collision] level [0] -> [2] flags [0] killer 'Madeupkiller' [{Other}] authority [1]",
            Stamp(2) + $"[Notice] <Vehicle Destroyed> Vehicle 'MADEUP_Other_98' [98] class 'EXMP_Other' (owner player [{Other}], driver [{Other}]) destroyed: reason [Combat] level [0] -> [2] flags [0] killer '{Handle}' [{Player}] authority [1]",
            Stamp(3) + $"[Notice] <Vehicle Destroyed> Vehicle 'MADEUP_Third_97' [97] class 'EXMP_Third' (owner player [{Other}], driver [0]) destroyed: reason [Combat] level [0] -> [2] flags [0] killer 'Madeupkiller' [{Other}] authority [1]",
            Stamp(4) + "[Notice] <SHUDEvent_OnNotification> Added notification \"CrimeStat Rating Increased: \" [5] to queue.",
            Stamp(5) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Bleeding: Madeuptext\" [5] to queue.",
            Stamp(6) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Incapacitated: Madeuptext\" [5] to queue.",
        };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("own ship lost, class EXMP_Ship, reason Collision", text, StringComparison.Ordinal);
        Assert.Contains("ship destroyed by the player, class EXMP_Other, reason Combat", text, StringComparison.Ordinal);
        Assert.DoesNotContain("EXMP_Third", text, StringComparison.Ordinal);
        Assert.Contains("crime stat raised", text, StringComparison.Ordinal);
        Assert.Contains("log: bleeding", text, StringComparison.Ordinal);
        Assert.Contains("log: incapacitated", text, StringComparison.Ordinal);
        Assert.Contains("Game.log: 7 events", text, StringComparison.Ordinal);
        foreach (var secret in new[] { Player, Other, Handle, "Madeup", "MADEUP", "777" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Build_AContractLinesValueTheParserDropped_HasNoPlaceholder()
    {
        var log = new[]
        {
            Stamp(0) + "[Notice] <SHUDEvent_OnNotification> Added notification \"Contract Accepted: Madeuptitle MissionId: [Madeupfake]: \" [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: []",
        };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("contract accepted\n", text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("<contract-", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Madeup", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ALineWhoseValuesCannotBeFound_ShowsItsKindAlone()
    {
        var log = new[] { Stamp(0) + "<Join PU> something else Madeupvalue", Stamp(1) + "<SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone" };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("joined a server\n", text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("Madeupvalue", text, StringComparison.Ordinal);
    }

    /// <summary>The parts the vitals and the surroundings are in, sent at the start, on foot.</summary>
    private static (double, string, string?)[] ActorParts(double seconds = 0) =>
    [
        (seconds, "actor", "present"),
        (seconds, "actor.state.locomotion", "ACTOR_LOCOMOTION_STATE_ON_FOOT"),
        (seconds, "actor.vitals", "present"),
        (seconds, "actor.vitals.health", "present"),
        (seconds, "actor.vitals.body_temperature", "present"),
        (seconds, "actor.environment", "present"),
    ];

    private static string Line(string text, string contains) =>
        text.Split('\n').Single(line => line.Contains(contains, StringComparison.Ordinal)).TrimEnd('\r');

    [Fact]
    public void Build_AGauge_GivesItsLeastAndMostAsSharesWithTheSeat()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.vitals.health.current", "100"),
            (0, "actor.vitals.health.max", "100"),
            (10, "actor.vitals.health.current", "35"),
            (20, "actor.state.locomotion", "ACTOR_LOCOMOTION_STATE_SEATED"),
            (30, "actor.vitals.health.current", "80"),
        ]);

        var text = SessionSummary.Build(capture, null);

        Assert.Equal("- health: least 0.35 at +00:00:10.0, on foot; most 1.00 at +00:00:00.0, on foot", Line(text, "- health:"));
    }

    [Fact]
    public void Build_AGaugeCrossingATenth_IsInTheTimelineWithTheSeat()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.vitals.health.current", "100"),
            (0, "actor.vitals.health.max", "100"),
            (10, "actor.vitals.health.current", "47"),
            (20, "actor.state.locomotion", "ACTOR_LOCOMOTION_STATE_SEATED"),
            (30, "actor.vitals.health.current", "63"),
        ]);

        var text = SessionSummary.Build(capture, null);

        Assert.Contains("+00:00:10.0  step: health 0.47, down past 0.50; on foot", text, StringComparison.Ordinal);
        Assert.Contains("+00:00:30.0  step: health 0.63, up past 0.60; seated", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_AValueHoveringAtAnEdge_IsNotListedAtEveryChange()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.vitals.heart_rate", "79"),
            (1, "actor.vitals.heart_rate", "81"),
            (2, "actor.vitals.heart_rate", "79"),
            (3, "actor.vitals.heart_rate", "81.5"),
            (4, "actor.vitals.heart_rate", "83"),
            (5, "actor.vitals.heart_rate", "79"),
            (6, "actor.vitals.heart_rate", "77"),
        ]);

        var lines = SessionSummary.Build(capture, null).Split('\n').Where(line => line.Contains("step: heart rate", StringComparison.Ordinal)).ToList();

        Assert.Equal(2, lines.Count);
        Assert.Contains("+00:00:04.0  step: heart rate 83 bpm, up past 80 bpm; on foot", lines[0], StringComparison.Ordinal);
        Assert.Contains("+00:00:06.0  step: heart rate 77 bpm, down past 80 bpm; on foot", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheBodyTemperature_StepsAtEachHalfDegree()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.vitals.body_temperature.current", "36.5"),
            (5, "actor.vitals.body_temperature.current", "37.2"),
            (9, "actor.vitals.body_temperature.current", "35.8"),
        ]);

        var text = SessionSummary.Build(capture, null);

        Assert.Contains("step: body temperature 37.2 °C, up past 37.0 °C; on foot", text, StringComparison.Ordinal);
        Assert.Contains("step: body temperature 35.8 °C, down past 36.0 °C; on foot", text, StringComparison.Ordinal);
        Assert.Equal("- body temperature: least 35.8 °C at +00:00:09.0, on foot; most 37.2 °C at +00:00:05.0, on foot", Line(text, "- body temperature:"));
    }

    [Fact]
    public void Build_TheOutsideTemperatureAtMinus273_IsNoReading()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.environment.external_temperature", "21"),
            (5, "actor.environment.external_temperature", "-273.15"),
            (9, "actor.environment.external_temperature", "-45"),
        ]);

        var text = SessionSummary.Build(capture, null);

        Assert.Contains("+00:00:05.0  step: outside temperature no reading; on foot", text, StringComparison.Ordinal);
        Assert.Contains("+00:00:09.0  step: outside temperature -45 °C, a reading again; on foot", text, StringComparison.Ordinal);
        Assert.Equal("- outside temperature: least -45 °C at +00:00:09.0, on foot; most 21 °C at +00:00:00.0, on foot; no reading at times", Line(text, "- outside temperature:"));
        Assert.DoesNotContain("-273", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ANumberMissingInAPartThatIsSent_IsZero()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.environment.external_temperature", "15"),
            (5, "actor.environment.external_temperature", null),
        ]);

        var text = SessionSummary.Build(capture, null);

        Assert.Contains("step: outside temperature 0 °C, down past 10 °C; on foot", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ANumberWhosePartIsNotSent_IsUnknown()
    {
        var capture = Capture(
            (0, "actor.state.locomotion", "ACTOR_LOCOMOTION_STATE_SEATED"),
            (0, "vehicle", "present"),
            (0, "vehicle.state", "present"),
            (0, "vehicle.state.shields", "present"),
            (0, "vehicle.state.health", "0.9"),
            (0, "vehicle.state.shields.level", "0.75"),
            (5, "vehicle.state.shields", null),
            (8, "vehicle", null),
            (8, "actor.state.locomotion", "ACTOR_LOCOMOTION_STATE_ON_FOOT"),
            (20, "actor.state.locomotion", "ACTOR_LOCOMOTION_STATE_SEATED"),
            (20, "vehicle", "present"),
            (20, "vehicle.state", "present"),
            (20, "vehicle.state.health", "0.4"));

        var text = SessionSummary.Build(capture, null);

        // The hull was unknown on foot, so its return at 0.4 crosses no step.
        Assert.DoesNotContain("step: hull", text, StringComparison.Ordinal);
        Assert.DoesNotContain("step: shields", text, StringComparison.Ordinal);
        Assert.Equal("- hull: least 0.40 at +00:00:20.0, seated; most 0.90 at +00:00:00.0, seated", Line(text, "- hull:"));
        Assert.Equal("- shields: least 0.75 at +00:00:00.0, seated; most 0.75 at +00:00:00.0, seated", Line(text, "- shields:"));
    }

    [Fact]
    public void Build_AGaugesCurrentAndMaxAtOneMoment_AreReadTogether()
    {
        // Read one at a time, a current of 20 over the old max of 100 would cross four tenths.
        var capture = Capture(
        [
            .. ActorParts(),
            (0, "actor.vitals.health.current", "10"),
            (0, "actor.vitals.health.max", "20"),
            (5, "actor.vitals.health.current", "20"),
            (5, "actor.vitals.health.max", "40"),
        ]);

        Assert.DoesNotContain("step: health", SessionSummary.Build(capture, null), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_AValueNeverRecorded_IsNotRecorded()
    {
        var text = SessionSummary.Build(Capture([.. ActorParts()]), null);

        Assert.Equal("- shields: not recorded", Line(text, "- shields:"));
    }

    [Fact]
    public void Build_NoCapture_HasNoVitals()
    {
        Assert.Contains("## Vitals and Surroundings\n\nNone: no telemetry.", SessionSummary.Build(null, SessionLog()).ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_TheVitals_AreNotInABalanceChangesFieldsChangedAround()
    {
        var capture = Capture(
        [
            .. ActorParts(),
            (1, "actor.state.uec_balance", "1000"),
            (9, "actor.vitals.heart_rate", "90"),
            (10, "actor.state.uec_balance", "1500"),
        ]);

        Assert.Contains("balance +500 aUEC; on foot, ship none, armistice zone unknown, monitored space unknown; fuel hydrogen unknown, quantum unknown; no other field changed", SessionSummary.Build(capture, null), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_NothingToSummarise_Throws() =>
        Assert.Throws<InvalidDataException>(() => SessionSummary.Build(Capture(), ["no time"]));

    [Theory]
    [InlineData(0, "+00:00:00.0")]
    [InlineData(723.45, "+00:12:03.4")]
    [InlineData(-5, "-00:00:05.0")]
    [InlineData(3725, "+01:02:05.0")]
    public void Offset_FormatsTheTimeSinceTheStart(double seconds, string expected) =>
        Assert.Equal(expected, SessionSummary.Offset(TimeSpan.FromSeconds(seconds)));
}
