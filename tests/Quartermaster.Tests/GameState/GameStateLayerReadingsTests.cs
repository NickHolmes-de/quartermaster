using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Tests.GameState;

public sealed class GameStateLayerReadingsTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly GameStateLayer _layer;

    public GameStateLayerReadingsTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _layer = new GameStateLayer(GameSignals.All, _log, GameReadings.All);
    }

    public void Dispose() => _log.Dispose();

    [Fact]
    public void Readings_AreTheOnesGiven_WithTheirUnitAndStep()
    {
        Assert.Equal(GameReadings.All, _layer.Readings);
        Assert.Equal(new Reading("speed", "m/s", 1), _layer.Reading(GameReadings.Speed));
        Assert.Equal(0.01, _layer.Reading(GameReadings.HydrogenFuel).Step);
        Assert.Empty(new GameStateLayer(GameSignals.All, _log).Readings);
    }

    [Fact]
    public void Read_AReadingNobodySetYet_IsUnknown()
    {
        Assert.Null(_layer.Read(GameReadings.Speed));
    }

    [Fact]
    public void Read_ANameThatIsNotAReading_Throws()
    {
        Assert.Throws<ArgumentException>(() => _layer.Read("landing_gear"));
        Assert.Throws<ArgumentException>(() => _layer.PublishReading("nope", 1, Start));
        Assert.Throws<ArgumentException>(() => _layer.SubscribeReading("nope", _ => { }));
    }

    [Fact]
    public void Reading_AStepOfZero_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Reading("x", "m", 0));
    }

    [Fact]
    public void SubscribeReading_IsToldAtOnceThenAtEachChange()
    {
        var told = new List<ReadingValue?>();

        using var subscription = _layer.SubscribeReading(GameReadings.Speed, told.Add);
        _layer.PublishReading(GameReadings.Speed, 120, Start);
        _layer.PublishReading(GameReadings.Speed, 150, Start.AddSeconds(1));

        Assert.Equal([null, new ReadingValue(120, Start), new ReadingValue(150, Start.AddSeconds(1))], told);
    }

    [Fact]
    public void SubscribeReading_AKeyThatSubscribesLate_IsToldTheValueNow()
    {
        _layer.PublishReading(GameReadings.Speed, 120, Start);
        var told = new List<ReadingValue?>();

        using var subscription = _layer.SubscribeReading(GameReadings.Speed, told.Add);

        Assert.Equal([new ReadingValue(120, Start)], told);
    }

    [Fact]
    public void PublishReading_ASameNumberAtAnotherTime_DoesNotTellTheKeys()
    {
        var told = new List<ReadingValue?>();
        _layer.PublishReading(GameReadings.Speed, 120, Start);
        using var subscription = _layer.SubscribeReading(GameReadings.Speed, told.Add);

        _layer.PublishReading(GameReadings.Speed, 120, Start.AddSeconds(5));

        Assert.Single(told);
        Assert.Equal(Start.AddSeconds(5), _layer.Read(GameReadings.Speed)!.Time);
    }

    [Fact]
    public void PublishReading_Null_MakesItUnknownAndTellsTheKeys()
    {
        var told = new List<ReadingValue?>();
        _layer.PublishReading(GameReadings.Speed, 120, Start);
        using var subscription = _layer.SubscribeReading(GameReadings.Speed, told.Add);

        _layer.PublishReading(GameReadings.Speed, null, Start.AddSeconds(1));
        _layer.PublishReading(GameReadings.Speed, null, Start.AddSeconds(2));

        Assert.Equal([new ReadingValue(120, Start), null], told);
        Assert.Null(_layer.Read(GameReadings.Speed));
    }

    [Fact]
    public void PublishReading_ZeroIsKnown()
    {
        _layer.PublishReading(GameReadings.Decoys, 0, Start);

        Assert.Equal(new ReadingValue(0, Start), _layer.Read(GameReadings.Decoys));
    }

    [Fact]
    public void Readings_AreIndependentOfEachOtherAndOfTheSignals()
    {
        var speed = new List<ReadingValue?>();
        using var subscription = _layer.SubscribeReading(GameReadings.Speed, speed.Add);

        _layer.PublishReading(GameReadings.Health, 0.5, Start);
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Telemetry, Start);

        Assert.Equal([null], speed);
    }

    [Fact]
    public void Dispose_StopsTheCalls_AndTellsTheSubscriptionsChanged()
    {
        var told = new List<ReadingValue?>();
        var changes = 0;
        _layer.SubscriptionsChanged += () => changes++;
        var subscription = _layer.SubscribeReading(GameReadings.Speed, told.Add);
        Assert.True(_layer.IsReadingSubscribed(GameReadings.Speed));

        subscription.Dispose();
        subscription.Dispose();
        _layer.PublishReading(GameReadings.Speed, 1, Start);

        Assert.False(_layer.IsReadingSubscribed(GameReadings.Speed));
        Assert.Single(told);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void PublishReading_ASubscriberThatThrows_IsLoggedAndTheOthersAreStillTold()
    {
        var told = new List<ReadingValue?>();
        using var failing = _layer.SubscribeReading(GameReadings.Speed, value => { if (value is not null) { throw new InvalidOperationException("boom"); } });
        using var fine = _layer.SubscribeReading(GameReadings.Speed, told.Add);
        told.Clear();

        _layer.PublishReading(GameReadings.Speed, 1, Start);

        Assert.Single(told);
        Assert.Contains("A subscriber to the reading speed failed", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheGamesStartAndStop_LeaveTheReadingsAlone()
    {
        _layer.PublishReading(GameReadings.Speed, 120, Start);

        _layer.GameStarted(Start);
        _layer.GameStopped();

        Assert.Equal(120, _layer.Read(GameReadings.Speed)!.Number);
    }
}
