using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;
using Quartermaster.Tests.Game;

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
        _recorder = new Recorder(_writer, _detection, _ => _version, _time);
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
