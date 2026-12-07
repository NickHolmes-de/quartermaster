using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Tests.Ledger;

/// <summary>
/// The recorder is fed cases of its input, with no log, feed or detection (ADR 0010). The events are made up.
/// </summary>
public sealed class RecorderTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-recorder-").FullName;
    private readonly StringWriter _logText = new();
    private readonly ManualTime _time = new(T0);
    private readonly LedgerWriter _writer;
    private readonly Recorder _recorder;
    private string? _version = "4.10.0.1";

    public RecorderTests()
    {
        // The log's clock stays at T0, so that no line's time can hold a marker a test looks for, such as 777.
        var log = new AppLog(_logText, new ManualTime(T0), profile: null);
        var scheduler = new Scheduler(new Dispatcher(log), TimeProvider.System, log);
        _writer = new LedgerWriter(Path, (_, _) => Task.CompletedTask, log);
        _recorder = new Recorder(_writer, _time, scheduler, log);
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
        GameStarts(processStarted: At(2));
        NamesBuild();

        var records = await Written();

        var start = Assert.Single(records);
        Assert.Equal(LedgerKinds.GameStart, start.Kind);
        Assert.Equal("LIVE", start.Channel);
        Assert.Equal("4.10.0.1", start.Version);
        Assert.Equal("1234567", start.Build);
        Assert.Equal("LIVE 4.10.0.1", start.Game);
        Assert.Equal(At(5), start.Time);
    }

    [Fact]
    public async Task TheVersionCantBeRead_FallsBackToTheBuild()
    {
        _version = null;
        GameStarts(processStarted: At(2));
        NamesBuild();

        var start = Assert.Single(await Written());

        Assert.Equal("LIVE build 1234567", start.Game);
        Assert.Null(start.Version);
    }

    [Fact]
    public async Task TheBuildIsNotNamedYet_GameStartWaitsAndIsStillFirst()
    {
        _version = null;
        GameStarts(processStarted: At(2));

        Assert.Empty(await Written());

        Take(new ServerJoined(At(30)));

        var records = await Written();
        Assert.Equal([LedgerKinds.GameStart, LedgerKinds.SessionStart], records.Select(record => record.Kind));
        Assert.Equal("LIVE", records[0].Game);
        Assert.Null(records[0].Build);
        Assert.Equal(At(5), records[0].Time);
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
    public async Task TheGameStartsAgainWhileRunning_WritesNoSecondStart()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new GameStarted(At(2), "LIVE", _version));

        Assert.Single(await Written());
    }

    [Fact]
    public async Task ASessionOfPhases_WritesThemWithTheirTimes()
    {
        GameStarts(processStarted: At(2));

        Take(new ServerJoined(At(30)));
        Take(new InUniverse(At(50)));
        Take(new InUniverse(At(55)));
        Take(new ServerLeft(At(900)));

        var records = await Written();

        Assert.Equal(
            [LedgerKinds.GameStart, LedgerKinds.SessionStart, LedgerKinds.SessionInGame, LedgerKinds.SessionEnd],
            records.Select(record => record.Kind));
        var session = At(30);
        Assert.Null(records[0].Session);
        Assert.All(records.Skip(1), record => Assert.Equal(session, record.Session));
        Assert.Equal(SessionEnds.Left, records[3].How);
        Assert.Equal(At(900), records[3].Time);
    }

    [Fact]
    public async Task TheGameStopsInASession_EndsItBeforeTheGameStops()
    {
        GameStarts(processStarted: At(2));
        Take(new ServerJoined(At(30)));

        GameStops(after: TimeSpan.FromMinutes(5));

        var records = await Written();

        Assert.Equal(
            [LedgerKinds.GameStart, LedgerKinds.SessionStart, LedgerKinds.SessionEnd, LedgerKinds.GameStop],
            records.Select(record => record.Kind));
        Assert.Equal(SessionEnds.GameStopped, records[2].How);
        Assert.Null(records[3].Session);
        Assert.False(records[3].Quit);
    }

    [Fact]
    public async Task TheGameStopsWhenItIsNotRunning_WritesNothing()
    {
        Take(new GameStopped());

        Assert.Empty(await Written());
    }

    [Fact]
    public async Task TheAppStops_WhileTheGameRuns_WritesAppStop()
    {
        GameStarts(processStarted: At(2));
        Take(new ServerJoined(At(30)));

        _recorder.Stop();

        var records = await Written();
        Assert.Equal(LedgerKinds.AppStop, records[^1].Kind);
        Assert.Equal(At(30), records[^1].Session);
    }

    [Fact]
    public async Task TheAppStops_InputAfterIt_IsNotTaken()
    {
        GameStarts(processStarted: At(2));
        Take(new ServerJoined(At(30)));
        Take(new StreamChanged(Up: true));

        _recorder.Stop();
        Take(new StreamChanged(Up: false));
        Take(new ServerLeft(At(40)));
        _recorder.Stop();

        var records = await Written();
        Assert.Equal(LedgerKinds.AppStop, records[^1].Kind);
        Assert.Single(records, record => record.Kind == LedgerKinds.AppStop);
    }

    [Fact]
    public async Task TheAppStops_WithNoGame_WritesNothing()
    {
        _recorder.Stop();

        Assert.Empty(await Written());
    }

    [Fact]
    public async Task APhaseBeforeTheGameRuns_IsNotWritten()
    {
        Take(new ServerJoined(At(30)));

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
        Take(new ServerJoined(session));
        Take(new InUniverse(run.AddSeconds(50)));
        Take(new ServerLeft(run.AddSeconds(500)));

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
        Take(new ServerJoined(session));
        Take(new ShipCalled(run.AddSeconds(40)));
        Take(new ArmisticeCrossed(Inside: true, run.AddSeconds(50)));
        Take(new QuantumTargeted(run.AddSeconds(55), "Example Station"));
        Take(new ArmisticeCrossed(Inside: false, run.AddSeconds(500)));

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

        Take(new ServerLeft(At(-30)));

        Assert.Equal([LedgerKinds.AppStart], (await Written()).Select(record => record.Kind));
    }

    [Fact]
    public async Task ASession_WritesThePlacesAndMovesWithTheContextTheLogGives()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();

        Take(new ServerJoined(At(30)));
        Take(new InUniverse(At(50), "Nyx"));
        Take(new ShipCalled(At(60)));
        Take(new JurisdictionEntered(At(70), "UEE"));
        Take(new ArmisticeCrossed(Inside: true, At(80)));
        Take(new MonitoredCrossed(Inside: true, At(90)));
        Take(new QuantumTargeted(At(100), "Example Station"));
        Take(new QuantumArrived(At(110)));
        Take(new ArmisticeCrossed(Inside: false, At(120)));
        Take(new ServerLeft(At(900)));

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
        Assert.All(records.Skip(1), record => Assert.Equal(At(30), record.Session));
    }

    [Fact]
    public async Task ATargetAndItsRouteLine_WriteTheTargetWithTheRoutesStart()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new ServerJoined(At(30)));
        Take(new QuantumTargeted(At(100), "Example Station"));
        Take(new RouteCalculated(At(100), "Example City"));
        Take(new QuantumArrived(At(200)));

        var records = await Written();

        var quantum = records.Where(record => record.Kind == LedgerKinds.Quantum).ToList();
        Assert.Equal([QuantumStates.Targeted, QuantumStates.Arrived], quantum.Select(record => record.State));
        Assert.Equal("Example City", quantum[0].At?.Start);
        Assert.Equal("Example Station", quantum[0].At?.Destination);
        Assert.Equal(At(30), quantum[0].Session);

        // Only the target record holds a start.
        Assert.Null(quantum[1].At?.Start);
    }

    [Fact]
    public async Task ARouteLineJustBeforeItsTargetLine_GivesTheTargetItsStart()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new ServerJoined(At(30)));
        Take(new RouteCalculated(At(100), "Example City"));
        Take(new QuantumTargeted(At(100), "Example Station"));

        var target = Assert.Single(await Written(), record => record.State == QuantumStates.Targeted);

        Assert.Equal("Example City", target.At?.Start);
    }

    [Fact]
    public async Task ATargetWithNoRouteLine_IsWrittenWithNoStartAtTheNextLineOrTheAppsStop()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new ServerJoined(At(30)));
        Take(new QuantumTargeted(At(100), "Example Station"));
        Take(new ArmisticeCrossed(Inside: true, At(110)));

        // A route line after another line names no target's start.
        Take(new RouteCalculated(At(120), "Example City"));
        Take(new QuantumTargeted(At(130), "Example Outpost"));
        _recorder.Stop();

        var records = await Written();

        var targets = records.Where(record => record.State == QuantumStates.Targeted).ToList();
        Assert.Equal(["Example Station", "Example Outpost"], targets.Select(record => record.Destination));
        Assert.All(targets, record => Assert.Null(record.At?.Start));
        Assert.Equal(LedgerKinds.AppStop, records[^1].Kind);
    }

    [Fact]
    public async Task ANewSession_StartsWithNoZonesAndNoDestination()
    {
        GameStarts(processStarted: At(2));
        Take(new ServerJoined(At(30)));
        Take(new ArmisticeCrossed(Inside: true, At(40)));
        Take(new ServerLeft(At(50)));
        Take(new ServerJoined(At(60)));
        Take(new MonitoredCrossed(Inside: false, At(70)));

        var records = await Written();

        var zone = records[^1];
        Assert.Equal(Zones.Monitored, zone.Zone);
        Assert.Equal("outside", zone.At?.Monitored);
        Assert.Null(zone.At?.Armistice);
    }

    [Fact]
    public async Task TheQuitComesFirst_EndsTheSessionAsQuitAndStopsTheGameWithQuit()
    {
        GameStarts(processStarted: At(2));
        Take(new ServerJoined(At(30)));
        Take(new GameQuit(At(900)));

        GameStops(after: TimeSpan.FromMinutes(20));

        var records = await Written();

        Assert.Equal(SessionEnds.Quit, records.Single(record => record.Kind == LedgerKinds.SessionEnd).How);
        Assert.Equal(At(900), records.Single(record => record.Kind == LedgerKinds.SessionEnd).Time);
        Assert.True(records[^1].Quit);
    }

    [Fact]
    public async Task TheAppStartsAgain_PhasesBeforeItsStartHaveNoContext()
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

        Take(new ServerJoined(At(-600 + 30)));
        Take(new ArmisticeCrossed(Inside: true, At(-600 + 100)));
        Take(new ArmisticeCrossed(Inside: false, At(100)));

        var records = await Written();

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.Zone, LedgerKinds.Zone], records.Select(record => record.Kind));
        Assert.Null(records[1].At);
        Assert.Equal("outside", records[2].At?.Armistice);
    }

    [Fact]
    public async Task ASessionWithTelemetry_WritesTheBalanceSeatAndPowerWithTheirContext()
    {
        InSession();

        Take(new StreamChanged(Up: true));
        Take(new ShipFacts("ON_FOOT", null, null, null, null, At(41)));
        Take(Balance(125_000, 42));
        Take(new ShipFacts("SEATED", "PILOT", "AEGS_Example", false, true, At(50)));
        Take(Hydrogen(0.72349, 50));
        Take(Balance(124_000, 51));
        Take(new ShipFacts("SEATED", "PILOT", "AEGS_Example", false, false, At(60)));

        var records = (await Written()).Skip(2).ToList();

        Assert.Equal(
            [LedgerKinds.Telemetry, LedgerKinds.Seat, LedgerKinds.Balance, LedgerKinds.Seat, LedgerKinds.Balance, LedgerKinds.Power],
            records.Select(record => record.Kind));
        Assert.Equal(TelemetryStates.Up, records[0].State);
        Assert.Equal("ON_FOOT", records[1].At?.Seat);
        Assert.Null(records[1].At?.Ship);

        Assert.Equal(125_000, records[2].Value);
        Assert.Equal(At(42), records[2].Time);
        Assert.Equal("ON_FOOT", records[2].At?.Seat);

        Assert.Equal("SEATED", records[3].At?.Seat);
        Assert.Equal("PILOT", records[3].At?.Role);
        Assert.Equal("AEGS_Example", records[3].At?.Ship);
        Assert.Null(records[3].At?.Landed);
        Assert.True(records[3].At?.Power);

        Assert.Equal(124_000, records[4].Value);
        Assert.Equal(0.723, records[4].At?.Hydrogen);
        Assert.Null(records[4].At?.Quantum);

        Assert.Equal(At(60), records[5].Time);
        Assert.False(records[5].At?.Power);
        Assert.All(records, record => Assert.Equal(At(30), record.Session));
    }

    [Fact]
    public async Task AFuelThatHasNotBeenAboveZeroSinceTheSeat_IsLeftOutNotZero()
    {
        InSession();
        Take(Ship(landed: false, at: 50));
        Take(Hydrogen(0, 50));
        Take(Quantum(0, 50));
        Take(Balance(1, 51));

        // The hydrogen is read above 0, and later goes to 0 with the power off: that 0 is kept.
        Take(Hydrogen(0.5, 52));
        Take(Hydrogen(0, 53));
        Take(Balance(2, 54));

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
        Take(Ship(landed: false, at: 50));
        Take(Hydrogen(0.5, 50));
        Take(new ShipFacts("ON_FOOT", null, null, null, null, At(60)));
        Take(new FuelRead(FuelKind.Hydrogen, null));
        Take(Ship(landed: false, at: 70));
        Take(Hydrogen(0, 70));
        Take(Balance(1, 71));

        var balance = (await Written()).Single(record => record.Kind == LedgerKinds.Balance);

        Assert.Null(balance.At?.Hydrogen);
    }

    [Fact]
    public async Task TheStreamGoesDown_TheShipsFieldsAreUnknownAndTheFirstBalanceAfterItIsWrittenAgain()
    {
        InSession();
        Take(new StreamChanged(Up: true));
        Take(Ship(landed: false, at: 50));
        Take(Balance(1000, 51));

        Take(new StreamChanged(Up: false));
        Take(new BalanceRead(null));
        Take(new StreamChanged(Up: true));
        Take(Balance(1000, 80));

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

        Take(new StreamChanged(Up: true));
        Take(new StreamChanged(Up: true));
        Take(new StreamChanged(Up: false));
        Take(new StreamChanged(Up: false));

        var states = (await Written()).Where(record => record.Kind == LedgerKinds.Telemetry).Select(record => record.State);
        Assert.Equal([TelemetryStates.Up, TelemetryStates.Down], states);
    }

    [Fact]
    public async Task TheGameStopsWithTheStreamUp_WritesDownBeforeTheEnd()
    {
        InSession();
        Take(new StreamChanged(Up: true));

        GameStops(after: TimeSpan.FromMinutes(5));

        var kinds = (await Written()).Skip(2).Select(record => record.Kind);
        Assert.Equal([LedgerKinds.Telemetry, LedgerKinds.Telemetry, LedgerKinds.SessionEnd, LedgerKinds.GameStop], kinds);
    }

    [Fact]
    public async Task ABalanceOutsideASession_IsWrittenWithNoSessionAndNoContext()
    {
        GameStarts(processStarted: At(2));
        Take(new ShipFacts("ON_FOOT", null, null, null, null, At(10)));

        Take(Balance(500, 11));

        var records = await Written();
        var balance = records.Single(record => record.Kind == LedgerKinds.Balance);
        Assert.Null(balance.Session);
        Assert.Null(balance.At);
        Assert.DoesNotContain(records, record => record.Kind == LedgerKinds.Seat);
    }

    [Fact]
    public async Task FactsWithNoGameRunning_WriteNothing()
    {
        Take(new StreamChanged(Up: true));
        Take(new ShipFacts("SEATED", null, null, null, null, T0));
        Take(new ContractTracked(new ContractFacts("Made-up delivery", null, null, null), T0));
        Take(Balance(500, 0));

        Assert.Empty(await Written());
    }

    [Fact]
    public async Task TheTelemetryRecordsThemselves_CarryNoMarker()
    {
        InSession();
        Take(Ship(landed: false, at: 50));
        Take(Balance(777_777, 51));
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

    [Fact]
    public async Task TheShipLandsAndStaysLanded_WritesALandingWithTheTimeItBegan()
    {
        InSession();
        Take(Ship(landed: false, at: 50));
        ClockAt(53);
        _recorder.Confirm();

        Take(Ship(landed: true, at: 100));
        ClockAt(101);
        _recorder.Confirm();
        ClockAt(102);
        _recorder.Confirm();
        _recorder.Confirm();

        var landing = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Landing);
        Assert.Equal(At(100), landing.Time);
        Assert.True(landing.At?.Landed);
    }

    [Fact]
    public async Task TheFlickerAtTouchdown_IsNoStop()
    {
        InSession();
        Take(Ship(landed: false, at: 50));
        ClockAt(53);
        _recorder.Confirm();

        Take(Ship(landed: true, at: 100));
        Take(Ship(landed: false, at: 100.06));
        ClockAt(110);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Landing);
    }

    [Fact]
    public async Task TheShipTakesOff_WritesALandingForTheDeparture()
    {
        InSession();
        Take(Ship(landed: true, at: 50));
        ClockAt(53);
        _recorder.Confirm();

        Take(Ship(landed: false, at: 200));
        ClockAt(203);
        _recorder.Confirm();

        var landing = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Landing);
        Assert.Equal(At(200), landing.Time);
        Assert.False(landing.At?.Landed);
    }

    [Fact]
    public async Task SittingDownInALandedShip_IsNoArrival()
    {
        InSession();
        Take(Ship(landed: true, at: 50));
        ClockAt(60);
        _recorder.Confirm();

        var records = await Written();

        Assert.DoesNotContain(records, record => record.Kind == LedgerKinds.Landing);
        Take(Balance(1, 61));
        Assert.True((await Written()).Last(record => record.Kind == LedgerKinds.Balance).At?.Landed);
    }

    [Fact]
    public void TheConfirmingJob_IsOnOnlyWhileAStopOrARefillWaits()
    {
        InSession();
        Assert.False(_recorder.IsConfirming);

        Take(Ship(landed: true, at: 50));
        Assert.True(_recorder.IsConfirming);

        ClockAt(53);
        _recorder.Confirm();
        Assert.False(_recorder.IsConfirming);
    }

    [Fact]
    public async Task AFuelRisesWhileLandedAndSettles_WritesARefillWithTheTimeOfItsLastRise()
    {
        InSession();
        Landed();
        Take(Hydrogen(0.30, 60));
        Take(Hydrogen(0.33, 61));
        Take(Hydrogen(0.36, 62));

        ClockAt(66);
        _recorder.Confirm();
        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);

        ClockAt(67);
        _recorder.Confirm();
        _recorder.Confirm();

        var refill = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Fuel);
        Assert.Equal(FuelReasons.Refill, refill.Why);
        Assert.Equal(At(62), refill.Time);
        Assert.Equal(0.36, refill.At?.Hydrogen);
    }

    [Fact]
    public void ARefillConfirmed_IsRaisedWithItsFuelAndTheTimeOfItsLastRise()
    {
        var raised = new List<(FuelKind, DateTimeOffset)>();
        _recorder.Refilled += (fuel, time) => raised.Add((fuel, time));
        InSession();
        Landed();
        Take(Quantum(0.10, 60));
        Take(Quantum(0.11, 61));
        Take(Quantum(0.12, 62));

        ClockAt(70);
        _recorder.Confirm();

        Assert.Equal([(FuelKind.Quantum, At(62))], raised);
    }

    [Fact]
    public async Task ARiseOfLessThanTwoPercent_IsNoRefill()
    {
        InSession();
        Landed();
        Take(Hydrogen(0.30, 60));
        Take(Hydrogen(0.31, 61));

        ClockAt(80);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);
    }

    [Fact]
    public async Task ARiseInFlight_IsNoRefill()
    {
        InSession();
        Take(Ship(landed: false, at: 50));
        ClockAt(53);
        _recorder.Confirm();
        Take(Hydrogen(0.30, 60));
        Take(Hydrogen(0.50, 61));

        ClockAt(80);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);
    }

    [Fact]
    public async Task AReadingThatComesBackWithThePower_IsNoRefill()
    {
        InSession();
        Take(Ship(landed: true, at: 50, power: false));
        ClockAt(53);
        _recorder.Confirm();
        Take(Hydrogen(0, 60));
        Take(Ship(landed: true, at: 61, power: true));
        Take(Hydrogen(0.8, 61));

        ClockAt(80);
        _recorder.Confirm();

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Fuel);
    }

    [Fact]
    public async Task ARefillOfTheQuantumFuel_IsWrittenToo()
    {
        InSession();
        Landed();
        Take(Quantum(0.10, 60));
        Take(Quantum(0.50, 61));

        ClockAt(70);
        _recorder.Confirm();

        var refill = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Fuel);
        Assert.Equal(0.5, refill.At?.Quantum);
    }

    [Fact]
    public async Task ATrackedContract_IsWrittenWhenItAppearsChangesAndGoes()
    {
        InSession();
        var first = new ContractFacts("Made-up delivery", "Made-up Guild", 0, 3);
        var second = first with { Done = 1 };

        Take(new ContractTracked(first, At(50)));
        Take(new ContractTracked(first, At(51)));
        Take(new ContractTracked(second, At(60)));
        Take(new ContractTracked(null, At(70)));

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
        Take(Ship(landed: false, at: 50));
        Take(new ContractTracked(null, At(50)));

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Contract);
    }

    [Fact]
    public async Task TheStreamGoesDown_TheContractIsForgotten()
    {
        InSession();
        Take(new StreamChanged(Up: true));
        Take(new ContractTracked(new ContractFacts("Made-up delivery", null, null, null), At(50)));

        Take(new StreamChanged(Up: false));
        Take(Balance(1, 60));

        var balance = (await Written()).Single(record => record.Kind == LedgerKinds.Balance);
        Assert.Null(balance.At?.Contract);
    }

    [Fact]
    public async Task TheStreamGoesDownWhileAStopWaits_NothingIsWrittenForIt()
    {
        InSession();
        Take(new StreamChanged(Up: true));
        Take(Ship(landed: false, at: 50));
        ClockAt(53);
        _recorder.Confirm();
        Take(Ship(landed: true, at: 100));

        Take(new StreamChanged(Up: false));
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

    [Fact]
    public async Task AFirstAccept_WritesTakenWithTheDefinitionMarkedBeforeIt()
    {
        InSession();
        Take(new ObjectiveMarked(At(60), ContractA, "Example_Bounty_Hard", DefinitionA));
        Take(new ContractAccepted(At(60), ContractA));

        var taken = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Contract);

        Assert.Equal(ContractStates.Taken, taken.State);
        Assert.Equal(ContractA.ToString("D"), taken.Contract);
        Assert.Equal("Example_Bounty_Hard", taken.Definition);
        Assert.Equal(DefinitionA.ToString("D"), taken.DefinitionId);
        Assert.Equal(ContractSources.Log, taken.Source);
        Assert.Null(taken.Title);
        Assert.Equal(At(30), taken.Session);
        Assert.Contains("\"definition_id\":", await File.ReadAllTextAsync(Path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAcceptRepeated_WritesNothingMore()
    {
        InSession();
        Take(new ContractAccepted(At(60), ContractA));
        Take(new ContractAccepted(At(600), ContractA));

        Assert.Single(await Written(), record => record.Kind == LedgerKinds.Contract);
    }

    [Fact]
    public async Task AcceptsAtOneMoment_GoToTheAppsLogAsACountOnly()
    {
        InSession();
        Take(new ContractAccepted(At(50), ContractA));

        // The game announces the held contract again beside a new one, each after its marker.
        Take(new ObjectiveMarked(At(60), ContractA, "Example_Bounty_Hard", DefinitionA));
        Take(new ContractAccepted(At(60), ContractA));
        Take(new ObjectiveMarked(At(60.5), ContractB, "Example_Delivery_Easy", DefinitionA));
        Take(new ContractAccepted(At(60.5), ContractB));
        Take(new ArmisticeCrossed(Inside: true, At(70)));

        await Written();

        var logged = _logText.ToString();
        Assert.Contains("2 contracts accepted at one moment", logged, StringComparison.Ordinal);
        Assert.DoesNotContain(ContractA.ToString("D"), logged, StringComparison.Ordinal);
        Assert.DoesNotContain("Example", logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAcceptOutsideASession_IsTakenAtTheNextAcceptInOne()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new ContractAccepted(At(20), ContractA));
        Take(new ServerJoined(At(30)));
        Take(new ContractAccepted(At(60), ContractA));

        var taken = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Contract);
        Assert.Equal(At(60), taken.Time);
    }

    [Fact]
    public async Task AnEndRepeated_WritesOnlyTheFirst()
    {
        InSession();
        Take(new ContractEnded(At(900), ContractA, ContractEnding.Ended));
        Take(new ContractEnded(At(901), ContractA, ContractEnding.Completed));

        var end = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Contract);
        Assert.Equal(ContractStates.Ended, end.State);
    }

    [Fact]
    public async Task AContractLineBetweenATargetAndItsRoute_KeepsTheRoutesStart()
    {
        InSession();
        Take(new QuantumTargeted(At(60), "Example Station"));
        Take(new ObjectiveMarked(At(60.2), ContractA, "Example_Bounty_Hard", DefinitionA));
        Take(new RouteCalculated(At(60.5), "Example Start"));

        var target = Assert.Single(await Written(), record => record.Kind == LedgerKinds.Quantum);
        Assert.Equal("Example Start", target.At?.Start);
    }

    [Theory]
    [InlineData(ContractEnding.Completed, ContractStates.Completed)]
    [InlineData(ContractEnding.Failed, ContractStates.Failed)]
    [InlineData(ContractEnding.Abandoned, ContractStates.Abandoned)]
    [InlineData(ContractEnding.Ended, ContractStates.Ended)]
    public async Task AnEnd_WritesItsState(ContractEnding ending, string state)
    {
        InSession();
        Take(new ObjectiveMarked(At(60), ContractA, "Example_Bounty_Hard", DefinitionA));
        Take(new ContractAccepted(At(60), ContractA));
        Take(new ContractEnded(At(900), ContractA, ending));

        var records = (await Written()).Where(record => record.Kind == LedgerKinds.Contract).ToList();

        Assert.Equal([ContractStates.Taken, state], records.Select(record => record.State));
        Assert.Equal(At(900), records[1].Time);
        Assert.Equal("Example_Bounty_Hard", records[1].Definition);
        Assert.Equal(DefinitionA.ToString("D"), records[1].DefinitionId);
    }

    [Fact]
    public async Task ADefinitionMarkedAfterTheAccept_IsOnTheRecordsFromThenOn()
    {
        InSession();
        Take(new ContractAccepted(At(60), ContractA));
        Take(new ObjectiveMarked(At(61), ContractA, "Example_Bounty_Hard", DefinitionA));
        Take(new ContractEnded(At(900), ContractA, ContractEnding.Completed));

        var records = (await Written()).Where(record => record.Kind == LedgerKinds.Contract).ToList();

        Assert.Null(records[0].Definition);
        Assert.Equal("Example_Bounty_Hard", records[1].Definition);
        Assert.Equal(DefinitionA.ToString("D"), records[1].DefinitionId);
    }

    [Fact]
    public async Task AContractLineWithNoId_WritesNothing()
    {
        InSession();
        Take(new ContractAccepted(At(60), null));
        Take(new ContractEnded(At(900), null, ContractEnding.Completed));

        Assert.DoesNotContain(await Written(), record => record.Kind == LedgerKinds.Contract);
    }

    [Fact]
    public async Task ARestartMidRun_WritesNoAcceptAgainAndTheEndKeepsItsDefinition()
    {
        var run = T0.AddMinutes(-10);
        var session = run.AddSeconds(30);
        var before = new[]
        {
            new LedgerRecord { Kind = LedgerKinds.GameStart, Time = run.AddSeconds(3), Game = "LIVE 4.10.0.1" },
            new LedgerRecord { Kind = LedgerKinds.SessionStart, Time = session, Session = session },
            new LedgerRecord
            {
                Kind = LedgerKinds.Contract, Time = run.AddSeconds(60), Session = session, State = ContractStates.Taken,
                Contract = ContractA.ToString("D"), Definition = "Example_Bounty_Hard", Source = ContractSources.Log,
            },
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = run.AddSeconds(70), Session = session },
        };
        _recorder.Resume(before);
        GameStarts(processStarted: run);

        // The log is read again from its start, then the game announces the contract again and it ends.
        Take(new ServerJoined(session));
        Take(new ObjectiveMarked(run.AddSeconds(60), ContractA, "Example_Bounty_Hard", DefinitionA));
        Take(new ContractAccepted(run.AddSeconds(60), ContractA));
        Take(new ContractAccepted(run.AddSeconds(300), ContractA));
        Take(new ContractEnded(run.AddSeconds(500), ContractA, ContractEnding.Completed));

        var records = await Written();

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.Contract], records.Select(record => record.Kind));
        Assert.Equal(ContractStates.Completed, records[1].State);
        Assert.Equal("Example_Bounty_Hard", records[1].Definition);
        Assert.Equal(DefinitionA.ToString("D"), records[1].DefinitionId);
    }

    [Fact]
    public async Task ANewRunOfTheGame_TakesAContractAgain()
    {
        InSession();
        Take(new ContractAccepted(At(60), ContractA));
        GameStops(TimeSpan.FromMinutes(20));
        GameStarts(processStarted: _time.GetUtcNow());
        NamesBuild();
        Take(new ServerJoined(At(1500)));
        Take(new ContractAccepted(At(1600), ContractA));

        Assert.Equal(2, (await Written()).Count(record => record.State == ContractStates.Taken));
    }

    [Fact]
    public async Task TheLogsOtherLines_WriteEachRecordWithOnlyItsOwnFieldsAndTheContext()
    {
        InSession();
        Take(Ship(landed: false, at: 40));
        Take(new Purchased(At(60), "Example_Shop", "example_item", 2, 12.5m));
        Take(new BlueprintReceived(At(61), "Example Item"));
        Take(new ShipLost(At(62), "EXMP_Lost", "Collision"));
        Take(new ShipKilled(At(63), "EXMP_Killed"));
        Take(new Claimed(At(64)));

        var records = (await Written()).Where(record => record.Kind is LedgerKinds.Purchase or LedgerKinds.Blueprint
            or LedgerKinds.ShipLost or LedgerKinds.Kill or LedgerKinds.Claim).ToList();
        var json = await File.ReadAllTextAsync(Path, TestContext.Current.CancellationToken);

        var session = At(30);
        Assert.Equal(
            [
                new LedgerRecord { Kind = LedgerKinds.Purchase, Time = At(60), Shop = "Example_Shop", Item = "example_item", Quantity = 2, ClientPrice = 12.5m },
                new LedgerRecord { Kind = LedgerKinds.Blueprint, Time = At(61), Item = "Example Item" },
                new LedgerRecord { Kind = LedgerKinds.ShipLost, Time = At(62), ShipClass = "EXMP_Lost", Reason = "Collision" },
                new LedgerRecord { Kind = LedgerKinds.Kill, Time = At(63), ShipClass = "EXMP_Killed" },
                new LedgerRecord { Kind = LedgerKinds.Claim, Time = At(64) },
            ],
            records.Select(record => record with { Game = null, Session = null, At = null }));
        Assert.All(records, record => Assert.Equal((session, "AEGS_Example"), (record.Session, record.At?.Ship)));
        Assert.Contains("\"client_price\":12.5", json, StringComparison.Ordinal);
        Assert.Contains("\"class\":\"EXMP_Lost\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APurchaseWithNoBalanceChange_IsWrittenWithTheClientPriceAlone()
    {
        InSession();
        Take(Balance(1000, 50));
        Take(new Purchased(At(60), "Example_Shop", "example_item", 1, 12m));

        var records = await Written();

        var purchase = Assert.Single(records, record => record.Kind == LedgerKinds.Purchase);
        Assert.Equal(12m, purchase.ClientPrice);
        Assert.Single(records, record => record.Kind == LedgerKinds.Balance);
    }

    [Fact]
    public async Task TheLogsOtherLinesOutsideASession_WriteNothing()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new Purchased(At(20), "Example_Shop", "example_item", 1, 12m));
        Take(new ShipLost(At(21), "EXMP_Lost", "Combat"));
        Take(new Claimed(At(22)));

        Assert.DoesNotContain(await Written(), record => record.Kind is LedgerKinds.Purchase or LedgerKinds.ShipLost or LedgerKinds.Claim);
    }

    [Fact]
    public async Task ARestartMidRun_WritesTheLogsOtherLinesOnlyOnce()
    {
        var run = T0.AddMinutes(-10);
        var session = run.AddSeconds(30);
        var before = new[]
        {
            new LedgerRecord { Kind = LedgerKinds.GameStart, Time = run.AddSeconds(3), Game = "LIVE 4.10.0.1" },
            new LedgerRecord { Kind = LedgerKinds.SessionStart, Time = session, Session = session },
            new LedgerRecord { Kind = LedgerKinds.Purchase, Time = run.AddSeconds(60), Session = session, Item = "example_item", Quantity = 1, ClientPrice = 12m },
            new LedgerRecord { Kind = LedgerKinds.ShipLost, Time = run.AddSeconds(65), Session = session, ShipClass = "EXMP_Lost" },
            new LedgerRecord { Kind = LedgerKinds.AppStop, Time = run.AddSeconds(70), Session = session },
        };
        _recorder.Resume(before);
        GameStarts(processStarted: run);

        // The log is read again from its start: the lines written before are not written again, and a later one is.
        Take(new ServerJoined(session));
        Take(new Purchased(run.AddSeconds(60), "Example_Shop", "example_item", 1, 12m));
        Take(new ShipLost(run.AddSeconds(65), "EXMP_Lost", "Combat"));
        Take(new Claimed(run.AddSeconds(66)));
        Take(new Purchased(run.AddSeconds(300), "Example_Shop", "example_other", 1, 40m));

        var records = await Written();

        Assert.Equal([LedgerKinds.AppStart, LedgerKinds.Claim, LedgerKinds.Purchase], records.Select(record => record.Kind));
        Assert.Equal("example_other", records[2].Item);

        // A line from before the app started again has no context, since it was not seen as it happened.
        Assert.Null(records[1].At);
    }

    private static readonly Guid ContractA = Guid.Parse("0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b");
    private static readonly Guid ContractB = Guid.Parse("2d3e4f5a-6b7c-4d8e-9f0a-1b2c3d4e5f6a");
    private static readonly Guid DefinitionA = Guid.Parse("1c2d3e4f-5a6b-4c7d-8e9f-0a1b2c3d4e5f");

    private void Take(GameEvent input) => _recorder.Take(input);

    /// <summary>The time the given seconds after <see cref="T0"/>.</summary>
    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    /// <summary>Moves the clock to the given second after <see cref="T0"/>.</summary>
    private void ClockAt(int seconds) => _time.Advance(At(seconds) - _time.GetUtcNow());

    private static ShipFacts Ship(bool landed, double at, bool power = true) =>
        new("SEATED", "PILOT", "AEGS_Example", landed, power, At(at));

    private static BalanceRead Balance(double value, int seconds) => new(new Sample(value, At(seconds)));

    private static FuelRead Hydrogen(double value, int seconds) => new(FuelKind.Hydrogen, new Sample(value, At(seconds)));

    private static FuelRead Quantum(double value, int seconds) => new(FuelKind.Quantum, new Sample(value, At(seconds)));

    private void Landed()
    {
        Take(Ship(landed: true, at: 50));
        ClockAt(53);
        _recorder.Confirm();
    }

    /// <summary>The game runs, its build is named and a session has begun at 30 s; the manual clock reads 40 s.</summary>
    private void InSession()
    {
        GameStarts(processStarted: At(2));
        NamesBuild();
        Take(new ServerJoined(At(30)));
        _time.Advance(TimeSpan.FromSeconds(35));
    }

    private void NamesBuild() => Take(new BuildNamed("1234567"));

    /// <summary>The detection sees the game 5 s on, as its check does.</summary>
    private void GameStarts(DateTimeOffset processStarted)
    {
        _time.Advance(TimeSpan.FromSeconds(5));
        Take(new GameStarted(processStarted, "LIVE", _version));
    }

    private void GameStops(TimeSpan after)
    {
        _time.Advance(after);
        Take(new GameStopped());
    }

    /// <summary>The records in the order the recorder wrote them, which the load would put in time order.</summary>
    private async Task<IReadOnlyList<LedgerRecord>> Written()
    {
        await _writer.WriteAsync(TestContext.Current.CancellationToken);
        return File.Exists(Path)
            ? LedgerFile.ParseAsWritten(await File.ReadAllBytesAsync(Path, TestContext.Current.CancellationToken)).Records
            : [];
    }
}
