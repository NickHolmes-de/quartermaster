using Mags.Game;
using Mags.GameState;
using Mags.Logging;
using Mags.Scheduling;

namespace Mags.Tests.Game;

public sealed class GameDetectionTests : IDisposable
{
    internal const string Live = @"C:\Games\StarCitizen\LIVE";
    internal const string Ptu = @"C:\Games\StarCitizen\PTU";

    private static readonly DateTimeOffset Start = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly StringWriter _logText = new();
    private readonly FakeGameProcess _process = new();
    private readonly Scheduler _scheduler;
    private readonly GameStateLayer _layer;
    private readonly GameDetection _detection;

    public GameDetectionTests()
    {
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        _scheduler = new Scheduler(new Dispatcher(log), TimeProvider.System, log);
        _layer = new GameStateLayer(GameSignals.All, log);
        _detection = new GameDetection(_scheduler, _layer, _process, TimeProvider.System, log);
    }

    public void Dispose() => _logText.Dispose();

    [Fact]
    public void Check_BeforeStart_DoesNothing()
    {
        Assert.Null(_scheduler.RunDue(Start));
        Assert.Equal(0, _process.Calls);
    }

    [Fact]
    public void Check_NoGame_IsNotRunningAndChecksEveryFiveSeconds()
    {
        _detection.Start();

        var next = _scheduler.RunDue(Start);

        Assert.False(_detection.IsRunning);
        Assert.Equal(GameSignals.NotRunning, Status());
        Assert.Null(_detection.Install);
        Assert.Equal(Start.AddSeconds(5), next);
        _scheduler.RunDue(Start.AddSeconds(4));
        Assert.Equal(1, _process.Calls);
        _scheduler.RunDue(Start.AddSeconds(5));
        Assert.Equal(2, _process.Calls);
    }

    [Fact]
    public void Check_NoGame_TellsOfTheChangeOnlyOnce()
    {
        var changes = 0;
        _detection.Changed += () => changes++;
        _detection.Start();

        _scheduler.RunDue(Start);
        _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Equal(1, changes);
    }

    [Fact]
    public void Check_AGameThatRunsAlready_IsRunningWithItsInstall()
    {
        _process.Game = Running(Live);
        _detection.Start();

        _scheduler.RunDue(Start);

        Assert.True(_detection.IsRunning);
        Assert.Equal(GameSignals.Running, Status());
        Assert.Equal(new GameInstall(Live, "LIVE"), _detection.Install);
        Assert.NotNull(_detection.StartedAt);
    }

    [Fact]
    public void Check_TheGameStartsAndStops_RunsAndStopsItWithItsChannel()
    {
        _detection.Start();
        _scheduler.RunDue(Start);
        var changes = 0;
        _detection.Changed += () => changes++;

        _process.Game = Running(Ptu);
        _scheduler.RunDue(Start.AddSeconds(5));
        Assert.Equal(GameSignals.Running, Status());
        Assert.Equal("PTU", _detection.Install?.Channel);
        Assert.Equal("down", _layer.Value(GameSignals.LandingGear)?.State);

        _scheduler.RunDue(Start.AddSeconds(10));
        Assert.Equal(1, changes);

        _process.Game = null;
        _scheduler.RunDue(Start.AddSeconds(15));
        Assert.False(_detection.IsRunning);
        Assert.Null(_detection.StartedAt);
        Assert.Equal(GameSignals.NotRunning, Status());
        Assert.Null(_layer.Value(GameSignals.LandingGear));
        Assert.Equal(2, changes);
        Assert.Contains("The game started (PTU)", _logText.ToString(), StringComparison.Ordinal);
        Assert.Contains("The game stopped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Stop_ChecksNoMore()
    {
        _process.Game = Running(Live);
        _detection.Start();
        _scheduler.RunDue(Start);

        _detection.Stop();
        _process.Game = null;
        var next = _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Null(next);
        Assert.True(_detection.IsRunning);
    }

    [Fact]
    public void Check_AfterTheStop_TheLastInstallStays()
    {
        _process.Game = Running(Ptu);
        _detection.Start();
        _scheduler.RunDue(Start);

        _process.Game = null;
        _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Equal(new GameInstall(Ptu, "PTU"), _detection.Install);
    }

    [Fact]
    public void Check_APathTheHandleRefused_IsRunningWithTheLastInstall()
    {
        _process.Game = Running(Live);
        _detection.Start();
        _scheduler.RunDue(Start);
        _process.Game = null;
        _scheduler.RunDue(Start.AddSeconds(5));

        _process.Game = new RunningGame(null, null);
        _scheduler.RunDue(Start.AddSeconds(10));

        Assert.True(_detection.IsRunning);
        Assert.Equal(new GameInstall(Live, "LIVE"), _detection.Install);
        Assert.Contains("The game's path can't be read", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Check_APathOfAnotherShape_IsRunningWithNoNewInstall()
    {
        _process.Game = new RunningGame(@"C:\Elsewhere\StarCitizen.exe", null);
        _detection.Start();

        _scheduler.RunDue(Start);

        Assert.True(_detection.IsRunning);
        Assert.Null(_detection.Install);
        Assert.Contains("The game's path is not", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Check_ARelaunchWithinOneInterval_IsAStopThenAStart()
    {
        var first = DateTimeOffset.UtcNow.AddMinutes(-30);
        _process.Game = new RunningGame($@"{Live}\Bin64\StarCitizen.exe", first);
        _detection.Start();
        _scheduler.RunDue(Start);
        var seen = new List<(bool Running, DateTimeOffset? StartedAt)>();
        _detection.Changed += () => seen.Add((_detection.IsRunning, _detection.StartedAt));

        // The game crashed and was started again between two checks, so the process was never seen absent.
        var second = first.AddMinutes(29);
        _process.Game = new RunningGame($@"{Live}\Bin64\StarCitizen.exe", second);
        _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Equal([(false, null), (true, second)], seen);
        Assert.Equal(second, _detection.StartedAt);
        Assert.Contains("The game stopped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Check_ARelaunchWhoseStartTimeIsRefused_IsAStopThenAStartWithTheNewProcess()
    {
        _process.Game = new RunningGame(null, null, 4242);
        _detection.Start();
        _scheduler.RunDue(Start);
        Assert.Equal(4242, _detection.ProcessId);
        var seen = new List<(bool Running, int? Process)>();
        _detection.Changed += () => seen.Add((_detection.IsRunning, _detection.ProcessId));

        _process.Game = new RunningGame(null, null, 5151);
        _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Equal([(false, null), (true, 5151)], seen);
    }

    [Fact]
    public void Check_TheSameProcessAgain_ChangesNothing()
    {
        var started = DateTimeOffset.UtcNow.AddMinutes(-30);
        _process.Game = new RunningGame($@"{Live}\Bin64\StarCitizen.exe", started);
        _detection.Start();
        _scheduler.RunDue(Start);
        var changes = 0;
        _detection.Changed += () => changes++;

        _process.Game = new RunningGame($@"{Live}\Bin64\StarCitizen.exe", started);
        _scheduler.RunDue(Start.AddSeconds(5));

        Assert.Equal(0, changes);
        Assert.Equal(started, _detection.StartedAt);
    }

    internal static RunningGame Running(string folder) =>
        new($@"{folder}\Bin64\StarCitizen.exe", DateTimeOffset.UtcNow.AddSeconds(-1));

    private string? Status() => _layer.Value(GameSignals.GameStatus)?.State;
}

/// <summary>
/// The game's process as a test sets it.
/// </summary>
internal sealed class FakeGameProcess : IGameProcess
{
    public RunningGame? Game { get; set; }

    public int Calls { get; private set; }

    public RunningGame? Find()
    {
        Calls++;
        return Game;
    }
}
