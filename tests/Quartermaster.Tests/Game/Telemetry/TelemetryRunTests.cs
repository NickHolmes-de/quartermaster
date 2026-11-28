using Quartermaster.Game;
using Quartermaster.Game.Telemetry;
using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Tests.Game.Telemetry;

public sealed class TelemetryRunTests : IDisposable
{
    private static readonly GameInstall Live = new(@"C:\Games\StarCitizen\LIVE", "LIVE");

    private readonly AppLog _log = new(TextWriter.Null, TimeProvider.System, profile: null);
    private readonly GameStateLayer _layer;
    private readonly List<string> _calls = [];
    private readonly List<TaskCompletionSource> _delays = [];
    private readonly List<Action> _posted = [];
    private readonly TelemetryRun _run;
    private GameInstall? _install = Live;
    private bool _actionsNeeded;

    public TelemetryRunTests()
    {
        _layer = new GameStateLayer(GameSignals.All, _log, GameReadings.All);
        _run = new TelemetryRun(
            _layer,
            () => _install,
            () => _actionsNeeded,
            install => _calls.Add("start " + install.Channel),
            () => _calls.Add("stop"),
            (delay, cancellationToken) =>
            {
                Assert.Equal(TelemetryRun.Linger, delay);
                var wait = new TaskCompletionSource();
                cancellationToken.Register(() => wait.TrySetCanceled(cancellationToken));
                _delays.Add(wait);
                return wait.Task;
            },
            _posted.Add);
    }

    public void Dispose() => _log.Dispose();

    [Fact]
    public void ASubscriberToAGameSignal_StartsTheStream()
    {
        using var subscriber = _layer.Subscribe(GameSignals.LandingGear, _ => { });

        Assert.Equal(["start LIVE"], _calls);
    }

    [Fact]
    public void AReadingSubscriber_StartsTheStreamAndLetsItGoWhenItDoes()
    {
        var subscriber = _layer.SubscribeReading(GameReadings.Speed, _ => { });
        Assert.Equal(["start LIVE"], _calls);

        subscriber.Dispose();
        Assert.Single(_delays);
        _delays[0].SetResult();
        _posted[0]();

        Assert.Equal(["start LIVE", "stop"], _calls);
    }

    [Fact]
    public void OnlyTheGameStatusSubscriber_StartsNothing()
    {
        using var subscriber = _layer.Subscribe(GameSignals.GameStatus, _ => { });

        Assert.Empty(_calls);
    }

    [Fact]
    public void ASubscriberWhileTheGameDoesNotRun_StartsNothing()
    {
        _install = null;

        using var subscriber = _layer.Subscribe(GameSignals.LandingGear, _ => { });

        Assert.DoesNotContain("start LIVE", _calls);
    }

    [Fact]
    public void TheGameStarting_WithASubscriber_StartsTheStream()
    {
        _install = null;
        using var subscriber = _layer.Subscribe(GameSignals.LandingGear, _ => { });
        _calls.Clear();

        _install = Live;
        _run.Update();

        Assert.Equal(["start LIVE"], _calls);
    }

    [Fact]
    public void TheLastSubscriberGoing_StopsTheStreamAfterTheLinger()
    {
        var subscriber = _layer.Subscribe(GameSignals.LandingGear, _ => { });
        _calls.Clear();

        subscriber.Dispose();
        Assert.Empty(_calls);
        _delays.Single().SetResult();
        Assert.Empty(_calls);
        _posted.Single()();

        Assert.Equal(["stop"], _calls);
    }

    [Fact]
    public void ASubscriberAppearingWithinTheLinger_KeepsTheStream()
    {
        var subscriber = _layer.Subscribe(GameSignals.LandingGear, _ => { });
        subscriber.Dispose();

        // A new subscriber appears.
        using var next = _layer.Subscribe(GameSignals.Vtol, _ => { });

        Assert.True(_delays.Single().Task.IsCanceled);
        Assert.Empty(_posted);
        Assert.DoesNotContain("stop", _calls);
    }

    [Fact]
    public void AnAnswerNeeded_WhileTheActionsAreNotKnown_StartsTheStream()
    {
        _actionsNeeded = true;

        _run.Update();

        Assert.Equal(["start LIVE"], _calls);
    }

    [Fact]
    public void TheActionsKnown_WithNoSubscriber_StopTheStreamAfterTheLinger()
    {
        _actionsNeeded = true;
        _run.Update();

        _actionsNeeded = false;
        _run.Update();
        _delays.Single().SetResult();
        _posted.Single()();

        Assert.Equal(["start LIVE", "stop"], _calls);
    }

    [Fact]
    public void TheGameStopping_StopsTheStreamAtOnce()
    {
        using var subscriber = _layer.Subscribe(GameSignals.LandingGear, _ => { });

        _install = null;
        _run.Update();

        Assert.Equal(["start LIVE", "stop"], _calls);
    }
}
