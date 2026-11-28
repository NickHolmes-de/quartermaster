using Quartermaster.Game;
using Quartermaster.Game.GameLog;

namespace Quartermaster.Ledger;

/// <summary>
/// Turns what the game does into the ledger's raw records, and queues them for the writer (docs/ledger.md "The
/// Raw Events"). This part writes the run's lifecycle: the game and the app starting and stopping, and the
/// session's phases from <c>Game.log</c>. Everything here runs on the dispatcher.
/// </summary>
internal sealed class Recorder
{
    /// <summary>
    /// How far before the game's process started a <c>game.start</c> may be written, for the app to still take it
    /// as the one it saw: the detection checks every 5 seconds.
    /// </summary>
    private static readonly TimeSpan SameRun = TimeSpan.FromSeconds(10);

    private const string Inside = "inside";
    private const string Outside = "outside";

    private readonly LedgerWriter _writer;
    private readonly GameDetection _detection;
    private readonly Func<GameInstall?, string?> _versionOf;
    private readonly TimeProvider _time;
    private readonly DateTimeOffset _startedAt;

    private bool _running;
    private string? _channel;
    private string? _version;
    private string? _build;
    private bool _quit;
    private PendingStart? _pendingStart;
    private DateTimeOffset? _contextFrom;
    private string? _armistice;
    private string? _monitored;
    private string? _jurisdiction;
    private string? _destination;
    private DateTimeOffset? _session;
    private bool _inGame;
    private DateTimeOffset? _logSeenUpTo;
    private DateTimeOffset? _lastRunStart;
    private DateTimeOffset? _openSession;

    /// <param name="version">The game's version from its executable, for an install; null when it can't be read.</param>
    public Recorder(LedgerWriter writer, GameDetection detection, Func<GameInstall?, string?> version, TimeProvider time)
    {
        _writer = writer;
        _detection = detection;
        _versionOf = version;
        _time = time;
        _startedAt = time.GetUtcNow();
    }

    /// <summary>
    /// Reads the ledger as it was when the app started, so that a log read again from its start writes nothing
    /// twice, and a session the app left open is taken up again when the same run of the game goes on
    /// (docs/ledger.md "Crashes and Gaps").
    /// </summary>
    public void Resume(IReadOnlyList<LedgerRecord> existing)
    {
        _logSeenUpTo = existing
            .Where(record => record.Kind is LedgerKinds.SessionStart or LedgerKinds.SessionInGame or LedgerKinds.SessionEnd)
            .Select(record => (DateTimeOffset?)record.Time)
            .Max();

        var last = existing.Where(record => record.Kind is LedgerKinds.GameStart or LedgerKinds.GameStop).ToList();
        _lastRunStart = last is [.., { Kind: LedgerKinds.GameStart } start] ? start.Time : null;
        _openSession = LedgerSessions.Derive(existing) is [.., { IsCutShort: true } cut] ? cut.Start : null;
    }

    /// <summary>The game started or stopped, as <c>GameDetection.Changed</c> raises it.</summary>
    public void Update()
    {
        if (_detection.IsRunning && !_running)
        {
            Started();
        }
        else if (!_detection.IsRunning && _running)
        {
            Stopped();
        }
    }

    /// <summary>
    /// A line of <c>Game.log</c> that says something about the session. A line the ledger has already, from
    /// before the app started again, is not written twice.
    /// </summary>
    public void LogEvent(GameLogEvent line)
    {
        if (!_running)
        {
            return;
        }

        if (line.Kind == GameLogKind.BuildNamed)
        {
            _build = line.Text;
            WriteStart();
            return;
        }

        // What the log says of the zones, the destination and the quit is followed for every line, those the
        // ledger has already included, so that the context is right once the app has caught up.
        Follow(line);
        if (line.Time <= _logSeenUpTo)
        {
            return;
        }

        switch (line.Kind)
        {
            case GameLogKind.JoinedServer:
                _session = line.Time;
                _inGame = false;
                Write(LedgerKinds.SessionStart, line.Time);
                break;
            case GameLogKind.InGame when _session is not null && !_inGame:
                _inGame = true;
                Write(LedgerKinds.SessionInGame, line.Time, spawn: line.Text);
                break;
            case GameLogKind.LeftServer when _session is not null:
                EndSession(SessionEnds.Left, line.Time);
                break;
            case GameLogKind.Quit when _session is not null:
                EndSession(SessionEnds.Quit, line.Time);
                break;
            case GameLogKind.ArmisticeEntered or GameLogKind.ArmisticeLeft when _session is not null:
                Write(LedgerKinds.Zone, line.Time, zone: Zones.Armistice);
                break;
            case GameLogKind.MonitoredSpaceEntered or GameLogKind.MonitoredSpaceLeft when _session is not null:
                Write(LedgerKinds.Zone, line.Time, zone: Zones.Monitored);
                break;
            case GameLogKind.JurisdictionEntered when _session is not null:
                Write(LedgerKinds.Zone, line.Time, zone: Zones.Jurisdiction);
                break;
            case GameLogKind.ShipCalled when _session is not null:
                Write(LedgerKinds.ShipCalled, line.Time);
                break;
            case GameLogKind.QuantumTargeted when _session is not null:
                Write(LedgerKinds.Quantum, line.Time, state: QuantumStates.Targeted, destination: line.Text);
                break;
            case GameLogKind.QuantumArrived when _session is not null:
                Write(LedgerKinds.Quantum, line.Time, state: QuantumStates.Arrived);
                break;
        }
    }

    /// <summary>
    /// Keeps the part of the context that the log alone gives (docs/ledger.md "The Context"): the zones are
    /// unknown at each join until the first notification, and the destination stands until the next target or
    /// the session's end.
    /// </summary>
    private void Follow(GameLogEvent line)
    {
        switch (line.Kind)
        {
            case GameLogKind.JoinedServer:
                ForgetContext();
                break;
            case GameLogKind.ArmisticeEntered:
                _armistice = Inside;
                break;
            case GameLogKind.ArmisticeLeft:
                _armistice = Outside;
                break;
            case GameLogKind.MonitoredSpaceEntered:
                _monitored = Inside;
                break;
            case GameLogKind.MonitoredSpaceLeft:
                _monitored = Outside;
                break;
            case GameLogKind.JurisdictionEntered:
                _jurisdiction = line.Text;
                break;
            case GameLogKind.QuantumTargeted:
                _destination = line.Text;
                break;
            case GameLogKind.Quit:
                _quit = true;
                break;
        }
    }

    private void ForgetContext()
    {
        _armistice = null;
        _monitored = null;
        _jurisdiction = null;
        _destination = null;
    }

    private LedgerContext? Context(DateTimeOffset time)
    {
        // A line from before the app took over was not seen as it happened, so it has no context.
        if (_session is null || (_contextFrom is { } from && time < from))
        {
            return null;
        }

        if (_armistice is null && _monitored is null && _jurisdiction is null && _destination is null)
        {
            return null;
        }

        return new LedgerContext
        {
            Armistice = _armistice,
            Monitored = _monitored,
            Jurisdiction = _jurisdiction,
            Destination = _destination,
        };
    }

    /// <summary>
    /// The app stops, by Quit or the end of the Windows session: while the game runs it writes <c>app.stop</c>,
    /// so that a session cut short by a shutdown is told apart from one the player left.
    /// </summary>
    public void Stop()
    {
        if (_running)
        {
            Write(LedgerKinds.AppStop, Now());
        }
    }

    private void Started()
    {
        _running = true;
        var install = _detection.Install;
        _channel = install?.Channel;
        _version = _versionOf(install);
        _build = null;
        _quit = false;
        _contextFrom = null;
        ForgetContext();
        var processStart = _detection.StartedAt ?? Now();

        // The session the app left open belongs to this run of the game only when the app saw the run start.
        var sameRun = _lastRunStart is { } seen && seen >= processStart - SameRun;
        _session = sameRun ? _openSession : null;
        _inGame = _session is not null;

        if (processStart < _startedAt)
        {
            var now = Now();
            Write(LedgerKinds.AppStart, now);

            // The log is read again from its start, so lines before this one were not seen as they happened.
            _contextFrom = now;
        }
        else
        {
            // Held until the log's first line names the build, so that game.start can keep it. Anything
            // else written meanwhile writes it first, so that it stays the first record of the run.
            _pendingStart = new PendingStart(Now(), install?.Channel, _version);
        }
    }

    private void Stopped()
    {
        var now = Now();
        if (_session is not null)
        {
            EndSession(SessionEnds.GameStopped, now);
        }

        Write(LedgerKinds.GameStop, now, quit: _quit);
        _running = false;
        _channel = null;
        _version = null;
        _build = null;
        _inGame = false;
    }

    private void EndSession(string how, DateTimeOffset time)
    {
        Write(LedgerKinds.SessionEnd, time, how: how);
        _session = null;
        _inGame = false;
        ForgetContext();
    }

    /// <summary>
    /// The game's version for the records (DATA-12): the channel and the executable's version, or when that can't
    /// be read, the channel and the log's build, and the channel alone until the log's first line is read.
    /// </summary>
    private string? Game =>
        _version is not null ? $"{_channel} {_version}" :
        _build is not null ? (_channel is null ? $"build {_build}" : $"{_channel} build {_build}") :
        _channel;

    private void WriteStart()
    {
        if (_pendingStart is not { } start)
        {
            return;
        }

        _pendingStart = null;
        _writer.Add(new LedgerRecord
        {
            Kind = LedgerKinds.GameStart,
            Time = start.Time,
            Game = Game,
            Channel = start.Channel,
            Version = start.Version,
            Build = _build,
        });
    }

    private readonly record struct PendingStart(DateTimeOffset Time, string? Channel, string? Version);

    private DateTimeOffset Now()
    {
        var now = _time.GetUtcNow();
        return new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
    }

    private void Write(
        string kind,
        DateTimeOffset time,
        string? how = null,
        string? spawn = null,
        string? zone = null,
        string? state = null,
        string? destination = null,
        bool? quit = null)
    {
        WriteStart();
        _writer.Add(new LedgerRecord
        {
            Kind = kind,
            Time = time,
            Game = Game,
            Session = _session,
            At = Context(time),
            How = how,
            Spawn = spawn,
            Zone = zone,
            State = state,
            Destination = destination,
            Quit = quit,
        });
    }
}
