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
    public async Task TheGameStartsAfterTheApp_WritesGameStartWithTheChannelAndVersion()
    {
        GameStarts(processStarted: T0.AddSeconds(2));

        var records = await Written();

        var start = Assert.Single(records);
        Assert.Equal(LedgerKinds.GameStart, start.Kind);
        Assert.Equal("LIVE", start.Channel);
        Assert.Equal("4.10.0.1", start.Version);
        Assert.Equal("LIVE 4.10.0.1", start.Game);
        Assert.Equal(T0.AddSeconds(5), start.Time);
    }

    [Fact]
    public async Task TheVersionCantBeRead_NamesTheChannelAlone()
    {
        _version = null;
        GameStarts(processStarted: T0.AddSeconds(2));

        var start = Assert.Single(await Written());

        Assert.Equal("LIVE", start.Game);
        Assert.Null(start.Version);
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
        Assert.Null(records[3].Quit);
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
