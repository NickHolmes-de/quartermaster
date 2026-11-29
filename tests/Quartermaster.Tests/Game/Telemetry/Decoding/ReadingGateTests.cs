using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.GameState;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

public class ReadingGateTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] Names = [.. GameReadings.All.Select(reading => reading.Id)];

    private readonly ReadingGate _gate = new(GameReadings.All, Names);

    [Fact]
    public void Filter_TheFirstValue_IsPublished()
    {
        var changes = Filter(0, (GameReadings.Speed, 120));

        Assert.Equal(120, Assert.Single(changes).Value);
    }

    [Fact]
    public void Filter_NothingUnknownAtFirst_IsNoChange()
    {
        Assert.Empty(Filter(0, (GameReadings.Speed, null)));
    }

    [Fact]
    public void Filter_ASameValue_IsNotPublishedAgain()
    {
        Filter(0, (GameReadings.Speed, 120));

        Assert.Empty(Filter(1000, (GameReadings.Speed, 120)));
    }

    [Theory]
    [InlineData(120.4, false)]
    [InlineData(120.99, false)]
    [InlineData(121, true)]
    [InlineData(119, true)]
    [InlineData(150, true)]
    public void Filter_AChangeSmallerThanTheStep_IsNotPublished(double speed, bool published)
    {
        Filter(0, (GameReadings.Speed, 120));

        Assert.Equal(published, Filter(1000, (GameReadings.Speed, speed)).Count == 1);
    }

    [Fact]
    public void Filter_TheBalance_IsPublishedAtEveryChangeWithNoLimitOfFourASecond()
    {
        Filter(0, (GameReadings.Balance, 1000));

        Assert.Equal(1001, Assert.Single(Filter(10, (GameReadings.Balance, 1001))).Value);
        Assert.Equal(1000, Assert.Single(Filter(20, (GameReadings.Balance, 1000))).Value);
        Assert.Empty(Filter(30, (GameReadings.Balance, 1000)));
    }

    [Fact]
    public void Filter_AFractionByOnePercent_IsPublishedWhateverTheFloatsRounding()
    {
        Filter(0, (GameReadings.HydrogenFuel, 0.5));

        // 0.51f is 0.50999999046 as a double, a hair under one step from 0.5.
        Assert.Single(Filter(1000, (GameReadings.HydrogenFuel, (double)0.51f)));
    }

    [Fact]
    public void Filter_ManySmallChanges_AreMeasuredFromTheValueLastPublished()
    {
        Filter(0, (GameReadings.HydrogenFuel, 0.50));

        Assert.Empty(Filter(1000, (GameReadings.HydrogenFuel, 0.505)));
        Assert.Single(Filter(2000, (GameReadings.HydrogenFuel, 0.51)));
    }

    [Fact]
    public void Filter_AChangePerFrameAt17FramesASecond_IsPublishedAtMostFourTimesASecond()
    {
        var published = 0;
        for (var frame = 0; frame < 17 * 5; frame++)
        {
            // Every frame moves the speed by 10 m/s, 60 ms after the one before.
            published += Filter(frame * 60, (GameReadings.Speed, frame * 10)).Count;
        }

        // 5.1 s of frames: one at the start, then at most one every 250 ms.
        Assert.InRange(published, 17, 21);
        Assert.True(published <= (5.1 * 4) + 1);
    }

    [Fact]
    public void Filter_AChangeInsideTheInterval_IsPublishedOnceItIsOver()
    {
        Filter(0, (GameReadings.Speed, 100));

        Assert.Empty(Filter(100, (GameReadings.Speed, 200)));
        Assert.Empty(Filter(240, (GameReadings.Speed, 200)));
        Assert.Equal(200, Assert.Single(Filter(250, (GameReadings.Speed, 200))).Value);
        Assert.Empty(Filter(300, (GameReadings.Speed, 200)));
    }

    [Fact]
    public void Filter_ABecomingUnknown_IsPublishedAtOnceAndOnce()
    {
        Filter(0, (GameReadings.Speed, 100));

        var changes = Filter(10, (GameReadings.Speed, null));
        Assert.Null(Assert.Single(changes).Value);
        Assert.True(changes.ContainsKey(GameReadings.Speed));
        Assert.Empty(Filter(20, (GameReadings.Speed, null)));
    }

    [Fact]
    public void Filter_ABecomingKnownAgain_IsPublishedAtOnce()
    {
        Filter(0, (GameReadings.Speed, 100));
        Filter(10, (GameReadings.Speed, null));

        Assert.Equal(100, Assert.Single(Filter(20, (GameReadings.Speed, 100))).Value);
    }

    [Fact]
    public void Filter_EachReading_HasItsOwnLastValueAndTime()
    {
        Filter(0, (GameReadings.Speed, 100), (GameReadings.Decoys, 6));

        var changes = Filter(100, (GameReadings.Speed, 100), (GameReadings.Decoys, 5));

        Assert.Empty(changes);
        Assert.Single(Filter(300, (GameReadings.Speed, 100), (GameReadings.Decoys, 5)));
    }

    [Fact]
    public void Reset_MakesEveryReadingUnknownAgain()
    {
        Filter(0, (GameReadings.Speed, 100));

        _gate.Reset();

        Assert.Empty(Filter(10, (GameReadings.Speed, null)));
        Assert.Single(Filter(20, (GameReadings.Speed, 100)));
    }

    /// <summary>A frame of the readings given, every other reading unknown, and what the gate let through, by name.</summary>
    private Dictionary<string, double?> Filter(int milliseconds, params (string Id, double? Value)[] readings)
    {
        var values = new double?[Names.Length];
        foreach (var (id, value) in readings)
        {
            values[Array.IndexOf(Names, id)] = value;
        }

        var changes = new ReadingChange[Names.Length];
        var count = _gate.Filter(values, changes, Start.AddMilliseconds(milliseconds));
        return changes.Take(count).ToDictionary(change => Names[change.Index], change => change.Value);
    }
}
