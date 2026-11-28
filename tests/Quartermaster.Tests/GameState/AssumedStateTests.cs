using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Tests.GameState;

public class AssumedStateTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddMinutes(1);

    private readonly GameStateLayer _layer = new(
        GameSignals.All, new AppLog(TextWriter.Null, TimeProvider.System, profile: null));

    private readonly AssumedState _assumed;

    public AssumedStateTests()
    {
        _assumed = new AssumedState(_layer, GameSignals.Effects, new FixedTime(Now));
    }

    [Fact]
    public void ActionSent_AToggle_SetsTheOppositeAsAssumed()
    {
        _layer.GameStarted(Start);

        _assumed.ActionSent("v_toggle_landing_system", Start.AddSeconds(1));

        Assert.Equal(new SignalValue("up", SignalSource.Assumed, Start.AddSeconds(1)), _layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void ActionSent_AnActionThatSetsAState_SetsIt()
    {
        _layer.GameStarted(Start);

        _assumed.ActionSent("v_retract_landing_system", Start.AddSeconds(1));
        _assumed.ActionSent("v_retract_landing_system", Start.AddSeconds(2));

        Assert.Equal("up", _layer.Value(GameSignals.LandingGear)?.State);
    }

    [Fact]
    public void ActionSent_AToggleOfAnUnknownSignal_LeavesItUnknown()
    {
        _assumed.ActionSent("v_toggle_landing_system", Start);

        Assert.Null(_layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void ActionSent_AnActionThatChangesNoSignal_ChangesNothing()
    {
        _layer.GameStarted(Start);

        _assumed.ActionSent("v_attack1", Start.AddSeconds(1));

        Assert.Equal(Start, _layer.Value(GameSignals.LandingGear)?.Time);
    }

    [Fact]
    public void Resync_ATrustedValue_SetsTheOppositeAsAssumedNow()
    {
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Game, Start);

        Assert.True(_assumed.Resync(GameSignals.LandingGear));

        Assert.Equal(new SignalValue("down", SignalSource.Assumed, Now), _layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void Resync_AnUnknownSignal_SetsItsStartState()
    {
        Assert.True(_assumed.Resync(GameSignals.LandingGear));

        Assert.Equal("down", _layer.Value(GameSignals.LandingGear)?.State);
    }

    [Fact]
    public void Resync_AClaimedSignal_ChangesNothingAndIsFalse()
    {
        _layer.Claim(GameSignals.LandingGear, SignalSource.Telemetry);
        _layer.Publish(GameSignals.LandingGear, "up", SignalSource.Telemetry, Start);

        Assert.False(_assumed.Resync(GameSignals.LandingGear));

        Assert.Equal(new SignalValue("up", SignalSource.Telemetry, Start), _layer.Value(GameSignals.LandingGear));
    }

    [Theory]
    [InlineData("deploying", "up")]
    [InlineData("retracting", "down")]
    public void ActionSent_AToggleWhileMoving_FlipsTheStateItMovesTo(string moving, string assumed)
    {
        _layer.Publish(GameSignals.LandingGear, moving, SignalSource.Telemetry, Start);

        _assumed.ActionSent("v_toggle_landing_system", Start.AddSeconds(1));

        Assert.Equal(new SignalValue(assumed, SignalSource.Assumed, Start.AddSeconds(1)), _layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void Resync_WhileMoving_SetsTheOppositeOfTheStateItMovesTo()
    {
        _layer.Publish(GameSignals.LandingGear, "deploying", SignalSource.Telemetry, Start);

        Assert.True(_assumed.Resync(GameSignals.LandingGear));

        Assert.Equal(new SignalValue("up", SignalSource.Assumed, Now), _layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void Resync_ASignalWithoutTwoRestingStates_ChangesNothingAndIsFalse()
    {
        _layer.GameStarted(Start);

        Assert.False(_assumed.Resync(GameSignals.OperatorMode));

        Assert.Equal(new SignalValue("flight", SignalSource.Assumed, Start), _layer.Value(GameSignals.OperatorMode));
    }

    [Fact]
    public void GameStarted_LeavesASignalWithoutStartStateUnknown()
    {
        _layer.GameStarted(Start);

        Assert.Null(_layer.Value(GameSignals.Seat));
        Assert.Null(_layer.Value(GameSignals.Warning("prox")));
    }

    [Fact]
    public void New_AnEffectThatSetsAMovingState_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new AssumedState(_layer, [new ActionEffect("v_deploy_landing_system", GameSignals.LandingGear, "deploying")], TimeProvider.System));
    }

    [Fact]
    public void New_AnEffectOnAStateTheSignalDoesNotHave_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new AssumedState(_layer, [new ActionEffect("v_toggle_landing_system", GameSignals.LandingGear, "sideways")], TimeProvider.System));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
