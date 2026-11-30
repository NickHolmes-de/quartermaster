using Quartermaster.App;
using Quartermaster.Logging;
using Quartermaster.Tests.Voice;

namespace Quartermaster.Tests.App;

public sealed class DebriefWaitsTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly TimerTime _time = new();
    private readonly DebriefWaits _waits;
    private bool _wanted = true;
    private int _given;

    public DebriefWaitsTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _waits = new DebriefWaits(_time, action => action(), () => _wanted, _log);
    }

    public void Dispose()
    {
        _waits.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void Credit_StillWantedAfterTwoMinutes_LooksForTheRunsDebrief()
    {
        _waits.Credit(() => _given++);

        Assert.Equal(DebriefWaits.RunWait, _time.LastDue);
        _time.FireAll();

        Assert.Equal(1, _given);
    }

    [Fact]
    public void Credit_SilencedWhileItWaited_LooksForNothing()
    {
        _waits.Credit(() => _given++);
        _wanted = false;
        _time.FireAll();

        Assert.Equal(0, _given);
        Assert.Contains("The run's debrief was not looked for, since debriefs were silenced while it waited", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SessionEnded_SilencedWhileItWaited_LooksForNothing()
    {
        _waits.SessionEnded(() => _given++);

        Assert.Equal(DebriefWaits.SessionEndWait, _time.LastDue);
        _wanted = false;
        _time.FireAll();

        Assert.Equal(0, _given);
        Assert.Contains("The session's debrief was not looked for", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Credit_NotWanted_StartsNoWait()
    {
        _wanted = false;

        _waits.Credit(() => _given++);
        _waits.SessionEnded(() => _given++);

        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Credit_Again_StartsTheTwoMinutesAgain()
    {
        _waits.Credit(() => _given++);
        _waits.Credit(() => _given++);

        Assert.Equal(1, _time.Pending);
        _time.FireAll();
        Assert.Equal(1, _given);
    }

    [Fact]
    public void Cancel_EndsBothWaits()
    {
        _waits.Credit(() => _given++);
        _waits.SessionEnded(() => _given++);

        _waits.Cancel();

        Assert.Equal(0, _time.Pending);
        _time.FireAll();
        Assert.Equal(0, _given);
    }
}
