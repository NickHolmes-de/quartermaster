using Quartermaster.GameState;

namespace Quartermaster.Tests.Voice;

public sealed class HydrogenEnduranceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MinutesLeft_IsTheHydrogenOverItsFallPerMinute()
    {
        var endurance = new HydrogenEndurance();
        endurance.Take(0.50, T0);
        endurance.Take(0.49, T0.AddSeconds(30));
        endurance.Take(0.48, T0.AddSeconds(60));
        endurance.Take(0.47, T0.AddSeconds(90));

        // 0.03 over the 90 seconds between the first step crossed and the last: 0.02 a minute, so 0.47 lasts 23.5 minutes.
        Assert.Equal(23.5, endurance.MinutesLeft(T0.AddSeconds(90))!.Value, 2);
    }

    [Fact]
    public void MinutesLeft_WithLessThanAMinuteOfSteps_IsNone()
    {
        var endurance = new HydrogenEndurance();
        endurance.Take(0.50, T0);
        endurance.Take(0.49, T0.AddSeconds(30));

        Assert.Null(endurance.MinutesLeft(T0.AddSeconds(30)));
    }

    [Fact]
    public void MinutesLeft_ForgetsStepsOlderThanThreeMinutes()
    {
        var endurance = new HydrogenEndurance();
        endurance.Take(0.50, T0);
        endurance.Take(0.49, T0.AddMinutes(1));
        endurance.Take(0.48, T0.AddMinutes(2));

        Assert.NotNull(endurance.MinutesLeft(T0.AddMinutes(2)));
        Assert.Null(endurance.MinutesLeft(T0.AddMinutes(4.5)));
    }

    [Fact]
    public void Reset_StartsTheMeasuringAgain()
    {
        var endurance = new HydrogenEndurance();
        endurance.Take(0.30, T0);
        endurance.Take(0.29, T0.AddMinutes(1));
        Assert.NotNull(endurance.MinutesLeft(T0.AddMinutes(1)));

        endurance.Reset();
        endurance.Take(0.90, T0.AddMinutes(2));
        Assert.Null(endurance.MinutesLeft(T0.AddMinutes(2)));
    }
}
