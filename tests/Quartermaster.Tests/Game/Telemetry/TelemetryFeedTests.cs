using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using Quartermaster.Logging;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry;

public sealed class TelemetryFeedTests : IDisposable
{
    private const int Retracting = 4;

    private readonly AppLog _log = new(TextWriter.Null, TimeProvider.System, profile: null);
    private readonly GameStateLayer _layer;
    private readonly List<Action> _posted = [];
    private readonly ManualTime _time = new(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
    private readonly TelemetryFeed _feed;

    public TelemetryFeedTests()
    {
        _layer = new GameStateLayer(GameSignals.All, _log, GameReadings.All);
        _layer.Claim(GameSignals.GameStatus, SignalSource.Game);
        _layer.Publish(GameSignals.GameStatus, GameSignals.Running, SignalSource.Game, _time.GetUtcNow());
        _layer.GameStarted(_time.GetUtcNow());
        _feed = new TelemetryFeed(_posted.Add, new TelemetrySignalSource(_layer, GameSignals.Effects, _log), GameReadings.All, _time);
    }

    public void Dispose() => _log.Dispose();

    [Fact]
    public void Frame_AnUnchangedFrame_PostsNothing()
    {
        _feed.Frame(Schema, InSeat());
        _feed.Frame(Schema, InSeat());
        _feed.Frame(Schema, InSeat());

        Assert.Single(_posted);
    }

    [Fact]
    public void Frame_AChangeOfAFieldNoSignalReads_PostsNothing()
    {
        _feed.Frame(Schema, InSeat());

        // The thrusters' flag, which is not confirmed, so not read.
        _feed.Frame(Schema, InSeat(engines: false));

        Assert.Single(_posted);
    }

    [Fact]
    public void Frame_AChange_PostsItWithTheTimeItCame()
    {
        _feed.Frame(Schema, InSeat());
        _time.Advance(TimeSpan.FromSeconds(2));
        _feed.Frame(Schema, InSeat(gear: Retracting));

        RunPosted();

        Assert.Equal(new SignalValue("retracting", SignalSource.Telemetry, _time.GetUtcNow()), _layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void Ended_ReleasesTheSignalsAndTheNextFrameIsPostedAgain()
    {
        _feed.Frame(Schema, InSeat());
        _feed.Ended();
        _feed.Frame(Schema, InSeat());

        Assert.Equal(3, _posted.Count);
        _posted[0]();
        _posted[1]();
        Assert.False(_layer.IsClaimed(GameSignals.LandingGear));
        _posted[2]();
        Assert.True(_layer.IsClaimed(GameSignals.LandingGear));
    }

    [Fact]
    public void Frame_AReadingThatMovesByAStep_IsPostedAndSetInTheLayer()
    {
        _feed.Frame(Schema, WithSpeed(100));
        _time.Advance(TimeSpan.FromSeconds(1));
        _feed.Frame(Schema, WithSpeed(130));

        RunPosted();

        Assert.Equal(new ReadingValue(130, _time.GetUtcNow()), _layer.Read(GameReadings.Speed));
    }

    [Fact]
    public void Frame_AReadingThatMovesLessThanAStep_PostsNothing()
    {
        _feed.Frame(Schema, WithSpeed(100));
        _time.Advance(TimeSpan.FromSeconds(1));
        _feed.Frame(Schema, WithSpeed(100.5f));

        Assert.Single(_posted);
    }

    [Fact]
    public void Frame_AnUnchangedFrame_PostsNothingForItsReadingsEither()
    {
        _feed.Frame(Schema, WithSpeed(100));
        _feed.Frame(Schema, WithSpeed(100));
        _feed.Frame(Schema, WithSpeed(100));

        Assert.Single(_posted);
    }

    [Fact]
    public void Frame_AReadingChangeWithNoSignalChange_PostsOnlyTheReading()
    {
        var told = new List<SignalValue?>();
        _feed.Frame(Schema, WithSpeed(100));
        RunPosted();
        _layer.Subscribe(GameSignals.LandingGear, told.Add);
        told.Clear();
        _time.Advance(TimeSpan.FromSeconds(1));

        _feed.Frame(Schema, WithSpeed(200));
        RunPosted();

        Assert.Empty(told);
        Assert.Equal(200, _layer.Read(GameReadings.Speed)!.Number);
    }

    [Fact]
    public void Frame_LeavingTheSeat_MakesTheShipsReadingsUnknown()
    {
        _feed.Frame(Schema, WithSpeed(100));
        RunPosted();

        _feed.Frame(Schema, OnFootFrame());
        RunPosted();

        Assert.Null(_layer.Read(GameReadings.Speed));
    }

    [Fact]
    public void Ended_MakesEveryReadingUnknownAndTheNextFrameIsPostedAgain()
    {
        _feed.Frame(Schema, WithSpeed(100));
        RunPosted();
        _feed.Ended();
        RunPosted();
        Assert.Null(_layer.Read(GameReadings.Speed));

        _feed.Frame(Schema, WithSpeed(100));
        RunPosted();

        Assert.Equal(100, _layer.Read(GameReadings.Speed)!.Number);
    }

    private static byte[] WithSpeed(float speed) =>
        new ProtoWriter()
            .Message(3, new ProtoWriter().Message(2, new ProtoWriter().Message(8, new ProtoWriter().Message(3, new ProtoWriter().Float(1, speed)))))
            .ToArray();

    private void RunPosted()
    {
        foreach (var item in _posted)
        {
            item();
        }

        _posted.Clear();
    }
}
