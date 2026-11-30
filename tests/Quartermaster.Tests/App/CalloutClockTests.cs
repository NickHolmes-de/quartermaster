using Quartermaster.App;
using Quartermaster.Logging;
using Quartermaster.Scheduling;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.App;

public sealed class CalloutClockTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly ManualTime _time = new(T0);
    private readonly Scheduler _scheduler;
    private readonly Callouts _callouts = new();
    private readonly List<string> _due = [];
    private readonly CalloutClock _clock;

    public CalloutClockTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _scheduler = new Scheduler(new Dispatcher(_log), _time, _log);
        _clock = new CalloutClock(_scheduler, _time, input => _due.AddRange(_callouts.Take(input)));
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void SteadyFacts_TheHoldPassesAndTheCalloutIsDue()
    {
        // One frame's facts and one hydrogen reading, then nothing changes: flying, 8 minutes left.
        _callouts.Take(new FlightState(T0, Pilot: true, Landed: false, InUniverse: true));
        _callouts.Take(new HydrogenMinutes(T0, 8));
        _clock.Voice(on: true);
        _clock.Stream(up: true);

        RunEachSecond(seconds: 16);

        Assert.Equal(["hydrogen_ten_minutes"], _due);
    }

    [Fact]
    public void ACalloutWaitingOutTheGap_PlaysOnceItHasPassed()
    {
        _callouts.Take(new FlightState(T0, Pilot: true, Landed: false, InUniverse: true));
        _callouts.Take(new HydrogenMinutes(T0, 8));
        _clock.Voice(on: true);
        _clock.Stream(up: true);
        RunEachSecond(seconds: 16);

        // The five minutes' threshold, crossed just after the first played, is due 15 seconds later and waits out the
        // rest of the gap with nothing changing.
        _callouts.Take(new HydrogenMinutes(_time.GetUtcNow(), 4));
        RunEachSecond(seconds: 40);

        Assert.Equal(["hydrogen_ten_minutes", "hydrogen_five_minutes"], _due);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void VoiceOffOrStreamDown_TheClockDoesNotRun(bool voice, bool stream)
    {
        _clock.Voice(voice);
        _clock.Stream(stream);

        Assert.False(_clock.Running);
        Assert.Null(_scheduler.RunDue(T0));
    }

    [Fact]
    public void BothOn_TheClockRunsEverySecond()
    {
        _clock.Voice(on: true);
        _clock.Stream(up: true);

        Assert.True(_clock.Running);
        Assert.Equal(T0 + CalloutClock.Interval, _scheduler.RunDue(T0));
    }

    /// <summary>Lets the scheduler run its due jobs once a second, as its loop would.</summary>
    private void RunEachSecond(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _scheduler.RunDue(_time.GetUtcNow());
            _time.Advance(TimeSpan.FromSeconds(1));
        }
    }
}
