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

    private readonly LedgerWriter _writer;
    private readonly GameDetection _detection;
    private readonly Func<GameInstall?, string?> _version;
    private readonly TimeProvider _time;
    private readonly DateTimeOffset _startedAt;

    private bool _running;
    private string? _game;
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
        _version = version;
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
        if (!_running || line.Time <= _logSeenUpTo)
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
                Write(LedgerKinds.SessionInGame, line.Time);
                break;
            case GameLogKind.LeftServer when _session is not null:
                EndSession(SessionEnds.Left, line.Time);
                break;
        }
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
        var version = _version(install);
        _game = install is null ? null : version is null ? install.Channel : $"{install.Channel} {version}";
        var processStart = _detection.StartedAt ?? Now();

        // The session the app left open belongs to this run of the game only when the app saw the run start.
        var sameRun = _lastRunStart is { } seen && seen >= processStart - SameRun;
        _session = sameRun ? _openSession : null;
        _inGame = _session is not null;

        if (processStart < _startedAt)
        {
            Write(LedgerKinds.AppStart, Now());
        }
        else
        {
            Write(LedgerKinds.GameStart, Now(), channel: install?.Channel, version: version);
        }
    }

    private void Stopped()
    {
        var now = Now();
        if (_session is not null)
        {
            EndSession(SessionEnds.GameStopped, now);
        }

        Write(LedgerKinds.GameStop, now);
        _running = false;
        _game = null;
        _inGame = false;
    }

    private void EndSession(string how, DateTimeOffset time)
    {
        Write(LedgerKinds.SessionEnd, time, how: how);
        _session = null;
        _inGame = false;
    }

    private DateTimeOffset Now()
    {
        var now = _time.GetUtcNow();
        return new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
    }

    private void Write(string kind, DateTimeOffset time, string? channel = null, string? version = null, string? how = null)
    {
        _writer.Add(new LedgerRecord
        {
            Kind = kind,
            Time = time,
            Game = _game,
            Session = _session,
            Channel = channel,
            Version = version,
            How = how,
        });
    }
}
