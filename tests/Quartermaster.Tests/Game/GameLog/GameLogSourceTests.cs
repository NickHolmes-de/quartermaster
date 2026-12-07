using System.Globalization;
using System.Text;
using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.GameState;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Tests.Game.GameLog;

/// <summary>The lines are made up, in the shapes of docs/game-log-lines.md and docs/game-log-travel.md, never taken from a real log.</summary>
public sealed class GameLogSourceTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-log-").FullName;
    private readonly StringWriter _logText = new();
    private readonly GameStateLayer _layer;
    private readonly GameLogSource _source;
    private DateTimeOffset? _startedAt = Start;
    private GameInstall? _install;

    public GameLogSourceTests()
    {
        _install = new GameInstall(_folder, "LIVE");
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        _layer = new GameStateLayer(GameSignals.All, log);
        _layer.Claim(GameSignals.GameStatus, SignalSource.Game);
        _layer.Publish(GameSignals.GameStatus, GameSignals.Running, SignalSource.Game, Start);
        _layer.GameStarted(Start);
        var scheduler = new Scheduler(new Dispatcher(log), TimeProvider.System, log);
        _source = new GameLogSource(scheduler, _layer, () => _install, () => _startedAt, log);
    }

    private string LogPath => Path.Combine(_folder, GameLogSource.FileName);

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void IsReading_WhileTheGameRuns_IsOn() => Assert.True(_source.IsReading);

    [Fact]
    public void Stop_ReadsTheLogOnceMoreAndTurnsTheJobOff()
    {
        Write(At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"));

        _source.Stop();

        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));
        Assert.False(_source.IsReading);
    }

    [Fact]
    public void Stop_AFinalLineWithoutALineEnd_IsHandedOut()
    {
        File.AppendAllText(LogPath, At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"));
        _source.Read();
        Assert.Equal(GameSignals.Running, Shown(GameSignals.GameStatus));

        _source.Stop();

        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));
    }

    [Fact]
    public void Counts_ANewLogTheReaderFinds_KeepTheDropped()
    {
        File.WriteAllBytes(LogPath, [.. Encoding.UTF8.GetBytes(At(1, "<Other> a line long enough to be the head") + "\r\n"), 0xFF, (byte)'\n']);
        _source.Read();
        Assert.Equal(1, _source.Counts.Dropped);

        // The game writes a new log in the same run, which the reader finds by its changed head.
        File.WriteAllText(LogPath, At(2, "<Other> new") + "\r\n");
        _source.Read();

        Assert.Equal(1, _source.Counts.Dropped);
    }

    [Fact]
    public void Counts_ANewLogAfterTheStop_AreNeverNegative()
    {
        File.WriteAllBytes(LogPath, [.. Encoding.UTF8.GetBytes(At(1, "<Other> a line long enough to be the head") + "\r\n"), 0xFF, (byte)'\n']);
        _source.Stop();

        File.WriteAllText(LogPath, At(2, "<Other> new") + "\r\n");
        _source.Read();

        Assert.Equal(0, _source.Counts.Dropped);
    }

    [Fact]
    public void IsReading_TheGameIsAbsent_IsOff()
    {
        _startedAt = null;

        _source.Update();

        Assert.False(_source.IsReading);
    }

    [Fact]
    public void IsReading_NoFolderIsKnown_IsOff()
    {
        _install = null;

        _source.Update();

        Assert.False(_source.IsReading);
    }

    [Fact]
    public void Read_ThePhaseOfTheGame_IsShownOnGameStatus()
    {
        Write(At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"));
        _source.Read();
        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));

        Write(At(2, "Loading screen for Frontend_Main : SC_Frontend closed after 1.50 seconds"));
        _source.Read();
        Assert.Equal(GameSignals.Menu, Shown(GameSignals.GameStatus));

        Write(At(3, "[Notice] <Join PU> address[192.0.2.1] port[1] shard[s] locationId[1]"));
        _source.Read();
        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));

        Write(At(4, "Loading screen for Nyx : SC_Frontend closed after 30.00 seconds"));
        _source.Read();
        Assert.Equal(GameSignals.InGame, Shown(GameSignals.GameStatus));

        Write(At(5, "[Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\""));
        _source.Read();
        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));
    }

    [Fact]
    public void Read_ALineOlderThanTheGamesStart_BelongsToAnEarlierRun()
    {
        File.WriteAllText(LogPath, string.Empty);
        Write(Line(Start - TimeSpan.FromMinutes(5), "Loading screen for Nyx : SC_Frontend closed after 1 seconds"));
        Write(At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"));

        _source.Read();

        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));
    }

    [Fact]
    public void Read_TheZones_AreUnknownAtEachJoinAndSetByTheirNotifications()
    {
        Write(At(1, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered Monitored Space: \" [5] to queue."));
        Write(At(2, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue."));
        _source.Read();
        Assert.Equal(GameSignals.Inside, Shown(GameSignals.MonitoredSpace));
        Assert.Equal(GameSignals.Inside, Shown(GameSignals.Armistice));

        Write(At(3, "[Notice] <SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \" [5] to queue."));
        Write(At(4, "[Notice] <SHUDEvent_OnNotification> Added notification \"Exited Monitored Space: \" [5] to queue."));
        _source.Read();
        Assert.Equal(GameSignals.Outside, Shown(GameSignals.MonitoredSpace));
        Assert.Equal(GameSignals.Outside, Shown(GameSignals.Armistice));

        Write(At(5, "[Notice] <Join PU> address[192.0.2.1] port[1] shard[s] locationId[1]"));
        _source.Read();
        Assert.Null(Shown(GameSignals.MonitoredSpace));
        Assert.Null(Shown(GameSignals.Armistice));
    }

    [Fact]
    public void Read_QuantumTravel_IsTargetedUntilItArrives()
    {
        Write(At(1, "[Notice] <Player Selected Quantum Target - Local> [ItemNavigation] | NOT AUTH | SHIP_1[1]|x|Player has selected point somewhere as their destination"));
        _source.Read();
        Assert.Equal(GameSignals.Targeted, Shown(GameSignals.QuantumDrive));

        Write(At(2, "[Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation] | NOT AUTH | SHIP_1[1]|x|arrived"));
        _source.Read();
        Assert.Equal(GameSignals.Idle, Shown(GameSignals.QuantumDrive));
    }

    [Fact]
    public void Read_ACalledShip_SetsTheShipsSignalsToTheirStartState()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(1));
        _layer.Publish(GameSignals.Lights, "on", SignalSource.Assumed, Start + TimeSpan.FromSeconds(1));
        Write(At(2, ShipCalled));

        _source.Read();

        Assert.Equal("down", Shown(GameSignals.LandingGear));
        Assert.Equal("off", Shown(GameSignals.Lights));
        Assert.Equal(SignalSource.Assumed, _layer.Value(GameSignals.LandingGear)?.Source);
    }

    [Fact]
    public void Read_ACalledShip_LeavesAPressThatCameAfterItsLine()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(5));
        Write(At(2, ShipCalled));

        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
    }

    [Fact]
    public void Read_ASignalTelemetryClaims_IsLeftToIt()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Telemetry, Start + TimeSpan.FromSeconds(1));
        _layer.Claim(GameSignals.LandingGear, SignalSource.Telemetry);
        Write(At(2, ShipCalled));

        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
    }

    [Fact]
    public void Read_ARespawnAfterADeath_MakesTheShipsSignalsUnknown()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(1));
        Write(At(5, Died));
        Write(At(10, Unbound));
        Write(At(15, Spawned));

        _source.Read();

        Assert.Null(Shown(GameSignals.LandingGear));
        var logged = _logText.ToString();
        Assert.Contains("Game.log shows a death", logged, StringComparison.Ordinal);
        Assert.Contains("Game.log shows a respawn, so the ship's signals are unknown", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("batch", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("Emergency", logged, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_AnUnbindAndASpawnWithNoDeath_IsNoRespawn()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(1));
        Write(At(10, Unbound));
        Write(At(15, Spawned));

        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
        Assert.Contains("Game.log shows an unbind and a spawn with no death before them, so no respawn", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ASecondPairAfterOneRespawn_IsNoRespawn()
    {
        Write(At(5, Died));
        Write(At(10, Unbound));
        Write(At(15, Spawned));
        _source.Read();
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(20));

        Write(At(30, Unbound));
        Write(At(35, Spawned));
        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
    }

    [Fact]
    public void Read_ADeathOnAnEarlierServer_MakesNoRespawnOnTheNext()
    {
        Write(At(5, Died));
        Write(At(8, "[Notice] <Join PU> address[192.0.2.1] port[1] shard[s] locationId[1]"));
        _source.Read();
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(9));

        Write(At(10, Unbound));
        Write(At(15, Spawned));
        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
    }

    [Fact]
    public void Read_ASpawnWithNoUnbind_IsNoRespawn()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(1));
        Write(At(10, "[CSessionManager::OnClientSpawned] Spawned!"));

        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
        Assert.DoesNotContain("respawn", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Stop_CountsTheZoneCrossingsAmongTheEvents()
    {
        Write(
            At(1, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue."),
            At(2, "[Notice] <SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \" [5] to queue."),
            At(3, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered UEE Jurisdiction: \" [5] to queue."),
            At(4, "[CGlobalGameUI::OpenLoadingScreen] Started"));
        _source.Read();

        Assert.Equal(new GameLogCounts(4, 4, 0, 0, 0, ZoneCrossings: 3), _source.Counts);
        _source.Stop();

        var logged = _logText.ToString();
        Assert.Contains("with 3 zone crossings among the events", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("UEE", logged, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ASpawnLongAfterTheUnbind_IsNoRespawn()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(1));
        Write(At(5, Died));
        Write(At(10, Unbound));
        Write(At(60, Spawned));

        _source.Read();

        Assert.Equal("up", Shown(GameSignals.LandingGear));
    }

    [Fact]
    public void Read_LinesWrittenBeforeTheRead_TakeTheTimeOfEachLine()
    {
        Write(At(2, "[CGlobalGameUI::OpenLoadingScreen] Started"));
        Write(At(8, "Loading screen for Nyx : SC_Frontend closed after 6 seconds"));
        Write(At(9, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue."));
        // A press at second 5 is older than the log's second 8 but newer than its second 4.
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Assumed, Start + TimeSpan.FromSeconds(5));
        Write(At(4, ShipCalled));

        _source.Read();

        Assert.Equal(GameSignals.InGame, Shown(GameSignals.GameStatus));
        Assert.Equal(GameSignals.Inside, Shown(GameSignals.Armistice));
        Assert.Equal("up", Shown(GameSignals.LandingGear));
        Assert.Equal(Start + TimeSpan.FromSeconds(8), _layer.Value(GameSignals.GameStatus)?.Time);
    }

    [Fact]
    public void Read_ALogStartedAfresh_AtTheGamesNextStart_IsPickedUp()
    {
        Write(At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"));
        Write(At(2, "Loading screen for Nyx : SC_Frontend closed after 1 seconds"));
        _source.Read();
        Assert.Equal(GameSignals.InGame, Shown(GameSignals.GameStatus));

        // The game stops, and starts again; its new log is shorter than the offset.
        _startedAt = null;
        _source.Update();
        _startedAt = Start + TimeSpan.FromHours(1);
        _source.Update();
        File.WriteAllText(LogPath, Line(_startedAt.Value + TimeSpan.FromSeconds(1), "[CGlobalGameUI::OpenLoadingScreen] Started") + "\r\n");

        _source.Read();

        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));
    }

    [Fact]
    public void Read_ANewRunThatLeavesTheOldLogInPlace_IgnoresItsLines()
    {
        Write(At(1, "Loading screen for Nyx : SC_Frontend closed after 1 seconds"));
        _startedAt = Start + TimeSpan.FromHours(1);
        _source.Update();

        _source.Read();

        Assert.Equal(GameSignals.Running, Shown(GameSignals.GameStatus));
    }

    [Fact]
    public void Read_ALogThatIsNotThereYet_ReadsNothingAndWarnsOfNothing()
    {
        _source.Read();

        Assert.Equal(GameSignals.Running, Shown(GameSignals.GameStatus));
        Assert.Equal(string.Empty, _logText.ToString());
    }

    [Fact]
    public void Stop_LogsHowManyLinesWereOfNoKnownKindAsCountsOnly()
    {
        Write(
            At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"),
            At(2, "<MarkerKind> a line of no known kind with MarkerValue"),
            At(3, "<MarkerKind> another"),
            "a line without a time, MarkerText");
        _source.Read();

        Assert.Equal(new GameLogCounts(4, 1, 2, 1, 0), _source.Counts);
        _source.Stop();

        var logged = _logText.ToString();
        Assert.Contains("Game.log gave 4 lines: 1 events, 2 lines of no known kind, 1 without a time, and 0 dropped", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("Marker", logged, StringComparison.Ordinal);
        Assert.Equal(new GameLogCounts(0, 0, 0, 0, 0), _source.Counts);
    }

    private const string ShopRequest =
        "[Notice] <CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[1] shopId[2] shopName[Example_Shop] kioskId[3] client_price[10.000000] itemClassGUID[0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b] itemName[example_item] quantity[1]";

    private const string ShopSuccess =
        "[Notice] <CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[1] shopId[2] shopName[Example_Shop] kioskId[3] kioskState[Open] result[Success] type[Buying]";

    [Fact]
    public void Read_APurchasesRequestAndAnswer_CountAsEventsAndRaiseOnePurchase()
    {
        var raised = new List<GameLogEvent>();
        _source.EventRead += raised.Add;
        Write(At(1, ShopRequest), At(2, ShopSuccess));

        _source.Read();

        Assert.Equal(GameLogKind.Purchased, Assert.Single(raised).Kind);
        Assert.Equal(new GameLogCounts(2, 2, 0, 0, 0), _source.Counts);
    }

    [Fact]
    public void Read_ThePlayersIdAndAShipDestroyed_NeverReachTheAppsLog()
    {
        var raised = new List<GameLogEvent>();
        _source.EventRead += raised.Add;
        Write(
            At(1, "[Notice] <AccountLoginCharacterStatus_Character> Character: createdAt 1 - updatedAt 2 - geid 200000000123 - accountId 3 - name MarkerHandle - state STATE_CURRENT"),
            At(2, "[Notice] <Vehicle Destroyed> Vehicle 'MarkerShip_1' [1] class 'MarkerClass' (owner player [200000000123], driver [200000000123]) destroyed: reason [Combat] level [0] -> [2] flags [0] killer 'MarkerKiller' [200000000456] authority [1]"),
            At(3, "[Notice] <SHUDEvent_OnNotification> Added notification \"Bleeding: MarkerText\" [5] to queue."));

        _source.Read();
        _source.Stop();

        Assert.Equal([GameLogKind.ShipLost, GameLogKind.Bleeding], raised.Select(found => found.Kind));
        var logged = _logText.ToString();
        Assert.DoesNotContain("Marker", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("200000000", logged, StringComparison.Ordinal);
    }

    [Fact]
    public void Update_ANewRunOfTheGame_ForgetsARequestHeld_AndHoldsNoneOfTheOldLog()
    {
        var raised = new List<GameLogEvent>();
        _source.EventRead += raised.Add;
        Write(At(1, ShopRequest));
        _source.Read();

        _startedAt = Start + TimeSpan.FromSeconds(2);
        _source.Update();
        Write(At(3, ShopSuccess));
        _source.Read();

        Assert.Empty(raised);
    }

    [Fact]
    public void Update_ANewRunOfTheGame_LogsTheLastRunsCountsAndStartsAfresh()
    {
        Write(At(1, "<Other> no known kind"));
        _source.Read();

        _startedAt = Start.AddHours(1);
        _source.Update();

        Assert.Contains("Game.log gave 1 lines: 0 events, 1 lines of no known kind", _logText.ToString(), StringComparison.Ordinal);
        Assert.Equal(new GameLogCounts(0, 0, 0, 0, 0), _source.Counts);
    }

    [Fact]
    public void Read_ASubscriberThatThrows_StillGetsEveryLineOnce()
    {
        var seen = new List<GameLogKind>();
        _source.EventRead += found =>
        {
            seen.Add(found.Kind);
            if (seen.Count == 1)
            {
                throw new IOException("a subscriber's own failure");
            }
        };
        Write(
            At(1, "[CGlobalGameUI::OpenLoadingScreen] Started"),
            At(2, "Loading screen for Frontend_Main : SC_Frontend closed after 1.50 seconds"),
            At(3, "Loading screen for Nyx : SC_Frontend closed after 30.00 seconds"));

        _source.Read();
        _source.Read();

        Assert.Equal([GameLogKind.LoadingScreenOpened, GameLogKind.MenuReady, GameLogKind.InGame], seen);
        Assert.Equal(GameSignals.InGame, Shown(GameSignals.GameStatus));
        var logged = _logText.ToString();
        Assert.Contains("A subscriber to Game.log's events failed: IOException", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("can't be read", logged, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ALayerSubscriberThatThrows_LeavesTheNextLines()
    {
        var seen = new List<GameLogKind>();
        _source.EventRead += found => seen.Add(found.Kind);
        _layer.Subscribe(GameSignals.QuantumDrive, value =>
        {
            if (value is not null)
            {
                throw new InvalidOperationException("a failure");
            }
        });
        Write(
            At(1, "[Notice] <Player Selected Quantum Target - Local> [ItemNavigation] | NOT AUTH | SHIP_1[1]|x|Player has selected point somewhere as their destination"),
            At(2, "[CGlobalGameUI::OpenLoadingScreen] Started"));

        _source.Read();

        Assert.Equal([GameLogKind.QuantumTargeted, GameLogKind.LoadingScreenOpened], seen);
        Assert.Equal(GameSignals.Loading, Shown(GameSignals.GameStatus));
    }

    [Fact]
    public void Read_NeverCopiesALineToTheAppsLog()
    {
        Write(At(1, "[Notice] <Join PU> address[192.0.2.77] port[1] shard[MarkerShard] locationId[1] nickname=\"MarkerHandle\""));

        _source.Read();

        var logged = _logText.ToString();
        Assert.DoesNotContain("MarkerHandle", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("MarkerShard", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("192.0.2.77", logged, StringComparison.Ordinal);
    }

    private const string ShipCalled =
        "[Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [1], LandingArea: someone's";

    private const string Died =
        "[Notice] <SHUDEvent_OnNotification> Added notification \"Standby, Local Emergency Services Are En Route: \" [5] to queue.";

    private const string Unbound = "[Notice] <Recv Unbind Batch Add Player> Unbind Batch Add sent for player in batch 3";

    private const string Spawned = "[CSessionManager::OnClientSpawned] Spawned!";

    private static string Line(DateTimeOffset time, string message) =>
        $"<{time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture)}Z> {message}";

    /// <summary>A line <paramref name="seconds"/> after the game's start.</summary>
    private static string At(int seconds, string message) => Line(Start + TimeSpan.FromSeconds(seconds), message);

    private string? Shown(string id) => _layer.Value(id)?.State;

    private void Write(params string[] lines) => File.AppendAllText(LogPath, string.Concat(lines.Select(line => line + "\r\n")));
}
