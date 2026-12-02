using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

public class TelemetrySignalsTests
{
    private readonly TelemetrySignals _signals = new(Schema);

    [Fact]
    public void Signals_AreThoseTheBuildHasAndThatAreConfirmed()
    {
        // Master mode is missing from the build, and the thrusters and gimbals wait on #33.
        Assert.Equal(
            [GameSignals.LandingGear, GameSignals.Vtol, GameSignals.Power, GameSignals.PowerShields, GameSignals.Seat, GameSignals.Breathable, "warning_pwr", "warning_prox"],
            _signals.Signals);
    }

    [Fact]
    public void Decode_TheBreathableFlagSet_IsYes()
    {
        Assert.Equal("yes", _signals.Decode(InEnvironment(new ProtoWriter().Bool(2, true)))[GameSignals.Breathable].State);
    }

    [Fact]
    public void Decode_TheBreathableFlagMissingFromAnEnvironmentThatIsSent_IsNo()
    {
        Assert.Equal("no", _signals.Decode(InEnvironment(new ProtoWriter().Float(1, -40)))[GameSignals.Breathable].State);
        Assert.Equal("no", _signals.Decode(InEnvironment(new ProtoWriter()))[GameSignals.Breathable].State);
    }

    [Fact]
    public void Decode_NoEnvironment_LeavesOutBreathable()
    {
        Assert.False(_signals.Decode(OnFootFrame()).ContainsKey(GameSignals.Breathable));
        Assert.False(_signals.Decode(InSeat()).ContainsKey(GameSignals.Breathable));
    }

    [Fact]
    public void Decode_ASeatedFrame_GivesEachSignalItsState()
    {
        var states = _signals.Decode(InSeat(prox: MinorFlashing, pwr: Off));

        Assert.Equal(
            new Dictionary<string, string?>
            {
                [GameSignals.LandingGear] = "down",
                [GameSignals.Vtol] = "off",
                [GameSignals.Power] = "on",
                [GameSignals.PowerShields] = "on",
                [GameSignals.Seat] = "seated",
                ["warning_pwr"] = "off",
                ["warning_prox"] = "minor",
            },
            states.ToDictionary(pair => pair.Key, pair => pair.Value.State));
    }

    [Fact]
    public void Decode_AMovingGear_GivesTheMovingState()
    {
        Assert.Equal("deploying", _signals.Decode(InSeat(gear: Deploying))[GameSignals.LandingGear].State);
    }

    [Fact]
    public void Decode_AFlagMissingFromAPartThatIsSent_IsItsDefault()
    {
        var states = _signals.Decode(InSeat(power: false, shields: false));

        Assert.Equal("off", states[GameSignals.Power].State);
        Assert.Equal("off", states[GameSignals.PowerShields].State);
    }

    [Fact]
    public void Decode_AnEnumMissingFromAPartThatIsSent_IsAValueTheTableDoesNotName()
    {
        var state = _signals.Decode(InSeat(gear: null))[GameSignals.LandingGear];

        Assert.Null(state.State);
        Assert.Equal("VEHICLE_COMPONENT_DEPLOYMENT_STATE_UNSPECIFIED", state.Value);
    }

    [Fact]
    public void Decode_OnFoot_LeavesOutTheShipsSignals()
    {
        var states = _signals.Decode(OnFootFrame());

        Assert.Equal([GameSignals.Seat], states.Keys);
        Assert.Equal("on_foot", states[GameSignals.Seat].State);
    }

    [Fact]
    public void Decode_AValueTheTableDoesNotName_HasNoState()
    {
        var state = _signals.Decode(OnFootFrame(Eva))[GameSignals.Seat];

        Assert.Equal(new TelemetryState(null, "ACTOR_LOCOMOTION_STATE_EVA"), state);
    }

    [Fact]
    public void Decode_ANumberTheEnumLacks_HasNoState()
    {
        var state = _signals.Decode(OnFootFrame(locomotion: 9))[GameSignals.Seat];

        Assert.Equal(new TelemetryState(null, "9"), state);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Decode_TwoNamesThatEndAlike_MatchesTheValueByItsWholeName(bool shorterFirst)
    {
        // ACTOR_LOCOMOTION_STATE_ON_FOOT ends in both _FOOT and _ON_FOOT; the table's order must not decide.
        var states = shorterFirst
            ? new Dictionary<string, string> { ["FOOT"] = "foot", ["ON_FOOT"] = "on_foot" }
            : new Dictionary<string, string> { ["ON_FOOT"] = "on_foot", ["FOOT"] = "foot" };
        var signals = new TelemetrySignals(Schema, [new TelemetryField(GameSignals.Seat, "actor.state.locomotion", states)]);

        Assert.Equal("on_foot", signals.Decode(OnFootFrame())[GameSignals.Seat].State);
    }

    [Fact]
    public void Decode_ASchemaWithoutTheFields_GivesNothing()
    {
        var signals = new TelemetrySignals(ProtoSchema.Empty);

        Assert.Empty(signals.Signals);
        Assert.Empty(signals.Decode(InSeat()));
    }

    [Fact]
    public void Decode_ABrokenFrame_Throws()
    {
        Assert.Throws<InvalidDataException>(() => _signals.Decode([0x1A, 0x05, 0x01]));
    }

    /// <summary>A frame of a player on foot with an environment part: <c>actor.environment</c>.</summary>
    private static byte[] InEnvironment(ProtoWriter environment) =>
        new ProtoWriter()
            .Message(6, new ProtoWriter().Message(2, new ProtoWriter().Int32(1, OnFoot)).Message(3, environment))
            .ToArray();
}
