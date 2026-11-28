using Quartermaster.Game.GameLog;

namespace Quartermaster.Tests.Game.GameLog;

/// <summary>The lines are made up, in the shapes of docs/game-log.md, never taken from a real log.</summary>
public class GameLogParserTests
{
    private const string Stamp = "<2026-01-01T12:00:00.250Z>";

    private static readonly DateTimeOffset Time = new(2026, 1, 1, 12, 0, 0, 250, TimeSpan.Zero);

    /// <summary>Made-up lines in the shapes of docs/game-log.md, with the event each means.</summary>
    public static TheoryData<string, int> Lines() => new()
    {
        { "[CGlobalGameUI::OpenLoadingScreen] Started", (int)GameLogKind.LoadingScreenOpened },
        { "Loading screen for Frontend_Main : SC_Frontend closed after 1.50 seconds", (int)GameLogKind.MenuReady },
        { "Loading screen for Nyx : SC_Frontend closed after 30.00 seconds", (int)GameLogKind.InGame },
        { "Loading screen for pu : SC_Default closed after 12.00 seconds", (int)GameLogKind.InGame },
        { "[Notice] <Join PU> address[192.0.2.1] port[1000] shard[shard_x] locationId[1] [Team_GameServices][GIM][Matchmaking]", (int)GameLogKind.JoinedServer },
        { "[Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" frame=1 [Team_Network]", (int)GameLogKind.LeftServer },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue.", (int)GameLogKind.ArmisticeEntered },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \" [5] to queue.", (int)GameLogKind.ArmisticeLeft },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered Monitored Space: \" [5] to queue.", (int)GameLogKind.MonitoredSpaceEntered },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Exited Monitored Space: \" [5] to queue.", (int)GameLogKind.MonitoredSpaceLeft },
        { "[Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [1], LandingArea: someone's", (int)GameLogKind.ShipCalled },
        { "[Notice] <Player Selected Quantum Target - Local> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point somewhere as their destination", (int)GameLogKind.QuantumTargeted },
        { "[Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived", (int)GameLogKind.QuantumArrived },
        { "[Notice] <Recv Unbind Batch Add Player> Unbind Batch Add sent for player in batch 3 [Team_Network]", (int)GameLogKind.PlayerUnbound },
        { "[CSessionManager::OnClientSpawned] Spawned!", (int)GameLogKind.ClientSpawned },
    };

    /// <summary>Lines that look useful and are not (docs/game-log.md "Lines Not to Parse"), or that must not match.</summary>
    public static TheoryData<string> Ignored() => new()
    {
        "[Notice] <UpdateNotificationItem> Added notification \"Entering Armistice Zone - Combat Prohibited: \" Next",
        "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered UEE Jurisdiction: \" [5] to queue.",
        "[Notice] <SHUDEvent_OnNotification> Added notification \"Hangar Request Completed: \" [3] to queue.",
        "[Notice] <Channel Disconnected> cause=30010 reason=\"Nub destroyed\" gamerules=\"SC_Frontend\"",
        "[Notice] <SystemQuit> CSystem::Quit invoked with - cause=30016, reason=Quit via console command, exitCode=0",
        "[Notice] <Local Route Guard - Server Rerouted> something",
        "[Notice] <Adding non kept item [CSCActorCorpseUtils::Foo]> something",
        "Large Hangar [Team_GameServices][ASOP]",
        string.Empty,
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void Parse_ALineWorthParsing_GivesItsEventAndTime(string message, int kind)
    {
        var parsed = GameLogParser.Parse($"{Stamp} {message}");

        Assert.Equal(new GameLogEvent((GameLogKind)kind, Time), parsed);
    }

    [Theory]
    [MemberData(nameof(Ignored))]
    public void Parse_ALineOfNoUse_GivesNothing(string message) =>
        Assert.Null(GameLogParser.Parse($"{Stamp} {message}"));

    [Theory]
    [InlineData("[CSessionManager::OnClientSpawned] Spawned!")]
    [InlineData("<not a time> [CSessionManager::OnClientSpawned] Spawned!")]
    [InlineData("<2026-01-01T12:00:00.250Z")]
    [InlineData("")]
    public void Parse_ALineWithNoTime_GivesNothing(string line) => Assert.Null(GameLogParser.Parse(line));

    [Fact]
    public void Parse_AMessageThatCamePastItsTeamSuffix_StillMatches()
    {
        var parsed = GameLogParser.Parse($"{Stamp} [Notice] <Join PU> a new field first [Team_A][Team_B] and more");

        Assert.Equal(GameLogKind.JoinedServer, parsed?.Kind);
    }
}
