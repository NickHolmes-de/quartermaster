using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.Game.Telemetry;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;
using Quartermaster.Tests.Game;
using Quartermaster.Tests.Game.Telemetry;

namespace Quartermaster.Tests.Ledger;

/// <summary>The events and the install are made up.</summary>
public sealed class RecorderTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-recorder-").FullName;
    private readonly StringWriter _logText = new();
    private readonly ManualTime _time = new(T0);
    private readonly FakeGameProcess _process = new();
    private readonly Scheduler _scheduler;
    private readonly GameDetection _detection;
    private readonly LedgerWriter _writer;
    private readonly Recorder _recorder;
    private string? _version = "4.10.0.1";

    public RecorderTests()
    {
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        _scheduler = new Scheduler(new Dispatcher(log), TimeProvider.System, log);
        _detection = new GameDetection(_scheduler, new GameStateLayer(GameSignals.All, log), _process, _time, log);
        _writer = new LedgerWriter(Path, (_, _) => Task.CompletedTask, log);
        _recorder = new Recorder(_writer, _detection, _ => _version, _time, _scheduler);
        _detection.Changed += _recorder.Update;
        _detection.Start();
    }

    private string Path => System.IO.Path.Combine(_folder, LedgerFile.FileName);

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task TheGameStartsAfterTheApp_WritesGameStartWithTheChannelVersionAndBuild()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        NamesBuild();

        var records = await Written();

        var start = Assert.Single(records);
        Assert.Equal(LedgerKinds.GameStart, start.Kind);
        Assert.Equal("LIVE", start.Channel);
        Assert.Equal("4.10.0.1", start.Version);
        Assert.Equal("1234567", start.Build);
        Assert.Equal("LIVE 4.10.0.1", start.Game);
        Assert.Equal(T0.AddSeconds(5), start.Time);
    }

    [Fact]
    public async Task TheVersionCantBeRead_FallsBackToTheBuild()
    {
        _version = null;
        GameStarts(processStarted: T0.AddSeconds(2));
        NamesBuild();

        var start = Assert.Single(await Written());

        Assert.Equal("LIVE build 1234567", start.Game);
        Assert.Null(start.Version);
    }

    [Fact]
    public async Task TheBuildIsNotNamedYet_GameStartWaitsAndIsStillFirst()
    {
        _version = null;
        GameStarts(processStarted: T0.AddSeconds(2));

        Assert.Empty(await Written());

        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, T0.AddSeconds(30)));

        var records = await Written();
        Assert.Equal([LedgerKinds.GameStart, LedgerKinds.SessionStart], records.Select(record => record.Kind));
        Assert.Equal("LIVE", records[0].Game);
        Assert.Null(records[0].Build);
        Assert.Equal(T0.AddSeconds(5), records[0].Time);
    }

    [Fact]
    public async Task TheGameRunsAlready_WritesAppStart()
    {
        _time.Advance(TimeSpan.FromMinutes(10));
        GameStarts(processStarted: T0.AddMinutes(-30));

        var start = Assert.Single(await Written());

        Assert.Equal(LedgerKinds.AppStart, start.Kind);
        Assert.Null(start.Channel);
    }

    [Fact]
    public async Task ASessionOfLogLines_WritesItsPhasesWithTheLinesTimes()
    {
        GameStarts(processStarted: T0.AddSeconds(2));

        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, T0.AddSeconds(30)));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.InGame, T0.AddSeconds(50)));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.InGame, T0.AddSeconds(55)));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.LeftServer, T0.AddSeconds(900)));

        var records = await Written();

        Assert.Equal(
            [LedgerKinds.GameStart, LedgerKinds.SessionStart, LedgerKinds.SessionInGame, LedgerKinds.SessionEnd],
            records.Select(record => record.Kind));
        var session = T0.AddSeconds(30);
        Assert.Null(records[0].Session);
        Assert.All(records.Skip(1), record => Assert.Equal(session, record.Session));
        Assert.Equal(SessionEnds.Left, records[3].How);
        Assert.Equal(T0.AddSeconds(900), records[3].Time);
    }

    [Fact]
    public async Task TheGameStopsInASession_EndsItBeforeTheGameStops()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, T0.AddSeconds(30)));

        _process.Game = null;
        _time.Advance(TimeSpan.FromMinutes(5));
        _scheduler.RunDue(_time.GetUtcNow());

        var records = await Written();

        Assert.Equal(
            [LedgerKinds.GameStart, LedgerKinds.SessionStart, LedgerKinds.SessionEnd, LedgerKinds.GameStop],
            records.Select(record => record.Kind));
        Assert.Equal(SessionEnds.GameStopped, records[2].How);
        Assert.Null(records[3].Session);
        Assert.False(records[3].Quit);
    }

    [Fact]
    public async Task TheAppStops_WhileTheGameRuns_WritesAppStop()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, T0.AddSeconds(30)));

        _recorder.Stop();

        var records = await Written();
        Assert.Equal(LedgerKinds.AppStop, records[^1].Kind);
        Assert.Equal(T0.AddSeconds(30), records[^1].Session);
    }

    [Fact]
    public async Task TheAppStops_WithNoGame_WritesNothing()
    {
        _recorder.Stop();

        Assert.Empty(await Written());
    }

    [Fact]
    public async Task ALogLineBeforeTheGameRuns_IsNotWritten()
    {
        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, T0.AddSeconds(30)));

        Assert.Empty(await Written());
    }

    [Fact]
    public async Task TheAppStartsAgain_TakesUpTheOpenSessionAndWritesNothingTwice()
    {
        var run = T0.AddMinutes(-10);
        var session = run.AddSeconds(30);
        var before = new[]
        {
            new LedgerRecord { Kind = LedgerKinds.GameStart, Time = run.AddSeconds(3), Game = "LIVE 4.10.0.1" },
            new LedgerRecord { Kind = LedgerKinds.SessionStart, Time = session, Session = session },
            new LedgerRecord { Kind = LedgerKinds.SessionInGame, Time = run.AddSeconds(50), Session = session },
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = run.AddSeconds(60), Session = session },
        };
        _recorder.Resume(before);
        GameStarts(processStarted: run);

        // The log is read again from its start.
        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, session));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.InGame, run.AddSeconds(50)));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.LeftServer, run.AddSeconds(500)));

        var records = await Written();

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.SessionEnd], records.Select(record => record.Kind));
        Assert.Equal(session, records[1].Session);
        Assert.Equal(SessionEnds.Left, records[1].How);
    }

    [Fact]
    public async Task ARestart_DoesNotWriteTheLogsZoneQuantumOrShipRecordsAgain()
    {
        var run = T0.AddMinutes(-10);
        var session = run.AddSeconds(30);
        var before = new[]
        {
            new LedgerRecord { Kind = LedgerKinds.GameStart, Time = run.AddSeconds(3), Game = "LIVE 4.10.0.1" },
            new LedgerRecord { Kind = LedgerKinds.SessionStart, Time = session, Session = session },
            new LedgerRecord { Kind = LedgerKinds.ShipCalled, Time = run.AddSeconds(40), Session = session },
            new LedgerRecord { Kind = LedgerKinds.Zone, Time = run.AddSeconds(50), Session = session, Zone = Zones.Armistice },
            new LedgerRecord { Kind = LedgerKinds.Quantum, Time = run.AddSeconds(55), Session = session, State = QuantumStates.Targeted },
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = run.AddSeconds(60), Session = session },
        };
        _recorder.Resume(before);
        GameStarts(processStarted: run);

        // The log is read again from its start.
        _recorder.LogEvent(new GameLogEvent(GameLogKind.JoinedServer, session));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.ShipCalled, run.AddSeconds(40)));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.ArmisticeEntered, run.AddSeconds(50)));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.QuantumTargeted, run.AddSeconds(55), "Example Station"));
        _recorder.LogEvent(new GameLogEvent(GameLogKind.ArmisticeLeft, run.AddSeconds(500)));

        var records = await Written();

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.Zone], records.Select(record => record.Kind));
        Assert.Equal(run.AddSeconds(500), records[1].Time);
    }

    [Fact]
    public async Task ASessionOfAnEarlierRun_IsNotTakenUpByAnotherRun()
    {
        var before = new[]
        {
            new LedgerRecord { Kind = LedgerKinds.GameStart, Time = T0.AddHours(-5), Game = "LIVE 4.10.0.1" },
            new LedgerRecord { Kind = LedgerKinds.SessionStart, Time = T0.AddHours(-4), Session = T0.AddHours(-4) },
        };
        _recorder.Resume(before);
        GameStarts(processStarted: T0.AddMinutes(-10));

        _recorder.LogEvent(new GameLogEvent(GameLogKind.LeftServer, T0.AddSeconds(-30)));

        Assert.Equal([LedgerKinds.AppStart], (await Written()).Select(record => record.Kind));
    }

    [Fact]
    public async Task ASessionOfLines_WritesThePlacesAndMovesWithTheContextTheLogGives()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        NamesBuild();

        Feed(30, "[Notice] <Join PU> address[192.0.2.1] port[1000] shard[s] locationId[1] [Team_GameServices]");
        Feed(50, "Loading screen for Nyx : SC_Frontend closed after 30.00 seconds");
        Feed(60, "[Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [1], LandingArea: someone's");
        Feed(70, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered UEE Jurisdiction: \" [5] to queue.");
        Feed(80, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue.");
        Feed(90, "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered Monitored Space: \" [5] to queue.");
        Feed(100, "[Notice] <Player Selected Quantum Target - Local> x|Player has selected point Example Station as their destination, routing locally");
        Feed(110, "[Notice] <Quantum Drive Arrived - Arrived at Final Destination> x|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived");
        Feed(120, "[Notice] <SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \" [5] to queue.");
        Feed(900, "[Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" frame=1");

        var records = await Written();

        Assert.Equal(
            [
                LedgerKinds.GameStart, LedgerKinds.SessionStart, LedgerKinds.SessionInGame, LedgerKinds.ShipCalled,
                LedgerKinds.Zone, LedgerKinds.Zone, LedgerKinds.Zone, LedgerKinds.Quantum, LedgerKinds.Quantum,
                LedgerKinds.Zone, LedgerKinds.SessionEnd,
            ],
            records.Select(record => record.Kind));
        Assert.Equal("Nyx", records[2].Spawn);
        Assert.Null(records[1].At);
        Assert.Null(records[3].At);

        Assert.Equal(Zones.Jurisdiction, records[4].Zone);
        Assert.Equal("UEE", records[4].At?.Jurisdiction);
        Assert.Equal(Zones.Armistice, records[5].Zone);
        Assert.Equal("inside", records[5].At?.Armistice);
        Assert.Equal(Zones.Monitored, records[6].Zone);
        Assert.Equal("inside", records[6].At?.Monitored);

        Assert.Equal(QuantumStates.Targeted, records[7].State);
        Assert.Equal("Example Station", records[7].Destination);
        Assert.Equal("Example Station", records[7].At?.Destination);
        Assert.Equal(QuantumStates.Arrived, records[8].State);
        Assert.Null(records[8].Destination);
        Assert.Equal("Example Station", records[8].At?.Destination);

        Assert.Equal("outside", records[9].At?.Armistice);
        Assert.Equal("inside", records[9].At?.Monitored);
        Assert.Equal("UEE", records[9].At?.Jurisdiction);
        Assert.Equal(SessionEnds.Left, records[10].How);
        Assert.All(records.Skip(1), record => Assert.Equal(T0.AddSeconds(30), record.Session));
    }

    [Fact]
    public async Task ANewSession_StartsWithNoZonesAndNoDestination()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        Feed(30, "<Join PU> a");
        Feed(40, "<SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \"");
        Feed(50, "<Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\"");
        Feed(60, "<Join PU> b");
        Feed(70, "<SHUDEvent_OnNotification> Added notification \"Exited Monitored Space: \"");

        var records = await Written();

        var zone = records[^1];
        Assert.Equal(Zones.Monitored, zone.Zone);
        Assert.Equal("outside", zone.At?.Monitored);
        Assert.Null(zone.At?.Armistice);
    }

    [Fact]
    public async Task TheQuitComesFirst_EndsTheSessionAsQuitAndStopsTheGameWithQuit()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        Feed(30, "<Join PU> a");
        Feed(900, "<SystemQuit> CSystem::Quit invoked with - cause=30016, reason=Quit via console command, exitCode=0");

        _process.Game = null;
        _time.Advance(TimeSpan.FromMinutes(20));
        _scheduler.RunDue(_time.GetUtcNow());

        var records = await Written();

        Assert.Equal(SessionEnds.Quit, records.Single(record => record.Kind == LedgerKinds.SessionEnd).How);
        Assert.Equal(T0.AddSeconds(900), records.Single(record => record.Kind == LedgerKinds.SessionEnd).Time);
        Assert.True(records[^1].Quit);
    }

    [Fact]
    public async Task TheAppStartsAgain_LinesBeforeItsStartHaveNoContext()
    {
        var run = T0.AddMinutes(-10);
        var session = run.AddSeconds(30);
        _recorder.Resume(
        [
            new LedgerRecord { Kind = LedgerKinds.GameStart, Time = run.AddSeconds(3), Game = "LIVE 4.10.0.1" },
            new LedgerRecord { Kind = LedgerKinds.SessionStart, Time = session, Session = session },
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = run.AddSeconds(60), Session = session },
        ]);
        GameStarts(processStarted: run);

        Feed(-600 + 30, "<Join PU> a");
        Feed(-600 + 100, "<SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \"");
        Feed(100, "<SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \"");

        var records = await Written();

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.Zone, LedgerKinds.Zone], records.Select(record => record.Kind));
        Assert.Null(records[1].At);
        Assert.Equal("outside", records[2].At?.Armistice);
    }

    [Fact]
    public async Task LinesWithMarkerValues_LeaveNoMarkerInTheAppsLog()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        Feed(30, "[Notice] <Join PU> address[MARKER-ADDRESS] port[1] shard[MARKER-SHARD] locationId[MARKER-LOCATION]");
        Feed(40, "<SHUDEvent_OnNotification> Added notification \"Entered MARKER-JURISDICTION Jurisdiction: \"");
        Feed(50, "<CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [MARKER-VEHICLE], LandingArea: MARKER-HANDLE's");
        Feed(60, "<Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" nickname=\"MARKER-HANDLE\" playerGEID=MARKER-GEID");

        var records = await Written();

        // Of the markers, only the jurisdiction's name is kept, as the design says; no ID or handle is.
        var kept = string.Join('\n', records.Select(record => $"{record.Kind} {record.Game} {record.Spawn} {record.Zone} {record.Destination} {record.At?.Jurisdiction}"));
        Assert.Contains("MARKER-JURISDICTION", kept, StringComparison.Ordinal);
        foreach (var marker in new[] { "MARKER-ADDRESS", "MARKER-SHARD", "MARKER-LOCATION", "MARKER-VEHICLE", "MARKER-HANDLE", "MARKER-GEID" })
        {
            Assert.DoesNotContain(marker, kept, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASessionWithTelemetry_WritesTheBalanceSeatAndPowerWithTheirContext()
    {
        InSession();

        _recorder.TelemetryUp();
        _recorder.Facts(new FrameFacts("ON_FOOT", null, null, null, null), T0.AddSeconds(41));
        _recorder.Balance(new ReadingValue(125_000, T0.AddSeconds(42)));
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, true), T0.AddSeconds(50));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.72349, T0.AddSeconds(50)));
        _recorder.Balance(new ReadingValue(124_000, T0.AddSeconds(51)));
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, false), T0.AddSeconds(60));

        var records = (await Written()).Skip(2).ToList();

        Assert.Equal(
            [LedgerKinds.Telemetry, LedgerKinds.Seat, LedgerKinds.Balance, LedgerKinds.Seat, LedgerKinds.Balance, LedgerKinds.Power],
            records.Select(record => record.Kind));
        Assert.Equal(TelemetryStates.Up, records[0].State);
        Assert.Equal("ON_FOOT", records[1].At?.Seat);
        Assert.Null(records[1].At?.Ship);

        Assert.Equal(125_000, records[2].Value);
        Assert.Equal(T0.AddSeconds(42), records[2].Time);
        Assert.Equal("ON_FOOT", records[2].At?.Seat);

        Assert.Equal("SEATED", records[3].At?.Seat);
        Assert.Equal("PILOT", records[3].At?.Role);
        Assert.Equal("AEGS_Example", records[3].At?.Ship);
        Assert.Null(records[3].At?.Landed);
        Assert.True(records[3].At?.Power);

        Assert.Equal(124_000, records[4].Value);
        Assert.Equal(0.723, records[4].At?.Hydrogen);
        Assert.Null(records[4].At?.Quantum);

        Assert.Equal(T0.AddSeconds(60), records[5].Time);
        Assert.False(records[5].At?.Power);
        Assert.All(records, record => Assert.Equal(T0.AddSeconds(30), record.Session));
    }

    [Fact]
    public async Task AFuelThatHasNotBeenAboveZeroSinceTheSeat_IsLeftOutNotZero()
    {
        InSession();
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, true), T0.AddSeconds(50));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0, T0.AddSeconds(50)));
        _recorder.Fuel(GameReadings.QuantumFuel, new ReadingValue(0, T0.AddSeconds(50)));
        _recorder.Balance(new ReadingValue(1, T0.AddSeconds(51)));

        // The hydrogen is read above 0, and later goes to 0 with the power off: that 0 is kept.
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.5, T0.AddSeconds(52)));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0, T0.AddSeconds(53)));
        _recorder.Balance(new ReadingValue(2, T0.AddSeconds(54)));

        var balances = (await Written()).Where(record => record.Kind == LedgerKinds.Balance).ToList();

        Assert.Null(balances[0].At?.Hydrogen);
        Assert.Null(balances[0].At?.Quantum);
        Assert.Equal(0, balances[1].At?.Hydrogen);
        Assert.Null(balances[1].At?.Quantum);
    }

    [Fact]
    public async Task TheShipGoes_TheFuelIsReadAfreshAtTheNextSeat()
    {
        InSession();
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, true), T0.AddSeconds(50));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.5, T0.AddSeconds(50)));
        _recorder.Facts(new FrameFacts("ON_FOOT", null, null, null, null), T0.AddSeconds(60));
        _recorder.Fuel(GameReadings.HydrogenFuel, null);
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, true), T0.AddSeconds(70));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0, T0.AddSeconds(70)));
        _recorder.Balance(new ReadingValue(1, T0.AddSeconds(71)));

        var balance = (await Written()).Single(record => record.Kind == LedgerKinds.Balance);

        Assert.Null(balance.At?.Hydrogen);
    }

    [Fact]
    public async Task TheStreamGoesDown_TheShipsFieldsAreUnknownAndTheFirstBalanceAfterItIsWrittenAgain()
    {
        InSession();
        _recorder.TelemetryUp();
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, true), T0.AddSeconds(50));
        _recorder.Balance(new ReadingValue(1000, T0.AddSeconds(51)));

        _recorder.TelemetryDown();
        _recorder.Balance(null);
        _recorder.TelemetryUp();
        _recorder.Balance(new ReadingValue(1000, T0.AddSeconds(80)));

        var records = (await Written()).Skip(2).ToList();

        Assert.Equal(
            [LedgerKinds.Telemetry, LedgerKinds.Seat, LedgerKinds.Balance, LedgerKinds.Telemetry, LedgerKinds.Telemetry, LedgerKinds.Balance],
            records.Select(record => record.Kind));
        Assert.Equal(TelemetryStates.Down, records[3].State);
        Assert.Null(records[3].At?.Seat);
        Assert.Null(records[3].At?.Ship);
        Assert.Equal(1000, records[5].Value);
        Assert.Null(records[5].At?.Ship);
    }

    [Fact]
    public async Task TheStreamAnswersAgainWithNothingChanged_WritesNoSecondUp()
    {
        InSession();

        _recorder.TelemetryUp();
        _recorder.TelemetryUp();
        _recorder.TelemetryDown();
        _recorder.TelemetryDown();

        var states = (await Written()).Where(record => record.Kind == LedgerKinds.Telemetry).Select(record => record.State);
        Assert.Equal([TelemetryStates.Up, TelemetryStates.Down], states);
    }

    [Fact]
    public async Task TheGameStopsWithTheStreamUp_WritesDownBeforeTheEnd()
    {
        InSession();
        _recorder.TelemetryUp();

        _process.Game = null;
        _time.Advance(TimeSpan.FromMinutes(5));
        _scheduler.RunDue(_time.GetUtcNow());

        var kinds = (await Written()).Skip(2).Select(record => record.Kind);
        Assert.Equal([LedgerKinds.Telemetry, LedgerKinds.Telemetry, LedgerKinds.SessionEnd, LedgerKinds.GameStop], kinds);
    }

    [Fact]
    public async Task ABalanceOutsideASession_IsWrittenWithNoSessionAndNoContext()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        _recorder.Facts(new FrameFacts("ON_FOOT", null, null, null, null), T0.AddSeconds(10));

        _recorder.Balance(new ReadingValue(500, T0.AddSeconds(11)));

        var records = await Written();
        var balance = records.Single(record => record.Kind == LedgerKinds.Balance);
        Assert.Null(balance.Session);
        Assert.Null(balance.At);
        Assert.DoesNotContain(records, record => record.Kind == LedgerKinds.Seat);
    }

    [Fact]
    public async Task FactsWithNoGameRunning_WriteNothing()
    {
        _recorder.TelemetryUp();
        _recorder.Facts(new FrameFacts("SEATED", null, null, null, null), T0);
        _recorder.Balance(new ReadingValue(500, T0));

        Assert.Empty(await Written());
    }

    [Fact]
    public async Task FramesWithMarkerValues_LeaveNoMarkerInTheAppsLog()
    {
        // Wired as the background app wires it: frames into the feed, the feed's facts and the layer's readings into
        // the recorder, all logging to the same log (DATA-7).
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        var layer = new GameStateLayer(GameSignals.All, log, GameReadings.All);
        layer.Claim(GameSignals.GameStatus, SignalSource.Game);
        layer.Publish(GameSignals.GameStatus, GameSignals.Running, SignalSource.Game, _time.GetUtcNow());
        layer.GameStarted(_time.GetUtcNow());
        var feed = new TelemetryFeed(action => action(), new TelemetrySignalSource(layer, GameSignals.Effects, log), layer.Readings, _time, _recorder.Facts);
        using var balance = layer.SubscribeReading(GameReadings.Balance, _recorder.Balance);
        using var hydrogen = layer.SubscribeReading(GameReadings.HydrogenFuel, value => _recorder.Fuel(GameReadings.HydrogenFuel, value));
        InSession();
        _recorder.TelemetryUp();

        var contract = ("MARKER-TITLE", (string?)"MARKER-GIVER", 1, 3);
        feed.Frame(Frames.Schema, Frames.Play(balance: 7_654_321, ship: "MARKER-SHIP", hydrogen: 0.4321f, contract: contract));
        _time.Advance(TimeSpan.FromSeconds(1));
        feed.Frame(Frames.Schema, Frames.Play(balance: 7_654_000, ship: "MARKER-SHIP", landed: true, hydrogen: 0.4321f, contract: contract));
        _time.Advance(TimeSpan.FromSeconds(10));
        feed.Frame(Frames.Schema, Frames.Play(locomotion: Frames.OnFoot, role: null, balance: 7_653_000, ship: null));
        feed.Ended();
        _recorder.TelemetryDown();

        var records = await Written();

        // The frames reached the ledger, so the markers went through the code the log could be written from.
        Assert.Contains(records, record => record.Kind == LedgerKinds.Balance && record.Value == 7_654_321);
        Assert.Contains(records, record => record.At?.Ship == "MARKER-SHIP");
        var logged = _logText.ToString();
        Assert.DoesNotContain("MARKER", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("instance_name_made_up", logged, StringComparison.Ordinal);
        foreach (var value in new[] { "7654321", "7,654,321", "7654000", "7653000", "0.4321", "0.432" })
        {
            Assert.DoesNotContain(value, logged, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheTelemetryRecordsThemselves_CarryNoMarker()
    {
        InSession();
        _recorder.Facts(new FrameFacts("SEATED", "PILOT", "AEGS_Example", false, true), T0.AddSeconds(50));
        _recorder.Balance(new ReadingValue(777_777, T0.AddSeconds(51)));
        Directory.Delete(_folder, recursive: true);
        await File.WriteAllTextAsync(_folder, "a file where the folder should be", TestContext.Current.CancellationToken);

        try
        {
            await _writer.WriteAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(_folder);
            Directory.CreateDirectory(_folder);
        }

        Assert.True(_writer.IsFailing);
        Assert.DoesNotContain("AEGS_Example", _logText.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("777", _logText.ToString(), StringComparison.Ordinal);
    }

    private static FrameFacts Ship(bool landed, bool power = true, TrackedContract? contract = null) =>
        new("SEATED", "PILOT", "AEGS_Example", landed, power, contract);

    /// <summary>Moves the clock to the given second after <see cref="T0"/>.</summary>
    private void ClockAt(int seconds) => _time.Advance(T0.AddSeconds(seconds) - _time.GetUtcNow());

    [Fact]
    public async Task TheShipLandsAndStaysLanded_WritesALandingWithTheTimeItBegan()
    {
        InSession();
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();

        _recorder.Facts(Ship(landed: true), T0.AddSeconds(100));
        ClockAt(101);
        _recorder.Confirm();
        ClockAt(102);
        _recorder.Confirm();
        _recorder.Confirm();

        var landing = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Landing);
        Assert.Equal(T0.AddSeconds(100), landing.Time);
        Assert.True(landing.At?.Landed);
    }

    [Fact]
    public async Task TheFlickerAtTouchdown_IsNoStop()
    {
        InSession();
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();

        _recorder.Facts(Ship(landed: true), T0.AddSeconds(100));
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(100.06));
        ClockAt(110);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Landing);
    }

    [Fact]
    public async Task TheShipTakesOff_WritesALandingForTheDeparture()
    {
        InSession();
        _recorder.Facts(Ship(landed: true), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();

        _recorder.Facts(Ship(landed: false), T0.AddSeconds(200));
        ClockAt(203);
        _recorder.Confirm();

        var landing = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Landing);
        Assert.Equal(T0.AddSeconds(200), landing.Time);
        Assert.False(landing.At?.Landed);
    }

    [Fact]
    public async Task SittingDownInALandedShip_IsNoArrival()
    {
        InSession();
        _recorder.Facts(Ship(landed: true), T0.AddSeconds(50));
        ClockAt(60);
        _recorder.Confirm();

        var records = await Written();

        Assert.DoesNotContain(records, record => record.Kind == LedgerKinds.Landing);
        _recorder.Balance(new ReadingValue(1, T0.AddSeconds(61)));
        Assert.True((await Written()).Last(record => record.Kind == LedgerKinds.Balance).At?.Landed);
    }

    [Fact]
    public void TheConfirmingJob_IsOnOnlyWhileAStopOrARefillWaits()
    {
        InSession();
        Assert.False(_recorder.IsConfirming);

        _recorder.Facts(Ship(landed: true), T0.AddSeconds(50));
        Assert.True(_recorder.IsConfirming);

        ClockAt(53);
        _recorder.Confirm();
        Assert.False(_recorder.IsConfirming);
    }

    private void Landed()
    {
        _recorder.Facts(Ship(landed: true), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();
    }

    [Fact]
    public async Task AFuelRisesWhileLandedAndSettles_WritesARefillWithTheTimeOfItsLastRise()
    {
        InSession();
        Landed();
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.30, T0.AddSeconds(60)));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.33, T0.AddSeconds(61)));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.36, T0.AddSeconds(62)));

        ClockAt(66);
        _recorder.Confirm();
        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);

        ClockAt(67);
        _recorder.Confirm();
        _recorder.Confirm();

        var refill = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Fuel);
        Assert.Equal(FuelReasons.Refill, refill.Why);
        Assert.Equal(T0.AddSeconds(62), refill.Time);
        Assert.Equal(0.36, refill.At?.Hydrogen);
    }

    [Fact]
    public async Task ARiseOfLessThanTwoPercent_IsNoRefill()
    {
        InSession();
        Landed();
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.30, T0.AddSeconds(60)));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.31, T0.AddSeconds(61)));

        ClockAt(80);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);
    }

    [Fact]
    public async Task ARiseInFlight_IsNoRefill()
    {
        InSession();
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.30, T0.AddSeconds(60)));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.50, T0.AddSeconds(61)));

        ClockAt(80);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);
    }

    [Fact]
    public async Task AReadingThatComesBackWithThePower_IsNoRefill()
    {
        InSession();
        _recorder.Facts(Ship(landed: true, power: false), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0, T0.AddSeconds(60)));
        _recorder.Facts(Ship(landed: true, power: true), T0.AddSeconds(61));
        _recorder.Fuel(GameReadings.HydrogenFuel, new ReadingValue(0.8, T0.AddSeconds(61)));

        ClockAt(80);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);
    }

    [Fact]
    public async Task ARefillOfTheQuantumFuel_IsWrittenToo()
    {
        InSession();
        Landed();
        _recorder.Fuel(GameReadings.QuantumFuel, new ReadingValue(0.10, T0.AddSeconds(60)));
        _recorder.Fuel(GameReadings.QuantumFuel, new ReadingValue(0.50, T0.AddSeconds(61)));

        ClockAt(70);
        _recorder.Confirm();

        var refill = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Fuel);
        Assert.Equal(0.5, refill.At?.Quantum);
    }

    [Fact]
    public async Task ATrackedContract_IsWrittenWhenItAppearsChangesAndGoes()
    {
        InSession();
        var first = new TrackedContract("Made-up delivery", "Made-up Guild", 0, 3);
        var second = first with { Done = 1 };

        _recorder.Facts(Ship(landed: false, contract: first), T0.AddSeconds(50));
        _recorder.Facts(Ship(landed: false, contract: first), T0.AddSeconds(51));
        _recorder.Facts(Ship(landed: false, contract: second), T0.AddSeconds(60));
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(70));

        var contracts = (await Written()).Where(record => record.Kind == LedgerKinds.Contract).ToList();

        Assert.Equal(
            [ContractStates.Tracked, ContractStates.Tracked, ContractStates.Untracked],
            contracts.Select(record => record.State));
        Assert.All(contracts, record => Assert.Equal(ContractSources.Telemetry, record.Source));
        Assert.Equal("Made-up delivery", contracts[0].Title);
        Assert.Equal("Made-up Guild", contracts[0].Issuer);
        Assert.Equal(0, contracts[0].Objectives?.Done);
        Assert.Equal(3, contracts[0].Objectives?.Total);
        Assert.Equal(1, contracts[1].Objectives?.Done);
        Assert.Equal(1, contracts[2].Objectives?.Done);
        Assert.Equal("Made-up delivery", contracts[0].At?.Contract?.Title);
        Assert.Null(contracts[2].At?.Contract);
    }

    [Fact]
    public async Task NoTrackedContract_WritesNoContractRecord()
    {
        InSession();
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(50));

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Contract);
    }

    [Fact]
    public async Task TheStreamGoesDownWhileAStopWaits_NothingIsWrittenForIt()
    {
        InSession();
        _recorder.TelemetryUp();
        _recorder.Facts(Ship(landed: false), T0.AddSeconds(50));
        ClockAt(53);
        _recorder.Confirm();
        _recorder.Facts(Ship(landed: true), T0.AddSeconds(100));

        _recorder.TelemetryDown();
        ClockAt(110);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Landing);
    }

    [Fact]
    public async Task TheLog_NamesNoValue()
    {
        _writer.Add(new LedgerRecord { Kind = LedgerKinds.Balance, Time = T0, Game = "MARKER-GAME", At = new LedgerContext { Ship = "MARKER-SHIP" } });
        Directory.Delete(_folder, recursive: true);
        await File.WriteAllTextAsync(_folder, "a file where the folder should be", TestContext.Current.CancellationToken);

        try
        {
            await _writer.WriteAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(_folder);
            Directory.CreateDirectory(_folder);
        }

        Assert.True(_writer.IsFailing);
        Assert.Equal(1, _writer.Unwritten);
        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Feeds a made-up line stamped the given seconds after <see cref="T0"/>, through the parser.</summary>
    private void Feed(int seconds, string message)
    {
        var stamp = T0.AddSeconds(seconds).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        _recorder.LogEvent(GameLogParser.Parse($"<{stamp}> {message}") ?? throw new InvalidOperationException("A made-up line was not parsed."));
    }

    /// <summary>The game runs, its build is named and a session has begun at 30 s; the manual clock reads 40 s.</summary>
    private void InSession()
    {
        GameStarts(processStarted: T0.AddSeconds(2));
        NamesBuild();
        Feed(30, "<Join PU> a");
        _time.Advance(TimeSpan.FromSeconds(35));
    }

    private void NamesBuild() =>
        Feed(6, "BackupNameAttachment=\" Build(1234567) 01 Jan 26 (13 00 00)\"  -- used by backup system");

    private void GameStarts(DateTimeOffset processStarted)
    {
        _process.Game = new RunningGame(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe", processStarted);
        _time.Advance(TimeSpan.FromSeconds(5));
        _scheduler.RunDue(_time.GetUtcNow());
    }

    private async Task<IReadOnlyList<LedgerRecord>> Written()
    {
        await _writer.WriteAsync(TestContext.Current.CancellationToken);
        return (await LedgerFile.ReadAsync(Path, (_, _) => Task.CompletedTask, TestContext.Current.CancellationToken)).Records;
    }
}
