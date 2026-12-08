using Mags.GameState;
using Mags.Ledger;
using Mags.Logging;
using Mags.Protocol;
using Mags.Scheduling;

namespace Mags.App;

/// <summary>
/// The earnings panel's reading (docs/overlay.md "Earnings"): worked out off the dispatcher from the ledger's derivation,
/// as the debriefs read it, at each change of the balance and once a minute, since the rate and the open run's age move
/// with time alone, and sent when its value changes. It is worked out only while <see cref="Watching"/>, so that the
/// ledger is read for nobody while no overlay shows it.
/// </summary>
internal sealed class EarningsWatch
{
    /// <summary>How often the reading is worked out while nothing else changes it.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> _load;
    private readonly TimeZoneInfo _local;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly Action<AppMessage.EarningsReading> _send;
    private readonly AppLog _log;
    private readonly Func<ContractFactions>? _factions;
    private readonly Func<DateTimeOffset?> _session;
    private readonly ScheduledJob _job;
    private readonly Lock _gate = new();
    private bool _watching;
    private double? _balance;

    // Counted up each time watching turns on or off, on the dispatcher, so that a reading worked out before is dropped.
    private int _generation;

    // Whether a working-out runs, whether another is wanted once it ends, and the session and generation the latest ask
    // was made for; under the gate.
    private bool _running;
    private bool _again;
    private DateTimeOffset? _askedSession;
    private int _askedGeneration;

    /// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
    /// <param name="session">The session the player is in now, read on the dispatcher: <see cref="Recorder.Session"/>.</param>
    /// <param name="post">Posts to the dispatcher, unless the shutdown has begun.</param>
    /// <param name="send">Sends the reading, on the dispatcher, to a UI connected with the overlay on.</param>
    /// <param name="factions">The universe's files' factions of contracts now, as the debriefs take them.</param>
    public EarningsWatch(
        Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
        Func<DateTimeOffset?> session,
        TimeZoneInfo local,
        TimeProvider time,
        Scheduler scheduler,
        Action<Action> post,
        Action<AppMessage.EarningsReading> send,
        AppLog log,
        Func<ContractFactions>? factions = null)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _session = session;
        _load = load;
        _local = local;
        _time = time;
        _post = post;
        _send = send;
        _log = log;
        _factions = factions;

        // The job runs at once as it becomes active, then once a minute.
        _job = scheduler.Add("earnings reading", Interval, Update);
    }

    /// <summary>The reading last worked out, which a UI is sent as it connects; on the dispatcher.</summary>
    public AppMessage.EarningsReading Now { get; private set; } = AppMessage.EarningsReading.None;

    /// <summary>The last working-out handed off the dispatcher, so that a test can wait for it.</summary>
    internal Task Working { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Whether the reading is worked out: while a UI is connected with the overlay on and the game runs, on the
    /// dispatcher. Turning on works it out at once, through the minute's job, which runs as it becomes active; turning
    /// off forgets it, so that a stale figure is never sent.
    /// </summary>
    public bool Watching
    {
        get => _watching;
        set
        {
            if (value == _watching)
            {
                return;
            }

            _watching = value;
            _generation++;
            _job.IsActive = value;
            if (!value)
            {
                Now = AppMessage.EarningsReading.None;
            }
        }
    }

    /// <summary>A new balance, on the dispatcher: a change works the reading out again, while watching.</summary>
    public void Balance(ReadingValue? value)
    {
        if (value is null || value.Number == _balance)
        {
            return;
        }

        _balance = value.Number;
        if (_watching)
        {
            Update();
        }
    }

    /// <summary>
    /// Works the reading out off the dispatcher, one at a time: one asked for while another runs follows it, so that a
    /// burst of balance changes reads the ledger at most twice. The session is read now, on the dispatcher, and the
    /// latest ask's is the one worked out. A failure is logged by its type.
    /// </summary>
    public void Update()
    {
        lock (_gate)
        {
            _askedSession = _session();
            _askedGeneration = _generation;
            if (_running)
            {
                _again = true;
                return;
            }

            _running = true;
        }

        Working = Task.Run(WorkAsync);
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            DateTimeOffset? session;
            int generation;
            lock (_gate)
            {
                (session, generation) = (_askedSession, _askedGeneration);
            }

            try
            {
                var records = await _load(CancellationToken.None);
                var report = LedgerMeasures.Report(records, _local, _factions?.Invoke());
                var reading = Reading(LedgerEarnings.Now(report, session, _time.GetUtcNow()));
                _post(() => Show(reading, generation));
            }
            catch (Exception e)
            {
                _log.Error("The earnings reading could not be worked out", e);
            }

            lock (_gate)
            {
                if (!_again)
                {
                    _running = false;
                    return;
                }

                _again = false;
            }
        }
    }

    /// <summary>
    /// On the dispatcher: keeps the reading and sends it when it changed, unless watching stopped or started again since
    /// it was asked for, so that a figure from before is never sent to the UI that came after.
    /// </summary>
    private void Show(AppMessage.EarningsReading reading, int generation)
    {
        if (!_watching || generation != _generation || reading == Now)
        {
            return;
        }

        Now = reading;
        _send(reading);
    }

    /// <summary>The protocol's reading of the ledger's figures.</summary>
    internal static AppMessage.EarningsReading Reading(EarningsNow earnings) => new(
        earnings.RatePerHour,
        earnings.Open is { } open ? new OpenRunReading(Activity(open.Activity), open.Spent, open.Minutes) : null,
        earnings.Last is { } last ? new LastRunReading(Activity(last.Activity), last.Profit) : null);

    private static ActivityName Activity(RunActivity activity) =>
        activity == RunActivity.Trade ? ActivityName.Trade
        : activity == RunActivity.Mining ? ActivityName.Mining
        : activity == RunActivity.Salvage ? ActivityName.Salvage
        : ActivityName.Contract;
}
