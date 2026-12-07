using Quartermaster.App;
using Quartermaster.Game;
using Quartermaster.Game.GameLog;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Layer;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;
using Quartermaster.Tests.Game;
using Quartermaster.Tests.Game.Telemetry;
using static Quartermaster.Tests.Game.GameLog.GameLogLines;

namespace Quartermaster.Tests.App;

/// <summary>Each adapter's mapping, and the sources wired through them into the recorder. The values are made up.</summary>
public sealed class LedgerInputTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-input-").FullName;
    private readonly StringWriter _logText = new();
    private readonly ManualTime _time = new(T0);
    private readonly AppLog _log;
    private readonly Scheduler _scheduler;

    public LedgerInputTests()
    {
        // The log's clock stays at T0, so that no line's time can hold a marker a test looks for, such as 0.432.
        _log = new AppLog(_logText, new ManualTime(T0), profile: null);
        _scheduler = new Scheduler(new Dispatcher(_log), TimeProvider.System, _log);
    }

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Detection_TheGameRuns_IsAStartWithItsChannelVersionAndProcessStart()
    {
        var process = new FakeGameProcess { Game = new RunningGame(@"C:\Games\StarCitizen\PTU\Bin64\StarCitizen.exe", T0.AddMinutes(-1)) };
        var detection = new GameDetection(_scheduler, new GameStateLayer(GameSignals.All, _log), process, _time, _log);
        detection.Start();
        _scheduler.RunDue(T0);

        var input = LedgerInput.Detection(detection, install => install?.Channel == "PTU" ? "4.10.1.2" : null);

        Assert.Equal(new GameStarted(detection.StartedAt, "PTU", "4.10.1.2"), input.Value);
        Assert.Equal(T0.AddMinutes(-1), detection.StartedAt);
    }

    [Fact]
    public void Detection_TheGameIsGone_IsAStop()
    {
        var detection = new GameDetection(_scheduler, new GameStateLayer(GameSignals.All, _log), new FakeGameProcess(), _time, _log);

        var input = LedgerInput.Detection(detection, _ => throw new InvalidOperationException("No version is read for a stop."));

        Assert.Equal(new GameStopped(), input.Value);
    }

    [Fact]
    public void Log_EachKindTheRecorderTakes_IsItsCase()
    {
        var at = T0.AddSeconds(30);
        var expected = new (GameLogEvent Line, object Input)[]
        {
            (Line(GameLogKind.BuildNamed, at, "1234567"), new BuildNamed("1234567")),
            (Line(GameLogKind.JoinedServer, at), new ServerJoined(at)),
            (Line(GameLogKind.InGame, at, "Nyx"), new InUniverse(at, "Nyx")),
            (Line(GameLogKind.LeftServer, at), new ServerLeft(at)),
            (Line(GameLogKind.Quit, at), new GameQuit(at)),
            (Line(GameLogKind.ArmisticeEntered, at), new ArmisticeCrossed(Inside: true, at)),
            (Line(GameLogKind.ArmisticeLeft, at), new ArmisticeCrossed(Inside: false, at)),
            (Line(GameLogKind.MonitoredSpaceEntered, at), new MonitoredCrossed(Inside: true, at)),
            (Line(GameLogKind.MonitoredSpaceLeft, at), new MonitoredCrossed(Inside: false, at)),
            (Line(GameLogKind.JurisdictionEntered, at, "UEE"), new JurisdictionEntered(at, "UEE")),
            (Line(GameLogKind.ShipCalled, at), new ShipCalled(at)),
            (Line(GameLogKind.QuantumTargeted, at, "Example Station"), new QuantumTargeted(at, "Example Station")),
            (Line(GameLogKind.QuantumArrived, at), new QuantumArrived(at)),
        };

        foreach (var (line, input) in expected)
        {
            Assert.Equal(input, LedgerInput.Log(line)?.Value);
        }
    }

    [Theory]
    [InlineData(GameLogKind.LoadingScreenOpened)]
    [InlineData(GameLogKind.MenuReady)]
    [InlineData(GameLogKind.PlayerUnbound)]
    [InlineData(GameLogKind.ClientSpawned)]
    [InlineData(GameLogKind.PlayerDied)]
    [InlineData(GameLogKind.CrimeStatRaised)]
    [InlineData(GameLogKind.Bleeding)]
    [InlineData(GameLogKind.Incapacitated)]
    internal void Log_AKindTheRecorderDoesNotTake_IsNothing(GameLogKind kind)
    {
        Assert.Null(LedgerInput.Log(Line(kind, T0)));
    }

    [Fact]
    public void Log_AContractLine_IsItsCaseWithoutTheTitle()
    {
        var contract = Guid.Parse("0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b");
        var definition = Guid.Parse("1c2d3e4f-5a6b-4c7d-8e9f-0a1b2c3d4e5f");

        Assert.Equal(new ContractAccepted(T0, contract), LedgerInput.Log(new ContractAcceptedLine(T0, contract, "Example Bounty"))?.Value);
        Assert.Equal(new ObjectiveMarked(T0, contract, "Example_Bounty", definition), LedgerInput.Log(new ObjectiveMarkedLine(T0, contract, "Example_Bounty", definition))?.Value);
    }

    [Fact]
    public void Log_TheCrewMembersLines_AreTheirCases_AKillWithoutItsReason()
    {
        Assert.Equal(new Purchased(T0, "Example_Shop", "example_item", 2, 12.5m), LedgerInput.Log(new PurchasedLine(T0, "Example_Shop", "example_item", 2, 12.5m))?.Value);
        Assert.Equal(new BlueprintReceived(T0, "Example Item"), LedgerInput.Log(new BlueprintReceivedLine(T0, "Example Item"))?.Value);
        Assert.Equal(new ShipLost(T0, "EXMP_Ship", "Combat"), LedgerInput.Log(new ShipLostLine(T0, "EXMP_Ship", "Combat"))?.Value);
        Assert.Equal(new ShipKilled(T0, "EXMP_Ship"), LedgerInput.Log(new ShipKilledLine(T0, "EXMP_Ship", "Combat"))?.Value);
        Assert.Equal(new Claimed(T0), LedgerInput.Log(new MarkerLine(GameLogKind.Claimed, T0))?.Value);
    }

    [Theory]
    [InlineData(ContractEnd.Completed, ContractEnding.Completed)]
    [InlineData(ContractEnd.Failed, ContractEnding.Failed)]
    [InlineData(ContractEnd.Abandoned, ContractEnding.Abandoned)]
    [InlineData(ContractEnd.Ended, ContractEnding.Ended)]
    [InlineData(null, ContractEnding.Ended)]
    public void Log_AContractsEnd_IsTheLedgersEnding(ContractEnd? end, ContractEnding ending)
    {
        var contract = Guid.Parse("0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b");

        Assert.Equal(new ContractEnded(T0, contract, ending), LedgerInput.Log(new ContractEndedLine(T0, contract, end))?.Value);
    }

    [Fact]
    public void Frame_IsTheShipsFactsThenTheContract()
    {
        var facts = new FrameFacts("SEATED", "PILOT", "AEGS_Example", true, false, new TrackedContract("Made-up delivery", "Made-up Guild", 1, 3));

        var inputs = LedgerInput.Frame(facts, T0);

        Assert.Equal(
            [
                new ShipFacts("SEATED", "PILOT", "AEGS_Example", true, false, T0),
                new ContractTracked(new ContractFacts("Made-up delivery", "Made-up Guild", 1, 3), T0),
            ],
            inputs.Select(input => input.Value));
    }

    [Fact]
    public void Frame_WithNoContract_IsAContractOfNone()
    {
        var inputs = LedgerInput.Frame(new FrameFacts("ON_FOOT", null, null, null, null), T0);

        Assert.Equal(new ContractTracked(null, T0), inputs[1].Value);
    }

    [Fact]
    public void SubscribeReadings_PassesTheBalanceAndEachFuelOnUntilDisposed()
    {
        var layer = RunningLayer();
        var taken = new List<object?>();
        var subscriptions = LedgerInput.SubscribeReadings(layer, input => taken.Add(input.Value));

        layer.PublishReading(GameReadings.Balance, 125_000, T0);
        layer.PublishReading(GameReadings.HydrogenFuel, 0.5, T0);
        layer.PublishReading(GameReadings.QuantumFuel, 0.25, T0);
        layer.PublishReading(GameReadings.QuantumFuel, null, T0.AddSeconds(1));
        layer.PublishReading(GameReadings.Speed, 100, T0);
        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }

        layer.PublishReading(GameReadings.Balance, 1, T0.AddSeconds(2));

        // A subscription is told the reading's value at once, unknown here.
        Assert.Equal(
            [
                new BalanceRead(null),
                new FuelRead(FuelKind.Hydrogen, null),
                new FuelRead(FuelKind.Quantum, null),
                new BalanceRead(new Sample(125_000, T0)),
                new FuelRead(FuelKind.Hydrogen, new Sample(0.5, T0)),
                new FuelRead(FuelKind.Quantum, new Sample(0.25, T0)),
                new FuelRead(FuelKind.Quantum, null),
            ],
            taken);
    }

    [Fact]
    public async Task LinesWithMarkerValues_ThroughTheParserAndTheAdapter_LeaveNoMarkerInTheAppsLog()
    {
        var (recorder, written) = NewRecorder();
        recorder.Take(new GameStarted(T0.AddSeconds(2), "LIVE", "4.10.0.1"));
        Feed(recorder, 30, "[Notice] <Join PU> address[MARKER-ADDRESS] port[1] shard[MARKER-SHARD] locationId[MARKER-LOCATION]");
        Feed(recorder, 40, "<SHUDEvent_OnNotification> Added notification \"Entered MARKER-JURISDICTION Jurisdiction: \"");
        Feed(recorder, 50, "<CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [MARKER-VEHICLE], LandingArea: MARKER-HANDLE's");
        Feed(recorder, 60, "<Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" nickname=\"MARKER-HANDLE\" playerGEID=MARKER-GEID");

        var records = await written();

        // Of the markers, only the jurisdiction's name is kept, as the design says; no ID or handle is.
        Assert.Equal(
            [LedgerKinds.GameStart, LedgerKinds.SessionStart, LedgerKinds.Zone, LedgerKinds.ShipCalled, LedgerKinds.SessionEnd],
            records.Select(record => record.Kind));
        var kept = string.Join('\n', records.Select(record => $"{record.Kind} {record.Game} {record.Spawn} {record.Zone} {record.Destination} {record.At?.Jurisdiction}"));
        Assert.Contains("MARKER-JURISDICTION", kept, StringComparison.Ordinal);
        foreach (var marker in new[] { "MARKER-ADDRESS", "MARKER-SHARD", "MARKER-LOCATION", "MARKER-VEHICLE", "MARKER-HANDLE", "MARKER-GEID" })
        {
            Assert.DoesNotContain(marker, kept, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("MARKER", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FramesWithMarkerValues_ThroughTheFeedAndTheAdapters_LeaveNoMarkerInTheAppsLog()
    {
        // Wired as the background app wires it: frames into the feed, the feed's facts and the layer's readings
        // through the adapters into the recorder, all logging to the same log (DATA-7).
        var (recorder, written) = NewRecorder();
        var layer = RunningLayer();
        var feed = new TelemetryFeed(
            action => action(),
            new TelemetrySignalSource(layer, GameSignals.Effects, _log),
            layer.Readings,
            _time,
            (facts, time) =>
            {
                foreach (var input in LedgerInput.Frame(facts, time))
                {
                    recorder.Take(input);
                }
            });
        var subscriptions = LedgerInput.SubscribeReadings(layer, recorder.Take);
        recorder.Take(new GameStarted(T0.AddSeconds(2), "LIVE", "4.10.0.1"));
        recorder.Take(new ServerJoined(T0.AddSeconds(30)));
        _time.Advance(TimeSpan.FromSeconds(40));
        recorder.Take(new StreamChanged(Up: true));

        var contract = ("MARKER-TITLE", (string?)"MARKER-GIVER", 1, 3);
        feed.Frame(Frames.Schema, Frames.Play(balance: 7_654_321, ship: "MARKER-SHIP", hydrogen: 0.4321f, contract: contract));
        _time.Advance(TimeSpan.FromSeconds(1));
        feed.Frame(Frames.Schema, Frames.Play(balance: 7_654_000, ship: "MARKER-SHIP", landed: true, hydrogen: 0.4321f, contract: contract));
        _time.Advance(TimeSpan.FromSeconds(10));
        feed.Frame(Frames.Schema, Frames.Play(locomotion: Frames.OnFoot, role: null, balance: 7_653_000, ship: null));
        feed.Ended();
        recorder.Take(new StreamChanged(Up: false));
        foreach (var subscription in subscriptions)
        {
            subscription.Dispose();
        }

        var records = await written();

        // The frames reached the ledger, so the markers went through the code the log could be written from.
        Assert.Contains(records, record => record.Kind == LedgerKinds.Balance && record.Value == 7_654_321);
        Assert.Contains(records, record => record.At?.Ship == "MARKER-SHIP");
        Assert.Contains(records, record => record.Kind == LedgerKinds.Contract && record.Title == "MARKER-TITLE");
        var logged = _logText.ToString();
        Assert.DoesNotContain("MARKER", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("instance_name_made_up", logged, StringComparison.Ordinal);
        foreach (var value in new[] { "7654321", "7,654,321", "7654000", "7653000", "0.4321", "0.432" })
        {
            Assert.DoesNotContain(value, logged, StringComparison.Ordinal);
        }
    }

    /// <summary>A layer whose game runs, so that it takes readings.</summary>
    private GameStateLayer RunningLayer()
    {
        var layer = new GameStateLayer(GameSignals.All, _log, GameReadings.All);
        layer.Claim(GameSignals.GameStatus, SignalSource.Game);
        layer.Publish(GameSignals.GameStatus, GameSignals.Running, SignalSource.Game, _time.GetUtcNow());
        layer.GameStarted(_time.GetUtcNow());
        return layer;
    }

    /// <summary>A recorder writing to a ledger in the test's folder, and what it has written.</summary>
    private (Recorder Recorder, Func<Task<IReadOnlyList<LedgerRecord>>> Written) NewRecorder()
    {
        var path = Path.Combine(_folder, LedgerFile.FileName);
        var writer = new LedgerWriter(path, (_, _) => Task.CompletedTask, _log);
        var recorder = new Recorder(writer, _time, _scheduler, _log);

        async Task<IReadOnlyList<LedgerRecord>> Written()
        {
            await writer.WriteAsync(TestContext.Current.CancellationToken);
            return (await LedgerFile.ReadAsync(path, (_, _) => Task.CompletedTask, TestContext.Current.CancellationToken)).Records;
        }

        return (recorder, Written);
    }

    /// <summary>Feeds a made-up line stamped the given seconds after <see cref="T0"/>, through the parser and the adapter.</summary>
    private static void Feed(Recorder recorder, int seconds, string message)
    {
        var stamp = T0.AddSeconds(seconds).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var line = new GameLogParser().Parse($"<{stamp}> {message}") ?? throw new InvalidOperationException("A made-up line was not parsed.");
        if (LedgerInput.Log(line) is { } input)
        {
            recorder.Take(input);
        }
    }
}
