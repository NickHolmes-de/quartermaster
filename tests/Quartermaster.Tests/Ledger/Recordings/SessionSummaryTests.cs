using Quartermaster.Game.Telemetry;
using Quartermaster.Ledger.Recordings;

namespace Quartermaster.Tests.Ledger.Recordings;

/// <summary>The recordings are made up, in the shapes of docs/telemetry.md and docs/game-log.md.</summary>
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
    public void Build_ALineWhoseValuesCannotBeFound_ShowsItsKindAlone()
    {
        var log = new[] { Stamp(0) + "<Join PU> something else Madeupvalue", Stamp(1) + "<SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone" };

        var text = SessionSummary.Build(null, log);

        Assert.Contains("joined a server\n", text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("Madeupvalue", text, StringComparison.Ordinal);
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
