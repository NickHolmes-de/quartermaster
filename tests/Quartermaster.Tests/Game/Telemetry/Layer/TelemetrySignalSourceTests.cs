using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Layer;
using Quartermaster.GameState;
using Quartermaster.Logging;
using static Quartermaster.Tests.Game.Telemetry.Frames;

namespace Quartermaster.Tests.Game.Telemetry.Layer;

public sealed class TelemetrySignalSourceTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly GameStateLayer _layer;
    private readonly TelemetrySignalSource _source;
    private readonly TelemetrySignals _signals = new(Schema);

    public TelemetrySignalSourceTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _layer = new GameStateLayer(GameSignals.All, _log);
        _source = new TelemetrySignalSource(_layer, GameSignals.Effects, _log);

        // The game runs, as the detection says.
        _layer.Claim(GameSignals.GameStatus, SignalSource.Game);
        _layer.Publish(GameSignals.GameStatus, GameSignals.Running, SignalSource.Game, Start);
        _layer.GameStarted(Start);
    }

    public void Dispose() => _log.Dispose();

    [Fact]
    public void Apply_ASeatedFrame_ClaimsAndPublishesEachSignalWithTheFramesTime()
    {
        Apply(InSeat(prox: MajorOn), 1);

        Assert.Equal(new SignalValue("down", SignalSource.Telemetry, At(1)), _layer.Value(GameSignals.LandingGear));
        Assert.Equal(new SignalValue("major", SignalSource.Telemetry, At(1)), _layer.Value("warning_prox"));
        Assert.Equal(new SignalValue("seated", SignalSource.Telemetry, At(1)), _layer.Value(GameSignals.Seat));
        Assert.True(_layer.IsClaimed(GameSignals.LandingGear));
        Assert.Equal(7, _source.Claimed.Count);
    }

    [Fact]
    public void Apply_ASignalNotConfirmedOrMissingFromTheBuild_LeavesItToAssumedState()
    {
        Apply(InSeat(engines: false), 1);

        Assert.False(_layer.IsClaimed(GameSignals.PowerThrusters));
        Assert.False(_layer.IsClaimed(GameSignals.Gimbals));
        Assert.False(_layer.IsClaimed(GameSignals.MasterMode));
        Assert.Equal(new SignalValue("on", SignalSource.Assumed, Start), _layer.Value(GameSignals.PowerThrusters));
        Assert.Equal(new SignalValue("scm", SignalSource.Assumed, Start), _layer.Value(GameSignals.MasterMode));
    }

    [Fact]
    public void Apply_AClaimedSignal_SubscriberIsToldOnlyAtAChange()
    {
        var told = new List<SignalValue?>();
        _layer.Subscribe(GameSignals.LandingGear, told.Add);

        Apply(InSeat(gear: Retracted), 1);
        Apply(InSeat(gear: Retracted), 2);
        Apply(InSeat(gear: Deploying), 3);

        Assert.Equal(
            [
                new SignalValue("down", SignalSource.Assumed, Start),
                new SignalValue("up", SignalSource.Telemetry, At(1)),
                new SignalValue("deploying", SignalSource.Telemetry, At(3)),
            ],
            told);
    }

    [Fact]
    public void Apply_APressWhileClaimed_DoesNotOverrideTelemetry()
    {
        var assumed = new AssumedState(_layer, GameSignals.Effects, TimeProvider.System);
        Apply(InSeat(gear: Deployed), 1);

        assumed.ActionSent("v_retract_landing_system", At(2));

        Assert.Equal(new SignalValue("down", SignalSource.Telemetry, At(1)), _layer.Value(GameSignals.LandingGear));
    }

    [Fact]
    public void Apply_LeavingTheSeat_HandsTheShipsLastStatesToAssumedState()
    {
        Apply(InSeat(gear: Retracted, vtol: Deploying, power: false, prox: MajorOn), 1);

        Apply(OnFootFrame(), 2);

        Assert.Equal(new SignalValue("up", SignalSource.Assumed, At(2)), _layer.Value(GameSignals.LandingGear));
        // A moving state passes the state it moves to.
        Assert.Equal(new SignalValue("on", SignalSource.Assumed, At(2)), _layer.Value(GameSignals.Vtol));
        Assert.Equal(new SignalValue("off", SignalSource.Assumed, At(2)), _layer.Value(GameSignals.Power));
        // The warnings, which no action sets, turn unknown.
        Assert.Null(_layer.Value("warning_prox"));
        Assert.False(_layer.IsClaimed(GameSignals.LandingGear));
        Assert.Equal(new SignalValue("on_foot", SignalSource.Telemetry, At(2)), _layer.Value(GameSignals.Seat));
        Assert.Equal([GameSignals.Seat], _source.Claimed);
    }

    [Fact]
    public void Apply_SittingDownAgain_ClaimsTheShipsSignalsAgain()
    {
        Apply(InSeat(gear: Retracted), 1);
        Apply(OnFootFrame(), 2);

        Apply(InSeat(gear: Deployed), 3);

        Assert.Equal(new SignalValue("down", SignalSource.Telemetry, At(3)), _layer.Value(GameSignals.LandingGear));
        Assert.True(_layer.IsClaimed(GameSignals.LandingGear));
    }

    [Fact]
    public void Apply_AFieldGoingMissing_ReleasesItsSignal()
    {
        Apply(InSeat(gear: Deployed), 1);

        // The gear's enum left out: its default, a value the table does not name.
        Apply(InSeat(gear: null), 2);

        Assert.False(_layer.IsClaimed(GameSignals.LandingGear));
        Assert.Equal(new SignalValue("down", SignalSource.Assumed, Start), _layer.Value(GameSignals.LandingGear));
        Assert.True(_layer.IsClaimed(GameSignals.Vtol));
    }

    [Fact]
    public void Apply_AnUnnamedValue_ReleasesTheSignalAndLogsOnce()
    {
        Apply(OnFootFrame(), 1);

        Apply(OnFootFrame(Eva), 2);
        Apply(OnFootFrame(), 3);
        Apply(OnFootFrame(Eva), 4);

        Assert.False(_layer.IsClaimed(GameSignals.Seat));
        Assert.Null(_layer.Value(GameSignals.Seat));
        var logged = _logText.ToString().Split('\n').Count(line => line.Contains("ACTOR_LOCOMOTION_STATE_EVA", StringComparison.Ordinal));
        Assert.Equal(1, logged);
        Assert.Contains("INFO The telemetry stream gives seat the value ACTOR_LOCOMOTION_STATE_EVA", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Ended_ReleasesEverySignalAndHandsOverThoseWithActions()
    {
        Apply(InSeat(gear: Retracted, prox: MajorOn), 1);

        _source.Ended(At(5));

        Assert.Empty(_source.Claimed);
        Assert.Equal(new SignalValue("up", SignalSource.Assumed, At(5)), _layer.Value(GameSignals.LandingGear));
        Assert.Null(_layer.Value(GameSignals.Seat));
        Assert.Null(_layer.Value("warning_prox"));
        Assert.False(_layer.IsClaimed(GameSignals.Seat));
    }

    [Fact]
    public void Ended_AfterTheGameStopped_LeavesEverySignalUnknown()
    {
        Apply(InSeat(gear: Retracted), 1);
        _layer.Publish(GameSignals.GameStatus, GameSignals.NotRunning, SignalSource.Game, At(4));
        _layer.GameStopped();

        _source.Ended(At(5));

        Assert.Null(_layer.Value(GameSignals.LandingGear));
        Assert.Null(_layer.Value(GameSignals.Seat));
    }

    private static DateTimeOffset At(int seconds) => Start.AddSeconds(seconds);

    private void Apply(byte[] frame, int seconds) => _source.Apply(_signals.Decode(frame), At(seconds));
}
