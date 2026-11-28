using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Tests.GameState;

public class GameStateLayerTests
{
    private const string Gear = "gear";
    private const string Status = "status";

    private static readonly DateTimeOffset Start = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly GameStateLayer _layer = new(
        [new Signal(Gear, ["down", "up"], startState: "down"), new Signal(Status, ["stopped", "running"], startState: "running")],
        new AppLog(TextWriter.Null, TimeProvider.System, profile: null));

    private readonly List<SignalValue?> _told = [];

    [Fact]
    public void Subscribe_AnUnknownSignal_TellsUnknownAtOnce()
    {
        _layer.Subscribe(Gear, _told.Add);

        Assert.Equal([null], _told);
    }

    [Fact]
    public void Publish_AChange_TellsTheSubscriber()
    {
        _layer.Subscribe(Gear, _told.Add);

        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);

        Assert.Equal([null, new SignalValue("up", SignalSource.Assumed, Start)], _told);
    }

    [Fact]
    public void Publish_TheSameStateFromTheSameSourceLater_TellsNothing()
    {
        _layer.Publish(Gear, "up", SignalSource.Game, Start);
        _layer.Subscribe(Gear, _told.Add);

        _layer.Publish(Gear, "up", SignalSource.Game, Start.AddSeconds(1));

        Assert.Single(_told);
    }

    [Fact]
    public void Publish_AfterTheSubscriptionIsDisposed_TellsNothing()
    {
        var subscription = _layer.Subscribe(Gear, _told.Add);
        subscription.Dispose();

        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);

        Assert.Single(_told);
    }

    [Fact]
    public void Publish_ASubscriberThatThrows_TheOthersAreStillTold()
    {
        _layer.Subscribe(Gear, value =>
        {
            if (value is not null)
            {
                throw new InvalidOperationException("broken key");
            }
        });
        _layer.Subscribe(Gear, _told.Add);

        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);

        Assert.Equal(2, _told.Count);
    }

    [Fact]
    public void Publish_ATrustedSourceAfterAPress_OverridesTheAssumedState()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);
        _layer.Subscribe(Gear, _told.Add);

        _layer.Publish(Gear, "down", SignalSource.Game, Start.AddSeconds(1));

        Assert.Equal(new SignalValue("down", SignalSource.Game, Start.AddSeconds(1)), _told[^1]);
    }

    [Fact]
    public void Publish_ATrustedSourceConfirmingTheAssumedState_TellsTheNewSource()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);
        _layer.Subscribe(Gear, _told.Add);

        _layer.Publish(Gear, "up", SignalSource.Game, Start.AddSeconds(1));

        Assert.Equal(SignalSource.Game, _told[^1]?.Source);
    }

    [Fact]
    public void Publish_ALogLineOlderThanAPress_LeavesThePressShown()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start.AddSeconds(2));

        _layer.Publish(Gear, "down", SignalSource.Game, Start.AddSeconds(1));

        Assert.Equal("up", _layer.Value(Gear)?.State);
    }

    [Fact]
    public void Publish_TwoSourcesAtTheSameTime_ShowsTheMoreTrusted()
    {
        _layer.Publish(Gear, "down", SignalSource.Game, Start);
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);

        Assert.Equal(SignalSource.Game, _layer.Value(Gear)?.Source);
    }

    [Fact]
    public void Publish_AStateTheSignalDoesNotHave_Throws()
    {
        Assert.Throws<ArgumentException>(() => _layer.Publish(Gear, "sideways", SignalSource.Game, Start));
    }

    [Fact]
    public void Publish_ANewerPressOfAClaimedSignal_LeavesTheClaimantShown()
    {
        _layer.Claim(Gear, SignalSource.Telemetry);
        _layer.Publish(Gear, "down", SignalSource.Telemetry, Start);

        _layer.Publish(Gear, "up", SignalSource.Assumed, Start.AddSeconds(1));

        Assert.Equal(new SignalValue("down", SignalSource.Telemetry, Start), _layer.Value(Gear));
    }

    [Fact]
    public void Release_AClaimedSignal_ShowsTheNewestAgain()
    {
        _layer.Claim(Gear, SignalSource.Telemetry);
        _layer.Publish(Gear, "down", SignalSource.Telemetry, Start);
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start.AddSeconds(1));

        _layer.Release(Gear, SignalSource.Telemetry);

        Assert.Equal("up", _layer.Value(Gear)?.State);
    }

    [Fact]
    public void Release_TheNewestValue_ForgetsItAndShowsTheOtherSources()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);
        _layer.Claim(Gear, SignalSource.Telemetry);
        _layer.Publish(Gear, "down", SignalSource.Telemetry, Start.AddSeconds(1));

        _layer.Release(Gear, SignalSource.Telemetry);

        Assert.Equal(new SignalValue("up", SignalSource.Assumed, Start), _layer.Value(Gear));
    }

    [Fact]
    public void Forget_TheOnlySource_SetsTheSignalToUnknown()
    {
        _layer.Publish(Gear, "down", SignalSource.Game, Start);
        _layer.Subscribe(Gear, _told.Add);

        _layer.Forget(Gear, SignalSource.Game);

        Assert.Null(_told[^1]);
    }

    [Fact]
    public void Forget_OneSource_ShowsTheOtherSourcesValue()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);
        _layer.Publish(Gear, "down", SignalSource.Game, Start.AddSeconds(1));

        _layer.Forget(Gear, SignalSource.Game);

        Assert.Equal(new SignalValue("up", SignalSource.Assumed, Start), _layer.Value(Gear));
    }

    [Fact]
    public void Forget_ALessTrustedSourceOfAClaimedSignal_LeavesTheClaimantShown()
    {
        _layer.Claim(Gear, SignalSource.Telemetry);
        _layer.Publish(Gear, "down", SignalSource.Telemetry, Start);
        _layer.Publish(Gear, "up", SignalSource.Game, Start);

        _layer.Forget(Gear, SignalSource.Game);
        _layer.Release(Gear, SignalSource.Telemetry);

        Assert.Null(_layer.Value(Gear));
    }

    [Fact]
    public void ResetToStart_SetsTheStartStateAsAssumed()
    {
        _layer.Publish(Gear, "up", SignalSource.Game, Start);

        _layer.ResetToStart([Gear], Start.AddSeconds(1));

        Assert.Equal(new SignalValue("down", SignalSource.Assumed, Start.AddSeconds(1)), _layer.Value(Gear));
    }

    [Fact]
    public void ResetToStart_ASignalWithoutAStartState_SetsItToUnknown()
    {
        var layer = new GameStateLayer(
            [new Signal("seat", ["on_foot", "seated"], startState: null)],
            new AppLog(TextWriter.Null, TimeProvider.System, profile: null));
        layer.Publish("seat", "seated", SignalSource.Game, Start);

        layer.ResetToStart(["seat"], Start.AddSeconds(1));

        Assert.Null(layer.Value("seat"));
    }

    [Fact]
    public void ResetToStart_AValueNewerThanTheReset_LeavesItShown()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start.AddSeconds(2));

        _layer.ResetToStart([Gear], Start.AddSeconds(1));

        Assert.Equal(new SignalValue("up", SignalSource.Assumed, Start.AddSeconds(2)), _layer.Value(Gear));
    }

    [Fact]
    public void ResetToStart_AClaimedSignal_LeavesItToTheClaimant()
    {
        _layer.Claim(Gear, SignalSource.Telemetry);
        _layer.Publish(Gear, "up", SignalSource.Telemetry, Start);

        _layer.ResetToStart([Gear], Start.AddSeconds(1));
        _layer.Release(Gear, SignalSource.Telemetry);

        Assert.Null(_layer.Value(Gear));
    }

    [Fact]
    public void ResetToUnknown_ClearsEverySource()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);
        _layer.Publish(Gear, "down", SignalSource.Game, Start);
        _layer.Subscribe(Gear, _told.Add);

        _layer.ResetToUnknown([Gear], Start.AddSeconds(1));

        Assert.Null(_told[^1]);
    }

    [Fact]
    public void ResetToUnknown_AValueNewerThanTheReset_LeavesItShown()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start.AddSeconds(2));

        _layer.ResetToUnknown([Gear], Start.AddSeconds(1));

        Assert.Equal("up", _layer.Value(Gear)?.State);
    }

    [Fact]
    public void SubscriptionsChanged_IsRaisedAtASubscriptionAndItsDisposal()
    {
        var raised = 0;
        _layer.SubscriptionsChanged += () => raised++;

        var subscription = _layer.Subscribe(Gear, _told.Add);
        Assert.True(_layer.IsSubscribed(Gear));
        subscription.Dispose();
        subscription.Dispose();

        Assert.Equal(2, raised);
        Assert.False(_layer.IsSubscribed(Gear));
    }

    [Fact]
    public void Subscribe_AFirstCallbackThatThrows_LeavesNoSubscription()
    {
        var raised = 0;
        _layer.SubscriptionsChanged += () => raised++;

        Assert.Throws<InvalidOperationException>(() => _layer.Subscribe(Gear, _ => throw new InvalidOperationException("broken key")));

        Assert.False(_layer.IsSubscribed(Gear));
        Assert.Equal(0, raised);
    }

    [Fact]
    public void SubscribeReading_AFirstCallbackThatThrows_LeavesNoSubscription()
    {
        var layer = new GameStateLayer([], new AppLog(TextWriter.Null, TimeProvider.System, profile: null), [new Reading("speed", "m/s", 1)]);

        Assert.Throws<InvalidOperationException>(() => layer.SubscribeReading("speed", _ => throw new InvalidOperationException("broken key")));

        Assert.False(layer.IsReadingSubscribed("speed"));
    }

    [Fact]
    public void Publish_FromACallback_ReachesEverySubscriberAfterTheValueBeforeIt()
    {
        _layer.Subscribe(Gear, value =>
        {
            if (value?.State == "up")
            {
                _layer.Publish(Gear, "down", SignalSource.Game, Start.AddSeconds(1));
            }
        });
        _layer.Subscribe(Gear, _told.Add);

        _layer.Publish(Gear, "up", SignalSource.Game, Start);

        Assert.Equal(
            [null, new SignalValue("up", SignalSource.Game, Start), new SignalValue("down", SignalSource.Game, Start.AddSeconds(1))],
            _told);
    }

    [Fact]
    public void Subscribe_AFirstCallbackThatPublishes_TellsTheSubscriberInOrder()
    {
        _layer.Subscribe(Gear, value =>
        {
            _told.Add(value);
            if (value is null)
            {
                _layer.Publish(Gear, "up", SignalSource.Game, Start);
            }
        });

        Assert.Equal([null, new SignalValue("up", SignalSource.Game, Start)], _told);
    }

#if DEBUG
    [Fact]
    public async Task Publish_FromAnotherThreadWhileOneIsInTheLayer_FailsTheDebugCheck()
    {
        using var inside = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        _layer.Subscribe(Gear, value =>
        {
            if (value is not null)
            {
                inside.Set();
                leave.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }
        });
        var first = Task.Run(() => _layer.Publish(Gear, "up", SignalSource.Game, Start), TestContext.Current.CancellationToken);
        Assert.True(inside.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        try
        {
            Assert.Throws<InvalidOperationException>(() => _layer.Publish(Gear, "down", SignalSource.Game, Start));
            Assert.Throws<InvalidOperationException>(() => _layer.Value(Gear));
        }
        finally
        {
            leave.Set();
        }

        await first;
        Assert.Equal("up", _layer.Value(Gear)?.State);
    }
#endif

    [Fact]
    public void GameStarted_SetsTheStartStatesAsAssumedAndLeavesAClaimedSignal()
    {
        _layer.Claim(Status, SignalSource.Game);
        _layer.Publish(Status, "running", SignalSource.Game, Start);
        _layer.Publish(Gear, "up", SignalSource.Game, Start);

        _layer.GameStarted(Start.AddSeconds(1));

        Assert.Equal(new SignalValue("down", SignalSource.Assumed, Start.AddSeconds(1)), _layer.Value(Gear));
        Assert.Equal(new SignalValue("running", SignalSource.Game, Start), _layer.Value(Status));
    }

    [Fact]
    public void GameStopped_SetsEverySignalButAClaimedOneToUnknown()
    {
        _layer.Claim(Status, SignalSource.Game);
        _layer.Publish(Status, "stopped", SignalSource.Game, Start);
        _layer.Publish(Gear, "up", SignalSource.Game, Start);
        _layer.Subscribe(Gear, _told.Add);

        _layer.GameStopped();

        Assert.Null(_told[^1]);
        Assert.Equal("stopped", _layer.Value(Status)?.State);
    }

    [Fact]
    public void GameStopped_AClaimedSignal_KeepsOnlyTheClaimantsValue()
    {
        _layer.Publish(Gear, "up", SignalSource.Assumed, Start);
        _layer.Claim(Gear, SignalSource.Telemetry);
        _layer.Publish(Gear, "down", SignalSource.Telemetry, Start);

        _layer.GameStopped();
        Assert.Equal("down", _layer.Value(Gear)?.State);
        _layer.Release(Gear, SignalSource.Telemetry);

        Assert.Null(_layer.Value(Gear));
    }
}
