using Mags.GameState;
using Mags.Logging;
using Mags.Scheduling;

namespace Mags.Ledger;

/// <summary>
/// Turns what the game does into the ledger's raw records, and queues them for the writer (docs/ledger.md "The
/// Raw Events"). It takes the game only as <see cref="GameEvent"/>s, so that it knows no source. It holds
/// the run and the session, and hands the rest to its parts: <see cref="LogContext"/> for the zones and the
/// destination, <see cref="LandingDebounce"/> for the stops, and a <see cref="RefillWatch"/> for each fuel.
/// Everything here runs on the dispatcher.
/// </summary>
public sealed class Recorder
{
    /// <summary>
    /// How far before the game's process started a <c>game.start</c> may be written, for the app to still take it
    /// as the one it saw: the detection checks every 5 seconds.
    /// </summary>
    private static readonly TimeSpan SameRun = TimeSpan.FromSeconds(10);

    /// <summary>How far apart a route line and its target line may be: the log gives them the same time.</summary>
    private static readonly TimeSpan RouteBeside = TimeSpan.FromSeconds(1);

    /// <summary>The name of the job that confirms a stop and a refill once they have held (docs/ledger-legs.md "The Ship's Fuel").</summary>
    public const string JobName = "Ledger stops";

    private readonly ScheduledJob _confirm;
    private readonly LogContext _log = new();
    private readonly LandingDebounce _landing = new();
    private readonly FuelLevel _hydrogen = new();
    private readonly FuelLevel _quantum = new();
    private readonly LedgerWriter _writer;
    private readonly TimeProvider _time;
    private readonly AppLog _appLog;
    private readonly DateTimeOffset _startedAt;

    // The contracts of this run of the game, by ID: their definitions and whether one was taken (docs/ledger-runs.md "A Contract").
    private readonly Dictionary<Guid, KnownContract> _contracts = [];

    // The accepts not written before that came at one moment, counted for the app's log.
    private DateTimeOffset? _acceptsAt;
    private int _acceptsCount;

    private bool _running;

    // Whether the app has stopped the recorder, after which nothing more is taken.
    private bool _stopped;
    private string? _channel;
    private string? _version;
    private string? _build;
    private bool _quit;
    private PendingStart? _pendingStart;
    private HeldTarget? _held;
    private DateTimeOffset? _contextFrom;
    private bool _telemetryUp;
    private ShipFacts _facts;
    private ContractFacts? _contract;
    private DateTimeOffset? _session;
    private bool _inGame;
    private DateTimeOffset? _logSeenUpTo;
    private DateTimeOffset? _lastRunStart;
    private DateTimeOffset? _openSession;

    /// <summary>
    /// The start of the session the player is in now, as its <c>session.start</c> names it; null while in none, so that a
    /// session the ledger holds cut short, as after a crash, is never taken for the one going on.
    /// </summary>
    public DateTimeOffset? Session => _session;

    /// <param name="scheduler">Runs the job that confirms a stop and a refill, which is on only while one waits to be confirmed.</param>
    /// <param name="log">The app's log, which is told only counts: how many contracts were accepted at one moment.</param>
    public Recorder(LedgerWriter writer, TimeProvider time, Scheduler scheduler, AppLog log)
    {
        _confirm = scheduler.Add(JobName, TimeSpan.FromSeconds(1), Confirm);
        _writer = writer;
        _time = time;
        _appLog = log;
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
                or LedgerKinds.Zone or LedgerKinds.Quantum or LedgerKinds.ShipCalled
                or LedgerKinds.Purchase or LedgerKinds.Blueprint or LedgerKinds.ShipLost or LedgerKinds.Kill or LedgerKinds.Claim
                || record is { Kind: LedgerKinds.Contract, Source: ContractSources.Log })
            .Select(record => (DateTimeOffset?)record.Time)
            .Max();

        var last = existing.Where(record => record.Kind is LedgerKinds.GameStart or LedgerKinds.GameStop).ToList();
        _lastRunStart = last is [.., { Kind: LedgerKinds.GameStart } start] ? start.Time : null;
        _openSession = LedgerSessions.Derive(existing) is [.., { IsCutShort: true } cut] ? cut.Start : null;
    }

    /// <summary>
    /// Takes one thing the game did, and hands it to the part that owns it. Every input but the game's start is
    /// ignored while the game is not running, and every input once the app has stopped the recorder, so that nothing
    /// follows <c>app.stop</c>. The switch is an expression, not a statement, so that a case the union gains is a
    /// compile error until it is handled here.
    /// </summary>
    public void Take(GameEvent input)
    {
        if (_stopped || (!_running && input is not GameStarted))
        {
            return;
        }

        // A held target waits only for its route line: any other input that is no telemetry reading or contract line writes it first.
        if (input is not (RouteCalculated or ShipFacts or ContractTracked or StreamChanged or BalanceRead or FuelRead or ContractAccepted or ContractEnded or ObjectiveMarked))
        {
            Release(start: null);
        }

        // The accepts of one moment are counted until a line of the log other than a contract's comes.
        if (input is not (ContractAccepted or ContractEnded or ObjectiveMarked or ShipFacts or ContractTracked or StreamChanged or BalanceRead or FuelRead))
        {
            CountAccepts();
        }

        Action take = input switch
        {
            GameStarted game => () => Started(game),
            GameStopped => Stopped,
            BuildNamed build => () => Build(build),
            ServerJoined joined => () => Joined(joined),
            InUniverse inGame => () => InGame(inGame),
            ServerLeft left => () => Ended(SessionEnds.Left, left.Time),
            GameQuit quit => () => Quit(quit),
            ArmisticeCrossed zone => () => Zone(_log.Cross(zone), zone.Time),
            MonitoredCrossed zone => () => Zone(_log.Cross(zone), zone.Time),
            JurisdictionEntered zone => () => Zone(_log.Cross(zone), zone.Time),
            QuantumTargeted target => () => Target(target),
            RouteCalculated route => () => Routed(route),
            QuantumArrived arrived => () => Arrived(arrived),
            ShipCalled call => () => ShipCall(call),
            ShipFacts facts => () => Facts(facts),
            ContractTracked contract => () => Contract(contract),
            StreamChanged stream => stream.Up ? StreamUp : StreamDown,
            BalanceRead balance => () => Balance(balance),
            FuelRead fuel => () => Fuel(fuel),
            ContractAccepted accepted => () => Accepted(accepted),
            ContractEnded ended => () => Ended(ended),
            ObjectiveMarked marked => () => Marked(marked),
            Purchased purchased => () => FromLog(new()
            {
                Kind = LedgerKinds.Purchase,
                Time = Truncate(purchased.Time),
                Shop = purchased.Shop,
                Item = purchased.Item,
                Quantity = purchased.Quantity,
                ClientPrice = purchased.ClientPrice,
            }),
            BlueprintReceived blueprint => () => FromLog(new() { Kind = LedgerKinds.Blueprint, Time = Truncate(blueprint.Time), Item = blueprint.Item }),
            ShipLost lost => () => FromLog(new() { Kind = LedgerKinds.ShipLost, Time = Truncate(lost.Time), ShipClass = lost.ShipClass, Reason = lost.Reason }),
            ShipKilled killed => () => FromLog(new() { Kind = LedgerKinds.Kill, Time = Truncate(killed.Time), ShipClass = killed.ShipClass }),
            Claimed claimed => () => FromLog(new() { Kind = LedgerKinds.Claim, Time = Truncate(claimed.Time) }),
        };
        take();
    }

    /// <summary>
    /// A record of one of the log's other lines (docs/ledger.md "The Log's Other Records"), written within a session
    /// with only its own fields (DATA-3), once: a line written before a restart is not written again.
    /// </summary>
    private void FromLog(LedgerRecord record)
    {
        if (!SeenBefore(record.Time) && _session is not null)
        {
            Write(record);
        }
    }

    /// <summary>
    /// <c>Contract Accepted</c>: the first of a contract in this run of the game writes <c>taken</c>, and one the game
    /// announces again writes nothing (docs/ledger-runs.md "A Contract"). A line written before a restart is not written again, but still
    /// counts as the contract's taking.
    /// </summary>
    private void Accepted(ContractAccepted accepted)
    {
        if (accepted.Contract is not { } id)
        {
            return;
        }

        var known = Known(id);
        if (SeenBefore(accepted.Time))
        {
            known.Taken = true;
            return;
        }

        if (_session is null)
        {
            return;
        }

        // Every accept of one moment is counted, those the game announces again included.
        if (_acceptsAt is { } at && Beside(at, accepted.Time))
        {
            _acceptsCount++;
        }
        else
        {
            CountAccepts();
            _acceptsCount = 1;
        }

        _acceptsAt = accepted.Time;
        if (known.Taken)
        {
            return;
        }

        known.Taken = true;
        WriteContract(ContractStates.Taken, id, known, accepted.Time);
    }

    /// <summary>
    /// <c>&lt;EndMission&gt;</c>: writes the contract's end, with its state, once in a run of the game (docs/ledger-runs.md "A Contract"). A line
    /// written before a restart is not written again, but still counts as the contract's end.
    /// </summary>
    private void Ended(ContractEnded ended)
    {
        if (ended.Contract is not { } id)
        {
            return;
        }

        var known = Known(id);
        if (known.Ended || SeenBefore(ended.Time))
        {
            known.Ended = true;
            return;
        }

        if (_session is null)
        {
            return;
        }

        known.Ended = true;

        var state = ended.End switch
        {
            ContractEnding.Completed => ContractStates.Completed,
            ContractEnding.Failed => ContractStates.Failed,
            ContractEnding.Abandoned => ContractStates.Abandoned,
            ContractEnding.Ended => ContractStates.Ended,
            _ => throw new ArgumentOutOfRangeException(nameof(ended), ended.End, "Not an end the recorder knows."),
        };
        WriteContract(state, id, known, ended.Time);
    }

    /// <summary>
    /// The objective marker: the contract's definition and its ID are kept for the run of the game, and written on each
    /// of its records from now on (docs/ledger-runs.md "A Contract" and "A Contract's Faction"). It writes nothing itself.
    /// </summary>
    private void Marked(ObjectiveMarked marked)
    {
        if (marked.Contract is not { } id)
        {
            return;
        }

        var known = Known(id);
        known.Definition = marked.Definition ?? known.Definition;
        known.DefinitionId = marked.DefinitionId ?? known.DefinitionId;
    }

    private KnownContract Known(Guid id)
    {
        if (!_contracts.TryGetValue(id, out var known))
        {
            known = new KnownContract();
            _contracts.Add(id, known);
        }

        return known;
    }

    private void WriteContract(string state, Guid id, KnownContract known, DateTimeOffset time) =>
        Write(new()
        {
            Kind = LedgerKinds.Contract,
            Time = Truncate(time),
            State = state,
            Contract = id.ToString("D"),
            Definition = known.Definition,
            DefinitionId = known.DefinitionId?.ToString("D"),
            Source = ContractSources.Log,
        });

    /// <summary>
    /// Tells the app's log how many accepts came at the moment just passed, when there were several, as a count only,
    /// so that how often the game announces held contracts again can be seen (docs/ledger-runs.md "A Contract").
    /// </summary>
    private void CountAccepts()
    {
        if (_acceptsCount > 1)
        {
            _appLog.Info(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Ledger: {_acceptsCount} contracts accepted at one moment."));
        }

        _acceptsAt = null;
        _acceptsCount = 0;
    }

    /// <summary>What the recorder knows of one contract in this run of the game.</summary>
    private sealed class KnownContract
    {
        public string? Definition { get; set; }

        public Guid? DefinitionId { get; set; }

        public bool Taken { get; set; }

        public bool Ended { get; set; }
    }

    /// <summary>The log's first line names the build, which <c>game.start</c> waits for.</summary>
    private void Build(BuildNamed build)
    {
        _build = build.Build;
        GameChanged();
        WriteStart();
    }

    /// <summary>
    /// Whether the ledger has a line of the log already, from before the app started again, so that it is not
    /// written twice. What the log says of the zones, the destination and the quit is followed for every line all
    /// the same, so that the context is right once the app has caught up.
    /// </summary>
    private bool SeenBefore(DateTimeOffset time) => time <= _logSeenUpTo;

    private void Joined(ServerJoined joined)
    {
        // The zones are unknown at each join until the first notification (docs/ledger.md "The Context").
        _log.Forget();
        if (SeenBefore(joined.Time))
        {
            return;
        }

        _session = joined.Time;
        _inGame = false;
        Write(new() { Kind = LedgerKinds.SessionStart, Time = joined.Time });
    }

    private void InGame(InUniverse inGame)
    {
        if (!SeenBefore(inGame.Time) && _session is not null && !_inGame)
        {
            _inGame = true;
            Write(new() { Kind = LedgerKinds.SessionInGame, Time = inGame.Time, Spawn = inGame.Spawn });
        }
    }

    private void Quit(GameQuit quit)
    {
        _quit = true;
        Ended(SessionEnds.Quit, quit.Time);
    }

    /// <summary>A leave or a quit ends the session, as <paramref name="how"/>.</summary>
    private void Ended(string how, DateTimeOffset time)
    {
        if (!SeenBefore(time) && _session is not null)
        {
            EndSession(how, time);
        }
    }

    /// <summary>Writes a zone crossed, which <see cref="LogContext"/> has followed and named.</summary>
    private void Zone(string name, DateTimeOffset time)
    {
        if (!SeenBefore(time) && _session is not null)
        {
            Write(new() { Kind = LedgerKinds.Zone, Time = time, Zone = name });
        }
    }

    /// <summary>
    /// The destination stands until the next target or the session's end. The record holds the start of the route line
    /// beside the target line (docs/ledger.md "The Context"): one just before it is taken now, and else the record is
    /// held for one just after it.
    /// </summary>
    private void Target(QuantumTargeted target)
    {
        _log.Follow(target);
        if (SeenBefore(target.Time) || _session is null)
        {
            return;
        }

        var record = new LedgerRecord { Kind = LedgerKinds.Quantum, Time = target.Time, State = QuantumStates.Targeted, Destination = target.Destination };
        _held = new HeldTarget(record with { Game = Game, Session = _session }, Seen(target.Time) ? CurrentContext() : null);
        if (_log.Route is { } route && Beside(route.Time, target.Time))
        {
            Release(route.Start);
        }
    }

    /// <summary>A route line: its start is the held target's when it is beside it, and else the target has none.</summary>
    private void Routed(RouteCalculated route)
    {
        _log.Follow(route);
        Release(_held is { } held && Beside(held.Record.Time, route.Time) ? route.Start : null);
    }

    /// <summary>
    /// Whether a route line and a target line at these times are a pair, in either order: the log gives them the same
    /// time, give or take <see cref="RouteBeside"/>. The callout of fuel for the trip pairs them by the same rule.
    /// </summary>
    public static bool Beside(DateTimeOffset one, DateTimeOffset other) => (one - other).Duration() <= RouteBeside;

    /// <summary>
    /// Writes the held target, if any, with the context it had when it was set and the route's <paramref name="start"/>;
    /// null when the next line of the log was no route line.
    /// </summary>
    private void Release(string? start)
    {
        if (_held is not { } held)
        {
            return;
        }

        _held = null;
        WriteStart();
        _writer.Add(held.Record with { At = held.Context is { } at ? Kept(at with { Start = start }) : null });
    }

    /// <summary>A target set, with its context then, waiting for its route line.</summary>
    private readonly record struct HeldTarget(LedgerRecord Record, LedgerContext? Context);

    private void Arrived(QuantumArrived arrived)
    {
        if (!SeenBefore(arrived.Time) && _session is not null)
        {
            Write(new() { Kind = LedgerKinds.Quantum, Time = arrived.Time, State = QuantumStates.Arrived });
        }
    }

    private void ShipCall(ShipCalled call)
    {
        if (!SeenBefore(call.Time) && _session is not null)
        {
            Write(new() { Kind = LedgerKinds.ShipCalled, Time = call.Time });
        }
    }

    /// <summary>The telemetry stream answers (docs/ledger.md "Crashes and Gaps").</summary>
    private void StreamUp()
    {
        if (_telemetryUp)
        {
            return;
        }

        _telemetryUp = true;
        Write(new() { Kind = LedgerKinds.Telemetry, Time = Now(), State = TelemetryStates.Up });
    }

    /// <summary>
    /// The stream has ended: the ship's fields and the fuels are unknown from now, and the first balance after it
    /// answers again is recorded, so that a change made meanwhile is found.
    /// </summary>
    private void StreamDown()
    {
        if (!_telemetryUp)
        {
            return;
        }

        _telemetryUp = false;
        ForgetTelemetry();
        Write(new() { Kind = LedgerKinds.Telemetry, Time = Now(), State = TelemetryStates.Down });
    }

    /// <summary>
    /// What the player and the ship are, when it differs from the last time: the context changes with it, and a
    /// change of the movement state, of whether a ship is known, or of the ship's power is written.
    /// </summary>
    private void Facts(ShipFacts facts)
    {
        var before = _facts;
        _facts = facts;
        if (facts.Ship is null)
        {
            // The ship is gone, so its fuel is read afresh the next time the player sits down.
            _hydrogen.Unseat();
            _quantum.Unseat();
        }

        var at = Truncate(facts.Time);
        _landing.Observe(facts.Landed, at);
        Waiting();
        if (_session is null)
        {
            return;
        }

        if (before.Seat != facts.Seat || (before.Ship is null) != (facts.Ship is null))
        {
            Write(new() { Kind = LedgerKinds.Seat, Time = at });
        }

        if (before.Power is { } was && facts.Power is { } now && was != now)
        {
            Write(new() { Kind = LedgerKinds.Power, Time = at });
        }
    }

    private void Contract(ContractTracked contract)
    {
        var before = _contract;
        _contract = contract.Contract;
        if (_session is not null)
        {
            WriteContract(before, contract.Contract, Truncate(contract.Time));
        }
    }

    /// <summary>
    /// A tracked contract appears, goes, or has more objectives done (docs/ledger-runs.md "A Contract"). With no ID in the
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
        Write(new()
        {
            Kind = LedgerKinds.Contract,
            Time = time,
            State = state,
            Title = contract.Title,
            Issuer = contract.Issuer,
            Objectives = contract.Done is null && contract.Total is null ? null : new LedgerObjectives { Done = contract.Done, Total = contract.Total },
            Source = ContractSources.Telemetry,
        });

    /// <summary>
    /// The job: writes a stop that has held for <see cref="LandingDebounce.Hold"/>, and a refill whose fuel has not
    /// risen for <see cref="RefillWatch.Settle"/>, each with the time it began.
    /// </summary>
    public void Confirm()
    {
        var now = Now();
        if (_landing.Confirm(now) is { } landing && _session is not null)
        {
            Write(new() { Kind = LedgerKinds.Landing, Time = Truncate(landing) });
        }

        foreach (var fuel in (ReadOnlySpan<FuelLevel>)[_hydrogen, _quantum])
        {
            if (fuel.Refill.Confirm(now) is not { } refill)
            {
                continue;
            }

            if (_session is not null)
            {
                Write(new() { Kind = LedgerKinds.Fuel, Time = Truncate(refill), Why = FuelReasons.Refill });
            }

            Refilled?.Invoke(fuel == _hydrogen ? FuelKind.Hydrogen : FuelKind.Quantum, Truncate(refill));
        }

        Waiting();
    }

    /// <summary>
    /// A refill confirmed, with its fuel and the time of its last rise, raised on the dispatcher in or out of a session,
    /// so that the callouts count a refill by the ledger's one rule (docs/voice-callouts.md "Hydrogen at This Burn").
    /// </summary>
    public event Action<FuelKind, DateTimeOffset>? Refilled;

    /// <summary>Whether the job is on: only while a stop or a refill waits to be confirmed, so that it costs nothing otherwise.</summary>
    public bool IsConfirming => _confirm.IsActive;

    /// <summary>Turns the job on or off to match what waits.</summary>
    private void Waiting() =>
        _confirm.IsActive = _running && (_landing.IsWaiting || _hydrogen.Refill.IsWaiting || _quantum.Refill.IsWaiting);

    /// <summary>
    /// The balance reading changed, or turned unknown. Every known value is written, so that the ledger holds
    /// the balance whole and a change across a gap is found (docs/ledger.md "An Entry").
    /// </summary>
    private void Balance(BalanceRead balance)
    {
        if (balance.Value is { } known)
        {
            Write(new() { Kind = LedgerKinds.Balance, Time = Truncate(known.Time), Value = (long)Math.Round(known.Number) });
        }
    }

    /// <summary>
    /// A fuel reading changed (docs/ledger-legs.md "The Ship's Fuel"). It is kept for the context, and watched for a
    /// refill.
    /// </summary>
    private void Fuel(FuelRead reading)
    {
        var fuel = reading.Fuel switch
        {
            FuelKind.Hydrogen => _hydrogen,
            FuelKind.Quantum => _quantum,
            _ => throw new ArgumentOutOfRangeException(nameof(reading), reading.Fuel, "Not a fuel the recorder knows."),
        };
        fuel.Read(reading.Value);
        fuel.Refill.Observe(reading.Value, _landing.Landed == true, _facts.Power == true);
        Waiting();
    }

    /// <summary>
    /// One fuel's level for the context, and its refill watch. A fuel the stream has not sent above 0 since the
    /// player sat down is not a reading.
    /// </summary>
    private sealed class FuelLevel
    {
        private double? _level;
        private bool _seen;

        public RefillWatch Refill { get; } = new();

        /// <summary>The level, to 3 places, for the context; null while it is not a reading.</summary>
        public double? Context => _seen ? _level : null;

        public void Read(Sample? value)
        {
            _level = value is { } known ? Math.Round(known.Number, 3) : null;
            _seen |= _level > 0;
        }

        /// <summary>The player left the ship, so the next one's fuel is read afresh.</summary>
        public void Unseat() => _seen = false;

        public void Forget()
        {
            _level = null;
            _seen = false;
            Refill.Reset();
        }
    }

    private void ForgetTelemetry()
    {
        _facts = default;
        _contract = null;
        _hydrogen.Forget();
        _quantum.Forget();
        _landing.Reset();
        Waiting();
    }

    private LedgerContext? Context(DateTimeOffset time) => Seen(time) ? Kept(CurrentContext()) : null;

    /// <summary>Whether a record at <paramref name="time"/> has a context: a line from before the app took over was not seen as it happened.</summary>
    private bool Seen(DateTimeOffset time) => _session is not null && !(_contextFrom is { } from && time < from);

    /// <summary>A context, or null when nothing in it is known, so that the record leaves it out.</summary>
    private static LedgerContext? Kept(LedgerContext context) => context == LedgerContext.Empty ? null : context;

    private LedgerContext CurrentContext() =>
        new()
        {
            Seat = _facts.Seat,
            Role = _facts.Role,
            Ship = _facts.Ship,
            Landed = _landing.Landed,
            Contract = _contract is { } contract ? new LedgerContractRef { Title = contract.Title, Issuer = contract.Issuer } : null,
            Power = _facts.Power,
            Hydrogen = _hydrogen.Context,
            Quantum = _quantum.Context,
            Armistice = _log.Armistice,
            Monitored = _log.Monitored,
            Jurisdiction = _log.Jurisdiction,
            Destination = _log.Destination,
        };

    /// <summary>
    /// The app stops, by Quit or the end of the Windows session: while the game runs it writes <c>app.stop</c>,
    /// so that a session cut short by a shutdown is told apart from one the player left. Nothing is taken after it.
    /// </summary>
    public void Stop()
    {
        if (_running && !_stopped)
        {
            Release(start: null);
            CountAccepts();
            Write(new() { Kind = LedgerKinds.AppStop, Time = Now() });
        }

        _stopped = true;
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
        GameChanged();
        _quit = false;
        _contextFrom = null;
        _telemetryUp = false;
        ForgetTelemetry();
        _log.Forget();
        _contracts.Clear();
        var processStart = game.ProcessStart ?? Now();

        // The session the app left open belongs to this run of the game only when the app saw the run start.
        var sameRun = _lastRunStart is { } seen && seen >= processStart - SameRun;
        _session = sameRun ? _openSession : null;
        _inGame = _session is not null;

        if (processStart < _startedAt)
        {
            var now = Now();
            Write(new() { Kind = LedgerKinds.AppStart, Time = now });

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
        var now = Now();

        // The stream ends with the game, usually a moment after the process is gone.
        StreamDown();
        if (_session is not null)
        {
            EndSession(SessionEnds.GameStopped, now);
        }

        Write(new() { Kind = LedgerKinds.GameStop, Time = now, Quit = _quit });
        _running = false;
        ForgetTelemetry();
        _contracts.Clear();
        _channel = null;
        _version = null;
        _build = null;
        GameChanged();
        _inGame = false;
    }

    private void EndSession(string how, DateTimeOffset time)
    {
        Write(new() { Kind = LedgerKinds.SessionEnd, Time = time, How = how });
        _session = null;
        _inGame = false;
        _log.Forget();
    }

    /// <summary>
    /// The game's version for the records (DATA-12): the channel and the executable's version, or when that can't
    /// be read, the channel and the log's build, and the channel alone until the log's first line is read.
    /// </summary>
    private string? Game { get; set; }

    /// <summary>Builds <see cref="Game"/> again, once each time the channel, the version or the build changes.</summary>
    private void GameChanged() =>
        Game =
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
    private static DateTimeOffset Truncate(DateTimeOffset time) => LedgerRecord.ToLedgerTime(time);

    /// <summary>
    /// Queues a record of a kind, with its own fields, stamped with the game's version, the session and the context
    /// at its time. A held <c>game.start</c> is written first, so that it stays the first record of the run.
    /// </summary>
    private void Write(LedgerRecord record)
    {
        WriteStart();
        _writer.Add(record with { Game = Game, Session = _session, At = Context(record.Time) });
    }
}
