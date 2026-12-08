using Mags.App;
using Mags.GameState;
using Mags.Ledger;
using Mags.Logging;
using Mags.Protocol;
using Mags.Scheduling;

namespace Mags.Tests.App;

public sealed class EarningsWatchTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext InFlight = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = false };

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly ManualTime _time = new(T0.AddMinutes(30));
    private readonly Scheduler _scheduler;
    private readonly List<AppMessage.EarningsReading> _sent = [];
    private readonly EarningsWatch _watch;
    private readonly List<Action> _posted = [];
    private int _loads;

    private readonly List<LedgerRecord> _records =
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.Balance, Time = T0, Value = 1_000, At = InFlight, Session = T0 },
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(10), Value = 51_000, At = InFlight, Session = T0 },
    ];

    public EarningsWatchTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _scheduler = new Scheduler(new Dispatcher(_log), _time, _log);
        _watch = new EarningsWatch(
            _ =>
            {
                _loads++;
                return Task.FromResult<IReadOnlyList<LedgerRecord>>([.. _records]);
            },
            () => T0,
            TimeZoneInfo.Utc,
            _time,
            _scheduler,
            _posted.Add,
            _sent.Add,
            _log);
    }

    /// <summary>Waits for the working-out, then runs what it posted, as the app's loop would.</summary>
    private async Task WorkedAsync()
    {
        await _watch.Working;
        foreach (var posted in _posted.ToArray())
        {
            posted();
        }

        _posted.Clear();
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task Watching_TurnedOn_WorksTheReadingOutAndSendsIt()
    {
        _watch.Watching = true;
        _scheduler.RunDue(_time.GetUtcNow());
        await WorkedAsync();

        // 50,000 over half an hour.
        var expected = new AppMessage.EarningsReading(100_000, null, new LastRunReading(ActivityName.Contract, 50_000));
        Assert.Equal([expected], _sent);
        Assert.Equal(expected, _watch.Now);
    }

    [Fact]
    public async Task Update_TheSameReading_IsNotSentAgain()
    {
        _watch.Watching = true;
        _scheduler.RunDue(_time.GetUtcNow());
        await WorkedAsync();

        _time.Advance(EarningsWatch.Interval);
        _scheduler.RunDue(_time.GetUtcNow());
        await WorkedAsync();

        // 50,000 over 31 minutes rounds to 96,800, so the minute's run sends the new rate.
        Assert.Equal(2, _sent.Count);
        Assert.Equal(96_800, _sent[1].RatePerHour);

        _watch.Update();
        await WorkedAsync();
        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task Balance_AChangeWhileWatching_WorksTheReadingOutAgain()
    {
        _watch.Watching = true;
        _scheduler.RunDue(_time.GetUtcNow());
        await WorkedAsync();
        var loads = _loads;

        _watch.Balance(new ReadingValue(51_000, T0));
        await WorkedAsync();
        _watch.Balance(new ReadingValue(51_000, T0));
        await WorkedAsync();

        Assert.Equal(loads + 1, _loads);
    }

    [Fact]
    public async Task Balance_WhileNotWatching_ReadsNothing()
    {
        _watch.Balance(new ReadingValue(51_000, T0));
        await WorkedAsync();

        Assert.Equal(0, _loads);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Watching_TurnedOff_ForgetsTheReading()
    {
        _watch.Watching = true;
        _scheduler.RunDue(_time.GetUtcNow());
        await WorkedAsync();

        _watch.Watching = false;

        Assert.Equal(AppMessage.EarningsReading.None, _watch.Now);
        Assert.Null(_scheduler.RunDue(_time.GetUtcNow()));
    }
}
