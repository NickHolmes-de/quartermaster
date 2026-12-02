using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Layer;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using Quartermaster.Logging;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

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
    public void Ended_LogsTheFramesAndTheFieldsNotRecognisedAsCountsOnly()
    {
        using var text = new StringWriter();
        using var log = new AppLog(text, TimeProvider.System, profile: null);
        var feed = new TelemetryFeed(_posted.Add, new TelemetrySignalSource(_layer, GameSignals.Effects, _log), GameReadings.All, _time, log: log);
        var withUnknownField = new ProtoWriter().Bytes(99, "MARKER-VALUE"u8.ToArray()).ToArray();

        feed.Frame(Schema, InSeat());
        feed.Frame(Schema, [.. InSeat(), .. withUnknownField]);

        Assert.Equal(1, feed.Unrecognised);
        feed.Ended();
        Assert.Equal(0, feed.Unrecognised);
        Assert.Contains("The telemetry stream's 2 frames held 1 fields the build's definitions do not recognise", text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void LastFrame_IsTheTimeOfTheLastFrameDecodedEvenWhenItPostedNothing()
    {
        Assert.Null(_feed.LastFrame);

        _feed.Frame(Schema, InSeat());
        _time.Advance(TimeSpan.FromSeconds(3));
        _feed.Frame(Schema, InSeat());

        Assert.Single(_posted);
        Assert.Equal(_time.GetUtcNow(), _feed.LastFrame);
    }

    [Fact]
    public void LastFrame_IsKeptPastTheStreamsEnd()
    {
        _feed.Frame(Schema, InSeat());
        var last = _time.GetUtcNow();
        _time.Advance(TimeSpan.FromSeconds(5));

        _feed.Ended();

        Assert.Equal(last, _feed.LastFrame);
    }

    [Fact]
    public async Task LastFrame_IsReadableFromAnotherThread()
    {
        _feed.Frame(Schema, InSeat());

        var read = await Task.Run(() => _feed.LastFrame, TestContext.Current.CancellationToken);

        Assert.Equal(_time.GetUtcNow(), read);
    }

    [Fact]
    public void Frame_TheEnvironmentGoing_MakesBreathableUnknown()
    {
        var breathable = new ProtoWriter()
            .Message(6, new ProtoWriter().Message(2, new ProtoWriter().Int32(1, OnFoot)).Message(3, new ProtoWriter().Bool(2, true)))
            .ToArray();

        _feed.Frame(Schema, breathable);
        RunPosted();
        Assert.Equal("yes", _layer.Value(GameSignals.Breathable)?.State);

        _feed.Frame(Schema, OnFootFrame());
        RunPosted();
        Assert.Null(_layer.Value(GameSignals.Breathable));
    }

    [Fact]
    public void StalledAfter_IsTwoSeconds()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), TelemetryFeed.StalledAfter);
    }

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
    public void Frame_ItsBufferWrittenOverBeforeThePostRuns_StillPostsWhatTheFrameSaid()
    {
        // The stream's next read writes over the buffer before the dispatcher runs what was posted.
        var buffer = WithSpeed(130);
        _feed.Frame(Schema, buffer);
        buffer.AsSpan().Fill(0xFF);

        RunPosted();

        Assert.Equal(130, _layer.Read(GameReadings.Speed)?.Number);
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

    [Fact]
    public void Frame_TheFacts_AreGivenForTheFirstFrameAndForEachChange()
    {
        var facts = new List<(FrameFacts Facts, DateTimeOffset Time)>();
        var feed = new TelemetryFeed(_posted.Add, new TelemetrySignalSource(_layer, GameSignals.Effects, _log), GameReadings.All, _time, (changed, time) => facts.Add((changed, time)));

        feed.Frame(Schema, Play(landed: false));
        feed.Frame(Schema, Play(landed: false));
        _time.Advance(TimeSpan.FromSeconds(1));
        feed.Frame(Schema, Play(landed: true));
        RunPosted();

        Assert.Equal(2, facts.Count);
        Assert.Equal(false, facts[0].Facts.Landed);
        Assert.Equal(true, facts[1].Facts.Landed);
        Assert.Equal(_time.GetUtcNow(), facts[1].Time);
    }

    [Fact]
    public void Frame_AChangeOfFactsAlone_IsPostedBeforeTheReadingsOfTheSameFrame()
    {
        var order = new List<string>();
        var feed = new TelemetryFeed(_posted.Add, new TelemetrySignalSource(_layer, GameSignals.Effects, _log), GameReadings.All, _time, (_, _) => order.Add("facts"));
        using var subscription = _layer.SubscribeReading(GameReadings.Balance, value => order.Add(value is null ? "unknown" : "balance"));
        order.Clear();

        feed.Frame(Schema, Play(balance: 500));
        RunPosted();

        Assert.Equal(["facts", "balance"], order);
    }

    [Fact]
    public void Ended_TheFactsAreGivenAgainForTheNextFrame()
    {
        var facts = new List<FrameFacts>();
        var feed = new TelemetryFeed(_posted.Add, new TelemetrySignalSource(_layer, GameSignals.Effects, _log), GameReadings.All, _time, (changed, _) => facts.Add(changed));

        feed.Frame(Schema, Play());
        feed.Ended();
        feed.Frame(Schema, Play());
        RunPosted();

        Assert.Equal(2, facts.Count);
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
