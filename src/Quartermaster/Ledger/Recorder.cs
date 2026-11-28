using Quartermaster.Scheduling;

namespace Quartermaster.Ledger;

/// <summary>
/// Turns what the game does into the ledger's raw records, and queues them for the writer (docs/ledger.md "The
/// Raw Events"). It takes the game only as <see cref="GameEvent"/>s (ADR 0010), so that it knows no source.
/// Everything here runs on the dispatcher.
/// </summary>
internal sealed class Recorder
{
    /// <summary>
    /// How far before the game's process started a <c>game.start</c> may be written, for the app to still take it
    /// as the one it saw: the detection checks every 5 seconds.
    /// </summary>
    private static readonly TimeSpan SameRun = TimeSpan.FromSeconds(10);

    /// <summary>The name of the job that confirms a stop and a refill once they have held (docs/ledger.md "The Ship's Fuel").</summary>
    public const string JobName = "Ledger stops";

    /// <summary>How long <c>is_landed</c> must hold before it counts: it flickers for a frame at touchdown.</summary>
    public static readonly TimeSpan LandedHold = TimeSpan.FromSeconds(2);

    /// <summary>How long a fuel must not rise before a refill is taken as over.</summary>
    public static readonly TimeSpan RefillSettle = TimeSpan.FromSeconds(5);

    /// <summary>The smallest total rise of a fuel, as a fraction of the tank, that is a refill.</summary>
    private const double RefillRise = 0.02;

    /// <summary>
    /// How much of a step a rise may fall short of and still count, since a <c>float</c> that rose by 0.02 is a
    /// hair less in a double.
    /// </summary>
    private const double RiseTolerance = 1e-3;

    private const string Inside = "inside";
    private const string Outside = "outside";

    private readonly ScheduledJob _confirm;
    private readonly FuelWatch _hydrogenWatch = new();
    private readonly FuelWatch _quantumWatch = new();
    private readonly LedgerWriter _writer;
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
    private bool _telemetryUp;
    private ShipFacts _facts;
    private ContractFacts? _contract;
    private double? _hydrogen;
    private double? _quantum;
    private bool _hydrogenSeen;
    private bool _quantumSeen;
    private bool? _landed;
    private (bool Value, DateTimeOffset Since)? _landedCandidate;
    private DateTimeOffset? _session;
    private bool _inGame;
    private DateTimeOffset? _logSeenUpTo;
    private DateTimeOffset? _lastRunStart;
    private DateTimeOffset? _openSession;

    /// <param name="scheduler">Runs the job that confirms a stop and a refill, which is on only while one waits to be confirmed.</param>
    public Recorder(LedgerWriter writer, TimeProvider time, Scheduler scheduler)
    {
        _confirm = scheduler.Add(JobName, TimeSpan.FromSeconds(1), Confirm);
        _writer = writer;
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
        // Only the kinds the log writes: a telemetry record can be newer than a log line not yet read when the
        // app stopped, which would then be skipped.
        _logSeenUpTo = existing
            .Where(record => record.Kind is LedgerKinds.SessionStart or LedgerKinds.SessionInGame or LedgerKinds.SessionEnd
                or LedgerKinds.Zone or LedgerKinds.Quantum or LedgerKinds.ShipCalled)
            .Select(record => (DateTimeOffset?)record.Time)
            .Max();

        var last = existing.Where(record => record.Kind is LedgerKinds.GameStart or LedgerKinds.GameStop).ToList();
        _lastRunStart = last is [.., { Kind: LedgerKinds.GameStart } start] ? start.Time : null;
        _openSession = LedgerSessions.Derive(existing) is [.., { IsCutShort: true } cut] ? cut.Start : null;
    }

    /// <summary>
    /// Takes one thing the game did. The switch is an expression, not a statement, so that a case the union gains is
    /// a compile error until it is handled here.
    /// </summary>
    public void Take(GameEvent input)
    {
        Action take = input switch
        {
            GameStarted game => () => Started(game),
            GameStopped => Stopped,
            BuildNamed build => () => Build(build),
            SessionPhase phase => () => Phase(phase),
            ZoneCrossed zone => () => Zone(zone),
            QuantumJump jump => () => Jump(jump),
            ShipCalled call => () => ShipCall(call),
            ShipFacts facts => () => Facts(facts),
            ContractTracked contract => () => Contract(contract),
            StreamChanged stream => stream.Up ? StreamUp : StreamDown,
            BalanceRead balance => () => Balance(balance),
            FuelRead fuel => () => Fuel(fuel),
        };
        take();
    }

    /// <summary>The log's first line names the build, which <c>game.start</c> waits for.</summary>
    private void Build(BuildNamed build)
    {
        if (!_running)
        {
            return;
        }

        _build = build.Build;
        WriteStart();
    }

    /// <summary>
    /// Whether the ledger has a line of the log already, from before the app started again, so that it is not
    /// written twice. What the log says of the zones, the destination and the quit is followed for every line all
    /// the same, so that the context is right once the app has caught up.
    /// </summary>
    private bool SeenBefore(DateTimeOffset time) => time <= _logSeenUpTo;

    private void Phase(SessionPhase phase)
    {
        if (!_running)
        {
            return;
        }

        if (phase.Phase == PhaseKind.Joined)
        {
            // The zones are unknown at each join until the first notification (docs/ledger.md "The Context").
            ForgetContext();
        }
        else if (phase.Phase == PhaseKind.Quit)
        {
            _quit = true;
        }

        if (SeenBefore(phase.Time))
        {
            return;
        }

        switch (phase.Phase)
        {
            case PhaseKind.Joined:
                _session = phase.Time;
                _inGame = false;
                Write(LedgerKinds.SessionStart, phase.Time);
                break;
            case PhaseKind.InGame when _session is not null && !_inGame:
                _inGame = true;
                Write(LedgerKinds.SessionInGame, phase.Time, spawn: phase.Spawn);
                break;
            case PhaseKind.Left when _session is not null:
                EndSession(SessionEnds.Left, phase.Time);
                break;
            case PhaseKind.Quit when _session is not null:
                EndSession(SessionEnds.Quit, phase.Time);
                break;
        }
    }

    private void Zone(ZoneCrossed zone)
    {
        if (!_running)
        {
            return;
        }

        var state = zone.Inside ? Inside : Outside;
        string name;
        switch (zone.Zone)
        {
            case ZoneKind.Armistice:
                _armistice = state;
                name = Zones.Armistice;
                break;
            case ZoneKind.Monitored:
                _monitored = state;
                name = Zones.Monitored;
                break;
            default:
                _jurisdiction = zone.Jurisdiction;
                name = Zones.Jurisdiction;
                break;
        }

        if (!SeenBefore(zone.Time) && _session is not null)
        {
            Write(LedgerKinds.Zone, zone.Time, zone: name);
        }
    }

    /// <summary>The destination stands until the next target or the session's end.</summary>
    private void Jump(QuantumJump jump)
    {
        if (!_running)
        {
            return;
        }

        if (!jump.Arrived)
        {
            _destination = jump.Destination;
        }

        if (SeenBefore(jump.Time) || _session is null)
        {
            return;
        }

        if (jump.Arrived)
        {
            Write(LedgerKinds.Quantum, jump.Time, state: QuantumStates.Arrived);
        }
        else
        {
            Write(LedgerKinds.Quantum, jump.Time, state: QuantumStates.Targeted, destination: jump.Destination);
        }
    }

    private void ShipCall(ShipCalled call)
    {
        if (_running && !SeenBefore(call.Time) && _session is not null)
        {
            Write(LedgerKinds.ShipCalled, call.Time);
        }
    }

    /// <summary>The telemetry stream answers (docs/ledger.md "Crashes and Gaps").</summary>
    private void StreamUp()
    {
        if (!_running || _telemetryUp)
        {
            return;
        }

        _telemetryUp = true;
        Write(LedgerKinds.Telemetry, Now(), state: TelemetryStates.Up);
    }

    /// <summary>
    /// The stream has ended: the ship's fields and the fuels are unknown from now, and the first balance after it
    /// answers again is recorded, so that a change made meanwhile is found.
    /// </summary>
    private void StreamDown()
    {
        if (!_running || !_telemetryUp)
        {
            return;
        }

        _telemetryUp = false;
        ForgetTelemetry();
        Write(LedgerKinds.Telemetry, Now(), state: TelemetryStates.Down);
    }

    /// <summary>
    /// What the player and the ship are, when it differs from the last time: the context changes with it, and a
    /// change of the movement state, of whether a ship is known, or of the ship's power is written.
    /// </summary>
    private void Facts(ShipFacts facts)
    {
        if (!_running)
        {
            return;
        }

        var before = _facts;
        _facts = facts;
        if (facts.Ship is null)
        {
            // The ship is gone, so its fuel is read afresh the next time the player sits down.
            _hydrogenSeen = false;
            _quantumSeen = false;
        }

        var at = Truncate(facts.Time);
        FollowLanded(facts.Landed, at);
        if (_session is null)
        {
            return;
        }

        if (before.Seat != facts.Seat || (before.Ship is null) != (facts.Ship is null))
        {
            Write(LedgerKinds.Seat, at);
        }

        if (before.Power is { } was && facts.Power is { } now && was != now)
        {
            Write(LedgerKinds.Power, at);
        }
    }

    private void Contract(ContractTracked contract)
    {
        if (!_running)
        {
            return;
        }

        var before = _contract;
        _contract = contract.Contract;
        if (_session is not null)
        {
            WriteContract(before, contract.Contract, Truncate(contract.Time));
        }
    }

    /// <summary>
    /// A tracked contract appears, goes, or has more objectives done (docs/ledger.md "A Contract"). With no ID in the
    /// stream, its title and giver pair its records.
    /// </summary>
    private void WriteContract(ContractFacts? before, ContractFacts? now, DateTimeOffset time)
    {
        if (before is not null && (now is null || now.Title != before.Title || now.Issuer != before.Issuer))
        {
            WriteContract(ContractStates.Untracked, before, time);
        }

        if (now is not null && (before is null || before.Title != now.Title || before.Issuer != now.Issuer || before.Done != now.Done))
        {
            WriteContract(ContractStates.Tracked, now, time);
        }
    }

    private void WriteContract(string state, ContractFacts contract, DateTimeOffset time) =>
        Write(
            LedgerKinds.Contract,
            time,
            state: state,
            title: contract.Title,
            issuer: contract.Issuer,
            objectives: contract.Done is null && contract.Total is null ? null : new LedgerObjectives { Done = contract.Done, Total = contract.Total },
            source: ContractSources.Telemetry);

    /// <summary>
    /// <c>is_landed</c> counts once it has held for <see cref="LandedHold"/>, so that the flicker at touchdown is no
    /// stop. The first value after the ship was unknown sets the state and is no stop: sitting down in a landed ship
    /// arrives nowhere.
    /// </summary>
    private void FollowLanded(bool? landed, DateTimeOffset time)
    {
        if (landed is not { } value)
        {
            _landed = null;
            _landedCandidate = null;
        }
        else if (value == _landed)
        {
            _landedCandidate = null;
        }
        else if (_landedCandidate is not { } candidate || candidate.Value != value)
        {
            _landedCandidate = (value, time);
        }

        Waiting();
    }

    /// <summary>
    /// The job: writes a stop that has held for <see cref="LandedHold"/>, and a refill whose fuel has not risen for
    /// <see cref="RefillSettle"/>, each with the time it began.
    /// </summary>
    public void Confirm()
    {
        var now = Now();
        if (_landedCandidate is { } candidate && now - candidate.Since >= LandedHold)
        {
            var departed = _landed is not null;
            _landed = candidate.Value;
            _landedCandidate = null;
            if (departed && _session is not null)
            {
                Write(LedgerKinds.Landing, Truncate(candidate.Since));
            }
        }

        foreach (var watch in new[] { _hydrogenWatch, _quantumWatch })
        {
            if (watch.Rising && now - watch.LastRise >= RefillSettle)
            {
                watch.Rising = false;
                if (watch.Latest - watch.From >= RefillRise * (1 - RiseTolerance) && _session is not null)
                {
                    Write(LedgerKinds.Fuel, Truncate(watch.LastRise), why: FuelReasons.Refill);
                }
            }
        }

        Waiting();
    }

    /// <summary>Whether the job is on: only while a stop or a refill waits to be confirmed, so that it costs nothing otherwise.</summary>
    public bool IsConfirming => _confirm.IsActive;

    /// <summary>Turns the job on or off to match what waits.</summary>
    private void Waiting() =>
        _confirm.IsActive = _running && (_landedCandidate is not null || _hydrogenWatch.Rising || _quantumWatch.Rising);

    /// <summary>
    /// The balance reading changed, or turned unknown. Every known value is written, so that the ledger holds
    /// the balance whole and a change across a gap is found (docs/ledger.md "An Entry").
    /// </summary>
    private void Balance(BalanceRead balance)
    {
        if (_running && balance.Value is { } known)
        {
            Write(LedgerKinds.Balance, Truncate(known.Time), balance: (long)Math.Round(known.Number));
        }
    }

    /// <summary>
    /// A fuel reading changed (docs/ledger.md "The Ship's Fuel"). It is kept for the context, and watched for a refill:
    /// a rise while landed, between two readings made with the power on, since a reading that comes back with the
    /// power is no refill.
    /// </summary>
    private void Fuel(FuelRead fuel)
    {
        var fraction = fuel.Value is { } known ? Math.Round(known.Number, 3) : (double?)null;
        FuelWatch watch;
        if (fuel.Fuel == FuelKind.Hydrogen)
        {
            _hydrogen = fraction;
            _hydrogenSeen |= fraction > 0;
            watch = _hydrogenWatch;
        }
        else
        {
            _quantum = fraction;
            _quantumSeen |= fraction > 0;
            watch = _quantumWatch;
        }

        if (fuel.Value is not { } now)
        {
            watch.Reset();
            Waiting();
            return;
        }

        var powered = _facts.Power == true;
        if (_landed != true)
        {
            watch.Rising = false;
        }
        else if (watch.Previous is { } previous && watch.PreviousPowered && powered && now.Number > previous)
        {
            if (!watch.Rising)
            {
                watch.Rising = true;
                watch.From = previous;
            }

            watch.LastRise = now.Time;
        }

        watch.Previous = now.Number;
        watch.PreviousPowered = powered;
        watch.Latest = now.Number;
        Waiting();
    }

    /// <summary>What is known of one fuel's refill: its last reading, and the rise that may be one.</summary>
    private sealed class FuelWatch
    {
        public double? Previous { get; set; }

        public bool PreviousPowered { get; set; }

        public double Latest { get; set; }

        public bool Rising { get; set; }

        public double From { get; set; }

        public DateTimeOffset LastRise { get; set; }

        public void Reset()
        {
            Previous = null;
            PreviousPowered = false;
            Rising = false;
        }
    }

    private void ForgetTelemetry()
    {
        _facts = default;
        _contract = null;
        _hydrogen = null;
        _quantum = null;
        _hydrogenSeen = false;
        _quantumSeen = false;
        _landed = null;
        _landedCandidate = null;
        _hydrogenWatch.Reset();
        _quantumWatch.Reset();
        Waiting();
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

        var context = new LedgerContext
        {
            Seat = _facts.Seat,
            Role = _facts.Role,
            Ship = _facts.Ship,
            Landed = _landed,
            Contract = _contract is { } contract ?new LedgerContractRef { Title = contract.Title, Issuer = contract.Issuer } : null,
            Power = _facts.Power,

            // A fuel the stream has not sent above 0 since the player sat down is not a reading.
            Hydrogen = _hydrogenSeen ? _hydrogen : null,
            Quantum = _quantumSeen ? _quantum : null,
            Armistice = _armistice,
            Monitored = _monitored,
            Jurisdiction = _jurisdiction,
            Destination = _destination,
        };
        return context is
        {
            Seat: null, Role: null, Ship: null, Landed: null, Power: null, Hydrogen: null, Quantum: null,
            Armistice: null, Monitored: null, Jurisdiction: null, Destination: null, Contract: null,
        }
            ? null
            : context;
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

    private void Started(GameStarted game)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        _channel = game.Channel;
        _version = game.Version;
        _build = null;
        _quit = false;
        _contextFrom = null;
        _telemetryUp = false;
        ForgetTelemetry();
        ForgetContext();
        var processStart = game.ProcessStart ?? Now();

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
            _pendingStart = new PendingStart(Now(), game.Channel, _version);
        }
    }

    private void Stopped()
    {
        if (!_running)
        {
            return;
        }

        var now = Now();

        // The stream ends with the game, usually a moment after the process is gone.
        StreamDown();
        if (_session is not null)
        {
            EndSession(SessionEnds.GameStopped, now);
        }

        Write(LedgerKinds.GameStop, now, quit: _quit);
        _running = false;
        ForgetTelemetry();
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

    private DateTimeOffset Now() => Truncate(_time.GetUtcNow());

    /// <summary>A time to the millisecond, in UTC, as the ledger holds it.</summary>
    private static DateTimeOffset Truncate(DateTimeOffset time) =>
        new(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    private void Write(
        string kind,
        DateTimeOffset time,
        string? how = null,
        string? spawn = null,
        string? zone = null,
        string? state = null,
        string? destination = null,
        bool? quit = null,
        long? balance = null,
        string? why = null,
        string? title = null,
        string? issuer = null,
        LedgerObjectives? objectives = null,
        string? source = null)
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
            Value = balance,
            Why = why,
            Title = title,
            Issuer = issuer,
            Objectives = objectives,
            Source = source,
        });
    }
}
