using Quartermaster.GameState;
using Quartermaster.Logging;
using Quartermaster.Scheduling;

namespace Quartermaster.Game.GameLog;

/// <summary>The lines of one run of the game's log, by what was made of them (GAME-10).</summary>
/// <param name="Lines">The lines read whole, each counted once more as an event, of no known kind, or without a time.</param>
/// <param name="Events">Lines of a known kind, a request or its answer included, though only an answer that confirms makes an event.</param>
/// <param name="Unrecognised">Lines with a time and of no known kind, which were skipped.</param>
/// <param name="NoTime">Lines without a time, which were skipped.</param>
/// <param name="Dropped">Lines dropped by the reader as too long or not valid UTF-8, which are not in <paramref name="Lines"/>.</param>
/// <param name="ZoneCrossings">
/// The events among <paramref name="Events"/> that are an armistice zone or monitored space entered or left, or a
/// jurisdiction entered, counted so that a game in another language, whose notices the parser may not know, shows as
/// none (docs/game-log-lines.md "Zones").
/// </param>
internal readonly record struct GameLogCounts(long Lines, long Events, long Unrecognised, long NoTime, long Dropped, long ZoneCrossings = 0);

/// <summary>
/// Tails <c>Game.log</c> and feeds the lines of docs/game-log-lines.md and docs/game-log-travel.md into the game-state layer as a source more
/// trusted than assumed state (docs/game-log.md "Tailing", docs/game.md "The Game-State Layer"). The read is a
/// scheduled job that runs throughout each run of the game, since the ledger needs every session. It reads only
/// the bytes the file gained, and each value takes the time of its log line, so that it is ordered correctly
/// against the presses in between. A signal that telemetry claims is left to it. Everything here runs on the
/// dispatcher.
/// </summary>
public sealed class GameLogSource
{
    public const string JobName = "Game.log read";

    /// <summary>The name of the log in the channel's folder.</summary>
    public const string FileName = "Game.log";

    /// <summary>
    /// How long after the unbind a spawn still makes a respawn. The log shows up to 5 s (docs/game-log-lines.md "A
    /// Death and the Respawn").
    /// </summary>
    public static readonly TimeSpan RespawnWindow = TimeSpan.FromSeconds(15);

    private readonly GameStateLayer _layer;
    private readonly Func<GameInstall?> _install;

    /// <summary>The install the log's path was last made for, and the path, so that a read each second makes none.</summary>
    private (GameInstall Install, string Path)? _logPath;

    /// <summary>The log's path in <paramref name="install"/>'s folder, made once for each install.</summary>
    private string LogPath(GameInstall install)
    {
        // Compared as the record it is, so that an install found again, equal to the last, keeps its path.
        if (_logPath is not { } cached || cached.Install != install)
        {
            cached = (install, Path.Combine(install.Folder, FileName));
            _logPath = cached;
        }

        return cached.Path;
    }
    private readonly Func<DateTimeOffset?> _startedAt;
    private readonly AppLog _log;
    private readonly GameLogReader _reader = new();
    private readonly GameLogParser _parser = new();
    private readonly List<GameLogEvent> _events = [];
    private readonly GameLogReader.LineHandler _take;
    private readonly ScheduledJob _job;

    private DateTimeOffset? _since;
    private DateTimeOffset? _unboundAt;

    /// <summary>
    /// Whether the player died on this server since their last respawn, so that an unbind and a spawn with no death
    /// before them, as when the player is moved, is no respawn.
    /// </summary>
    private bool _died;

    private bool _warned;
    private GameLogCounts _counts = new(0, 0, 0, 0, 0);
    private long _droppedLogged;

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
        _take = Take;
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
            LogCounts();
            _since = started;
            _reader.Reset();
            _parser.Reset(started);
            _unboundAt = null;
            _died = false;
            _warned = false;
        }

        _job.IsActive = started is not null && _install() is not null;
    }

    /// <summary>
    /// Reads the log once more, so that its last lines are not lost, a final one without a line end included, and
    /// turns the job off, as at the app's shutdown (docs/app.md "Shutting Down").
    /// </summary>
    public void Stop()
    {
        Read(final: true);
        _job.IsActive = false;
        LogCounts();
    }

    /// <summary>How many lines of this run of the game's log were read, by what was made of them (GAME-10).</summary>
    internal GameLogCounts Counts => _counts with { Dropped = _reader.Dropped - _droppedLogged };

    /// <summary>
    /// Writes the counts of the run's lines to the app's log, as counts only (DATA-5), and starts them afresh, so that a
    /// patch that changes the log shows as lines of no known kind rather than as silence.
    /// </summary>
    private void LogCounts()
    {
        var counts = Counts;
        if (counts.Lines + counts.Dropped > 0)
        {
            _log.Info($"Game.log gave {counts.Lines} lines: {counts.Events} events, {counts.Unrecognised} lines of no known kind, {counts.NoTime} without a time, and {counts.Dropped} dropped as too long or not UTF-8, with {counts.ZoneCrossings} zone crossings among the events");
        }

        _counts = new GameLogCounts(0, 0, 0, 0, 0);
        _droppedLogged = _reader.Dropped;
    }

    /// <summary>
    /// The job: reads what the log gained and publishes what its lines say. A log that is not there yet, as
    /// at the game's first seconds, gives nothing. Each line is parsed and counted as the reader gives it, and
    /// only its event is kept, so that a line that matches nothing costs no allocation. The events are handed
    /// out after the read, so that only the file's I/O is a failure to read it, and a subscriber that fails
    /// can't stop the read part-way through what the file gained.
    /// </summary>
    internal void Read() => Read(final: false);

    /// <param name="final">Whether a last line without a line end is handed out too, as at the stop.</param>
    private void Read(bool final)
    {
        if (_since is not { } since || _install() is not { } install)
        {
            return;
        }

        _events.Clear();
        try
        {
            _reader.Read(LogPath(install), _take);
            _warned = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_warned)
            {
                _warned = true;
                _log.Warning($"Game.log can't be read: {AppLog.Describe(e)}");
            }
        }

        if (final)
        {
            _reader.Flush(_take);
        }

        // A read that failed part-way has moved the offset past the lines it gave, so that they go out too.
        foreach (var found in _events)
        {
            Handle(found, since);
        }

        _events.Clear();
    }

    /// <summary>Counts a line by what it is, and keeps its event.</summary>
    private void Take(ReadOnlySpan<char> line)
    {
        switch (_parser.Parse(line, out var found))
        {
            case ParsedLine.NoEvent:
                // A line of a known kind, counted as an event, that gives none of its own.
                _counts = _counts with { Lines = _counts.Lines + 1, Events = _counts.Events + 1 };
                break;
            case ParsedLine.Event:
                _counts = _counts with
                {
                    Lines = _counts.Lines + 1,
                    Events = _counts.Events + 1,
                    ZoneCrossings = _counts.ZoneCrossings + (IsZoneCrossing(found.Kind) ? 1 : 0),
                };
                _events.Add(found);
                break;
            case ParsedLine.Unrecognised:
                _counts = _counts with { Lines = _counts.Lines + 1, Unrecognised = _counts.Unrecognised + 1 };
                break;
            case ParsedLine.NoTime:
                _counts = _counts with { Lines = _counts.Lines + 1, NoTime = _counts.NoTime + 1 };
                break;
        }
    }

    private static bool IsZoneCrossing(GameLogKind kind) =>
        kind is GameLogKind.ArmisticeEntered or GameLogKind.ArmisticeLeft or GameLogKind.MonitoredSpaceEntered
            or GameLogKind.MonitoredSpaceLeft or GameLogKind.JurisdictionEntered;

    private void Handle(GameLogEvent found, DateTimeOffset since)
    {
        if (found.Time < since)
        {
            return;
        }

        Raise(found);
        try
        {
            Feed(found);
        }
        catch (Exception e)
        {
            _log.Error("Feeding a Game.log event to the game-state layer failed", e);
        }
    }

    /// <summary>
    /// Hands the event to each subscriber in turn, so that one that fails is logged and the others, and the next
    /// line, still get theirs.
    /// </summary>
    private void Raise(GameLogEvent found)
    {
        if (EventRead is not { } handlers)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action<GameLogEvent>)handler)(found);
            }
            catch (Exception e)
            {
                _log.Error("A subscriber to Game.log's events failed", e);
            }
        }
    }

    private void Feed(GameLogEvent found)
    {
        var time = found.Time;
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
                // A death on the server left is no reason for a respawn on this one.
                _died = false;
                _unboundAt = null;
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
            case GameLogKind.PlayerDied:
                // Only that one happened, never the lines' values (DATA-5), so that the in-game checks can find it.
                _log.Info("Game.log shows a death");
                _died = true;
                break;
            case GameLogKind.ClientSpawned:
                if (_unboundAt is { } unbound && time - unbound <= RespawnWindow)
                {
                    if (_died)
                    {
                        _log.Info("Game.log shows a respawn, so the ship's signals are unknown");
                        ResetShip(time, toStartState: false);
                        _died = false;
                    }
                    else
                    {
                        // The pair comes when the player is moved too, as at a shared contract's acceptance.
                        _log.Info("Game.log shows an unbind and a spawn with no death before them, so no respawn");
                    }
                }

                _unboundAt = null;
                break;
        }
    }

    /// <summary>
    /// Sets <c>game_status</c> in the one <see cref="SignalSource.Game"/> slot it shares with
    /// <c>GameDetection</c>. That is safe because the process claims the signal for the game source: the newest of
    /// the two is shown, a phase from the log while the game runs, and the process's <c>not_running</c> at its
    /// stop, which comes after every line of the run.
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

    private void Forget(string id) => _layer.Forget(id, SignalSource.Game);

    /// <summary>
    /// A new ship, or a respawn, leaves the ship's signals as they were: each goes to its start state, as assumed
    /// state, for a ship just called, or to unknown after a respawn, since the player is no longer in the ship.
    /// The layer leaves a signal telemetry claims to it, and one a press set after the line as the press set it.
    /// </summary>
    private void ResetShip(DateTimeOffset time, bool toStartState)
    {
        if (toStartState)
        {
            _layer.ResetToStart(GameSignals.ShipSignals, time);
        }
        else
        {
            _layer.ResetToUnknown(GameSignals.ShipSignals, time);
        }
    }
}
