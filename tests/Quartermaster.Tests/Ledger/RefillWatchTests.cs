using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The refill watch is fed readings and times, with no scheduler.</summary>
public sealed class RefillWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly RefillWatch _watch = new();

    [Fact]
    public void ARiseWhileLandedThatSettles_IsARefillAtItsLastRise()
    {
        Read(0.30, 0);
        Read(0.33, 1);
        Read(0.36, 2);

        Assert.True(_watch.IsWaiting);
        Assert.Null(_watch.Confirm(At(6)));
        Assert.Equal(At(2), _watch.Confirm(At(7)));
        Assert.False(_watch.IsWaiting);
        Assert.Null(_watch.Confirm(At(20)));
    }

    [Fact]
    public void ARiseOfTwoPercentAsAFloatGivesIt_IsARefill()
    {
        Read(0.30, 0);
        Read((double)(0.30f + 0.02f), 1);

        Assert.Equal(At(1), _watch.Confirm(At(10)));
    }

    [Fact]
    public void ARiseOfLessThanTwoPercent_IsNoRefill()
    {
        Read(0.30, 0);
        Read(0.31, 1);

        Assert.Null(_watch.Confirm(At(10)));
        Assert.False(_watch.IsWaiting);
    }

    [Fact]
    public void ARiseInFlight_IsNoRefill()
    {
        Read(0.30, 0, landed: false);
        Read(0.50, 1, landed: false);

        Assert.False(_watch.IsWaiting);
        Assert.Null(_watch.Confirm(At(10)));
    }

    [Fact]
    public void AReadingThatComesBackWithThePower_IsNoRefill()
    {
        Read(0, 0, powered: false);
        Read(0.8, 1);

        Assert.False(_watch.IsWaiting);
    }

    [Fact]
    public void TheFuelTurnsUnknown_EndsTheRiseAndStartsAfresh()
    {
        Read(0.30, 0);
        Read(0.40, 1);

        _watch.Observe(null, landed: true, powered: true);
        Assert.False(_watch.IsWaiting);

        Read(0.90, 2);
        Assert.False(_watch.IsWaiting);
    }

    private void Read(double value, double seconds, bool landed = true, bool powered = true) =>
        _watch.Observe(new Sample(value, At(seconds)), landed, powered);

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);
}
