using System.Globalization;
using Mags.GameState;
using Mags.Logging;
using Mags.Scheduling;

namespace Mags.Game;

/// <summary>
/// Learns when the game starts and stops by watching for its process, and finds its folder and channel from
/// the process's path (ADR 0005, docs/game.md "Finding the Running Game"). It publishes <c>game_status</c>,
/// which it claims, and starts and stops the game in the game-state layer. Everything here runs on the
/// dispatcher.
/// </summary>
public sealed class GameDetection
{
    /// <summary>
    /// The time between checks for the game's process.
    /// </summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private readonly GameStateLayer _layer;
    private readonly IGameProcess _process;
    private readonly TimeProvider _time;
    private readonly AppLog _log;
    private readonly ScheduledJob _job;

    public GameDetection(Scheduler scheduler, GameStateLayer layer, IGameProcess process, TimeProvider time, AppLog log)
    {
        _layer = layer;
        _process = process;
        _time = time;
        _log = log;
        _layer.Claim(GameSignals.GameStatus, SignalSource.Game);
        _job = scheduler.Add("game detection", CheckInterval, Check);
    }

    /// <summary>
    /// Raised after the game starts or stops, so that a part can start or stop its work.
    /// </summary>
    public event Action? Changed;

    public bool IsRunning { get; private set; }

    /// <summary>
    /// When the running game's process started, or when the app learnt of it where that is unknown; null
    /// while the game is absent. A line of <c>Game.log</c> older than this belongs to an earlier run.
    /// </summary>
    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>
    /// The folder and channel of the running game, from its path, or of the last one seen; null when none was
    /// seen or its path could not be read.
    /// </summary>
    public GameInstall? Install { get; private set; }

    /// <summary>
    /// The running game's process ID, which the overlay compares with the foreground window's (docs/overlay.md "Being in
    /// Front"); null while the game is absent or where it is not known.
    /// </summary>
    public int? ProcessId { get; private set; }

    /// <summary>
    /// Starts the checks. The first one runs at once, so that a game that runs already is found.
    /// </summary>
    public void Start() => _job.IsActive = true;

    /// <summary>
    /// Stops the checks, as at the app's shutdown. The game's state stays as it was.
    /// </summary>
    public void Stop() => _job.IsActive = false;

    private void Check()
    {
        var game = _process.Find();
        if (game is not null && !IsRunning)
        {
            Started(game);
        }
        else if (game is { StartTime: { } started } && IsRunning && started > StartedAt)
        {
            // A process that started after the one seen: the game was relaunched between two checks, as after a
            // crash, so that the old run ends before the new one starts.
            Stopped();
            Started(game);
        }
        else if (game is { ProcessId: { } id } && IsRunning && id != ProcessId)
        {
            // Another process, where its start time can't be read: the game was relaunched too, so that the overlay
            // follows the process that runs.
            Stopped();
            Started(game);
        }
        else if (game is null && IsRunning)
        {
            Stopped();
        }
        else if (game is null && _layer.Value(GameSignals.GameStatus) is null)
        {
            _layer.Publish(GameSignals.GameStatus, GameSignals.NotRunning, SignalSource.Game, _time.GetUtcNow());
            Changed?.Invoke();
        }
    }

    private void Started(RunningGame game)
    {
        var now = _time.GetUtcNow();
        var install = game.ExecutablePath is { } path ? GameInstall.FromExecutable(path) : null;
        IsRunning = true;
        StartedAt = game.StartTime ?? now;
        ProcessId = game.ProcessId;
        Install = install ?? Install;
        _layer.GameStarted(now);
        _layer.Publish(GameSignals.GameStatus, GameSignals.Running, SignalSource.Game, now);
        LogStart(game, install, now);
        Changed?.Invoke();
    }

    private void Stopped()
    {
        IsRunning = false;
        StartedAt = null;
        ProcessId = null;
        _layer.GameStopped();
        _layer.Publish(GameSignals.GameStatus, GameSignals.NotRunning, SignalSource.Game, _time.GetUtcNow());
        _log.Info("The game stopped");
        Changed?.Invoke();
    }

    private void LogStart(RunningGame game, GameInstall? install, DateTimeOffset now)
    {
        var after = game.StartTime is { } started
            ? string.Create(CultureInfo.InvariantCulture, $", {(now - started).TotalMilliseconds:0} ms after its process started")
            : string.Empty;
        _log.Info($"The game started ({install?.Channel ?? "channel unknown"}){after}");

        if (game.ExecutablePath is null)
        {
            _log.Warning("The game's path can't be read, so its folder is the one last seen");
        }
        else if (install is null)
        {
            _log.Warning($"The game's path is not <folder>\\Bin64\\{GameInstall.ExecutableName}");
        }
    }
}
