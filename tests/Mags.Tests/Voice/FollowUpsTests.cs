using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>The player's words held for a follow-up (DATA-31): at most two, and dropped after five quiet minutes.</summary>
public sealed class FollowUpsTests : IDisposable
{
    private readonly TimerTime _time = new();
    private readonly FollowUps _followUps;

    public FollowUpsTests() => _followUps = new FollowUps(_time);

    public void Dispose() => _followUps.Dispose();

    [Fact]
    public void Ended_Answered_HoldsTheLastTwo_OldestFirst()
    {
        _followUps.Ended("one", answered: true);
        _followUps.Ended("two", answered: true);
        _followUps.Ended("three", answered: true);

        Assert.Equal(["two", "three"], _followUps.Earlier());
    }

    [Fact]
    public void Ended_NotAnswered_HoldsNothingNew_AndStartsTheFiveMinutesAgain()
    {
        _followUps.Ended("one", answered: true);
        _time.Advance(TimeSpan.FromMinutes(4));

        _followUps.Ended("two", answered: false);
        _time.Advance(TimeSpan.FromMinutes(4));

        Assert.Equal(["one"], _followUps.Earlier());
        Assert.Equal([FollowUps.Quiet, FollowUps.Quiet], _time.Dues);
        Assert.Equal(1, _time.Pending);
    }

    [Fact]
    public void Ended_NotAnswered_WithNothingHeld_StartsNoTimer()
    {
        _followUps.Ended("one", answered: false);

        Assert.Empty(_followUps.Earlier());
        Assert.Empty(_time.Dues);
    }

    [Fact]
    public void Earlier_FiveMinutesAfterTheLastEnding_IsEmpty_EvenBeforeTheTimerFires()
    {
        _followUps.Ended("one", answered: true);
        _time.Advance(FollowUps.Quiet);

        Assert.Empty(_followUps.Earlier());
    }

    [Fact]
    public void Forget_DropsTheWords_AndHoldsNoneAfter()
    {
        _followUps.Ended("one", answered: true);

        _followUps.Forget();
        _followUps.Ended("two", answered: true);

        Assert.Empty(_followUps.Earlier());
        Assert.Equal(0, _time.Pending);
    }
}
