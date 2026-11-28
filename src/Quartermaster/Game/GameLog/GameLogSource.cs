using Quartermaster.GameState;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Game.GameLog;

/// <summary>
/// Tails <c>Game.log</c> and feeds the lines of docs/game-log.md into the game-state layer as a source more
/// trusted than assumed state (docs/game-log.md "Tailing", docs/game.md "The Game-State Layer"). The read is a
/// scheduled job that runs throughout each run of the game, since the ledger needs every session. It reads only
/// the bytes the file gained, and each value takes the time of its log line, so that it is ordered correctly
/// against the presses in between. A signal that telemetry claims is left to it. Everything here runs on the
/// dispatcher.
/// </summary>
internal sealed class GameLogSource
{
    public const string JobName = "Game.log read";

    /// <summary>The name of the log in the channel's folder.</summary>
    public const string FileName = "Game.log";

    /// <summary>
    /// How long after the unbind a spawn still makes a respawn. The log shows about 5 s (docs/game-log.md "A
    /// Respawn, Not Confirmed").
    /// </summary>
    public static readonly TimeSpan RespawnWindow = TimeSpan.FromSeconds(15);

    private readonly GameStateLayer _layer;
    private readonly Func<GameInstall?> _install;
    private readonly Func<DateTimeOffset?> _startedAt;
    private readonly AppLog _log;
    private readonly GameLogReader _reader = new();
    private readonly ScheduledJob _job;

    private DateTimeOffset? _since;
    private DateTimeOffset? _unboundAt;
    private bool _warned;

    /// <param name="install">The game's folder; null when none is known.</param>
    /// <param name="startedAt">When the running game started; null while it is absent. A line before it is of an earlier run.</param>
    public GameLogSource(
        Scheduler scheduler,
        GameStateLayer layer,
        Func<GameInstall?> install,
        Func<DateTimeOffset?> startedAt,
        AppLog log)
    {
        _layer = layer;
        _install = install;
        _startedAt = startedAt;
        _log = log;
        _job = scheduler.Add(JobName, TimeSpan.FromSeconds(1), Read);
        Update();
    }

    /// <summary>
    /// Raised for each line worth parsing that belongs to the running game, with the line's time, so that the recorder
    /// can write what it says.
    /// </summary>
    public event Action<GameLogEvent>? EventRead;

    /// <summary>Whether the job is on.</summary>
    public bool IsReading => _job.IsActive;

    /// <summary>
    /// Turns the job on while the game runs and its folder is known, and starts afresh at each new run of the
    /// game, so that the log it writes is read from its start. Called at each start and stop of the game, as
    /// <c>GameDetection.Changed</c> raises them.
    /// </summary>
    public void Update()
    {
        var started = _startedAt();
        if (started != _since)
        {
            _since = started;
            _reader.Reset();
            _unboundAt = null;
            _warned = false;
        }

        _job.IsActive = started is not null && _install() is not null;
    }

    /// <summary>
    /// Reads the log once more, so that its last lines are not lost, and turns the job off, as at the app's
    /// shutdown (docs/app.md "Shutting Down").
    /// </summary>
    public void Stop()
    {
        Read();
        _job.IsActive = false;
    }

    /// <summary>
    /// The job: reads what the log gained and publishes what its lines say. A log that is not there yet, as
    /// at the game's first seconds, gives nothing.
    /// </summary>
    internal void Read()
    {
        if (_since is not { } since || _install() is not { } install)
        {
            return;
        }

        try
        {
            _reader.Read(Path.Combine(install.Folder, FileName), line => Handle(line, since));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_warned)
            {
                _warned = true;
                _log.Warning($"Game.log can't be read: {AppLog.Describe(e)}");
            }

            return;
        }

        _warned = false;
    }

    private void Handle(string line, DateTimeOffset since)
    {
        if (GameLogParser.Parse(line) is not { } found || found.Time < since)
        {
            return;
        }

        var time = found.Time;
        EventRead?.Invoke(found);
        switch (found.Kind)
        {
            case GameLogKind.LoadingScreenOpened or GameLogKind.LeftServer:
                Status(GameSignals.Loading, time);
                break;
            case GameLogKind.JoinedServer:
                Status(GameSignals.Loading, time);
                // The zones are announced afresh at each join, so that they are unknown until then.
                Forget(GameSignals.Armistice);
                Forget(GameSignals.MonitoredSpace);
                break;
            case GameLogKind.MenuReady:
                Status(GameSignals.Menu, time);
                break;
            case GameLogKind.InGame:
                Status(GameSignals.InGame, time);
                break;
            case GameLogKind.ArmisticeEntered:
                Publish(GameSignals.Armistice, GameSignals.Inside, time);
                break;
            case GameLogKind.ArmisticeLeft:
                Publish(GameSignals.Armistice, GameSignals.Outside, time);
                break;
            case GameLogKind.MonitoredSpaceEntered:
                Publish(GameSignals.MonitoredSpace, GameSignals.Inside, time);
                break;
            case GameLogKind.MonitoredSpaceLeft:
                Publish(GameSignals.MonitoredSpace, GameSignals.Outside, time);
                break;
            case GameLogKind.ShipCalled:
                ResetShip(time, toStartState: true);
                break;
            case GameLogKind.QuantumTargeted:
                Publish(GameSignals.QuantumDrive, GameSignals.Targeted, time);
                break;
            case GameLogKind.QuantumArrived:
                Publish(GameSignals.QuantumDrive, GameSignals.Idle, time);
                break;
            case GameLogKind.PlayerUnbound:
                _unboundAt = time;
                break;
            case GameLogKind.ClientSpawned:
                if (_unboundAt is { } unbound && time - unbound <= RespawnWindow)
                {
                    ResetShip(time, toStartState: false);
                }

                _unboundAt = null;
                break;
        }
    }

    /// <summary>
    /// Sets <c>game_status</c>, which the process claims for the game source, so that the log's phase is
    /// shown until the process says the game stopped.
    /// </summary>
    private void Status(string state, DateTimeOffset time) =>
        _layer.Publish(GameSignals.GameStatus, state, SignalSource.Game, time);

    private void Publish(string id, string state, DateTimeOffset time)
    {
        if (!_layer.IsClaimed(id))
        {
            _layer.Publish(id, state, SignalSource.Game, time);
        }
    }

    private void Forget(string id)
    {
        if (!_layer.IsClaimed(id))
        {
            _layer.Forget(id);
        }
    }

    /// <summary>
    /// A new ship, or a respawn, leaves the ship's signals as they were: each goes to its start state, as assumed
    /// state, for a ship just called, or to unknown after a respawn, since the player is no longer in the ship.
    /// A signal telemetry claims is left to it, and one a press set after the line is left as the press set it.
    /// </summary>
    private void ResetShip(DateTimeOffset time, bool toStartState)
    {
        foreach (var id in GameSignals.ShipSignals)
        {
            if (_layer.IsClaimed(id) || _layer.Value(id) is { } shown && shown.Time > time)
            {
                continue;
            }

            if (toStartState && _layer.Signal(id).StartState is { } start)
            {
                _layer.Publish(id, start, SignalSource.Assumed, time);
            }
            else
            {
                _layer.Forget(id);
            }
        }
    }
}
