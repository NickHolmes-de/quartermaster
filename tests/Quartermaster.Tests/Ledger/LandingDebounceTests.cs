using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The debounce is fed values and times, with no scheduler.</summary>
public sealed class LandingDebounceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly LandingDebounce _landing = new();

    [Fact]
    public void TheFirstValue_SetsTheStateOnceItHoldsAndIsNoStop()
    {
        _landing.Observe(true, At(0));

        Assert.Null(_landing.Landed);
        Assert.True(_landing.IsWaiting);
        Assert.Null(_landing.Confirm(At(1)));
        Assert.Null(_landing.Landed);

        Assert.Null(_landing.Confirm(At(2)));
        Assert.True(_landing.Landed);
        Assert.False(_landing.IsWaiting);
    }

    [Fact]
    public void AChangeThatHolds_IsAStopWithTheTimeItTurned()
    {
        Settled(false);

        _landing.Observe(true, At(100));
        _landing.Observe(true, At(101));

        Assert.Null(_landing.Confirm(At(101.9)));
        Assert.Equal(At(100), _landing.Confirm(At(102)));
        Assert.True(_landing.Landed);
        Assert.Null(_landing.Confirm(At(110)));
    }

    [Fact]
    public void AFlicker_IsNoStop()
    {
        Settled(false);

        _landing.Observe(true, At(100));
        _landing.Observe(false, At(100.06));

        Assert.False(_landing.IsWaiting);
        Assert.Null(_landing.Confirm(At(110)));
        Assert.False(_landing.Landed);
    }

    [Fact]
    public void TheShipTurnsUnknown_ForgetsTheStateAndWhatWaits()
    {
        Settled(false);
        _landing.Observe(true, At(100));

        _landing.Observe(null, At(101));

        Assert.Null(_landing.Landed);
        Assert.False(_landing.IsWaiting);
        Assert.Null(_landing.Confirm(At(110)));
    }

    private void Settled(bool landed)
    {
        _landing.Observe(landed, At(0));
        _landing.Confirm(At(LandingDebounce.Hold.TotalSeconds));
    }

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);
}
