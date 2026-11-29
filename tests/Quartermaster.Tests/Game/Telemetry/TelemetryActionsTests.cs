using Quartermaster.Game.Input;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;
using Quartermaster.Tests.Game.Telemetry.Grpc;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

public sealed class TelemetryActionsTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly List<int> _ports = [];
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();
    private readonly FakeGrpcHandler _handler;
    private readonly TelemetryActions _actions;
    private int _known;

    public TelemetryActionsTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _handler = new FakeGrpcHandler((_, _) => Task.FromResult(_responses.Dequeue()()));
        _actions = new TelemetryActions(
            port =>
            {
                _ports.Add(port);
                // The fake handler takes requests after a client has disposed it.
                return new GrpcClient(_handler, FakeGrpc.Address);
            },
            _log);
        _actions.Changed += () => Interlocked.Increment(ref _known);
    }

    public void Dispose()
    {
        _actions.Dispose();
        _handler.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task Answered_ABuildThatTakesActions_ReadsTheListOnThatPort()
    {
        _responses.Enqueue(() => List("v_lights", "v_invoke_ping"));

        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntilKnown();

        Assert.Equal([64000], _ports);
        Assert.Equal(new TriggerableAction("v_lights", "Other", false), _actions.Find("v_lights"));
        Assert.Null(_actions.Find("v_toggle_landing_system"));
    }

    [Fact]
    public async Task TriggerAsync_AnActionOfTheList_RunsItOnThePortThatAnswered()
    {
        _responses.Enqueue(() => List("v_lights"));
        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntilKnown();
        _responses.Enqueue(() => FakeGrpc.Response(FakeGrpc.Body(new ProtoWriter().Varint(1, 7).ToArray())));

        var answer = await _actions.TriggerAsync("v_lights", null, TestContext.Current.CancellationToken);

        Assert.Equal(new TriggerAnswer(TriggerStatus.Filtered, "FILTERED"), answer);
        Assert.Equal("/sc.game.telemetry.v1.GameTelemetryService/TriggerGameAction", _handler.Requests.Last().Uri.AbsolutePath);
        Assert.Equal([64000], _ports);
    }

    [Fact]
    public async Task Answered_ABuildWithoutActions_KnowsThereAreNoneWithoutACall()
    {
        _actions.Answered(TelemetrySchema(), 64000);
        await WaitUntilKnown();

        Assert.Empty(_handler.Requests);
        Assert.Null(_actions.Find("v_lights"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _actions.TriggerAsync("v_lights", null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Answered_AServiceThatRefusesTheList_KnowsThereAreNone()
    {
        // 4.10 LIVE answers UNIMPLEMENTED.
        _responses.Enqueue(() => FakeGrpc.Response(FakeGrpc.Body(), status: 12));

        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntilKnown();

        Assert.Null(_actions.Find("v_lights"));
        Assert.Contains("takes no actions (Unimplemented)", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Answered_AListThatCantBeRead_IsReadAtTheNextAnswer()
    {
        _responses.Enqueue(() => throw new HttpRequestException("No connection could be made."));
        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntil(() => _logText.ToString().Contains("can't be read", StringComparison.Ordinal));
        Assert.False(_actions.IsKnown);

        _responses.Enqueue(() => List("v_lights"));
        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntilKnown();

        Assert.NotNull(_actions.Find("v_lights"));
    }

    [Fact]
    public async Task Answered_AgainOnceKnown_ReadsNothing()
    {
        _responses.Enqueue(() => List("v_lights"));
        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntilKnown();

        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64001);

        Assert.Single(_handler.Requests);
        Assert.Equal(1, _known);
    }

    [Fact]
    public async Task Reset_AtTheGamesStop_ForgetsTheListAndSaysSo()
    {
        _responses.Enqueue(() => List("v_lights"));
        _actions.Answered(TelemetryClientTests.ActionsSchema(), 64000);
        await WaitUntilKnown();

        _actions.Reset();

        Assert.False(_actions.IsKnown);
        Assert.Null(_actions.Find("v_lights"));
        Assert.Equal(2, Volatile.Read(ref _known));
    }

    [Fact]
    public void Reset_WithNoListKnown_SaysNothing()
    {
        _actions.Reset();

        Assert.Equal(0, Volatile.Read(ref _known));
    }

    private static HttpResponseMessage List(params string[] names)
    {
        var response = new ProtoWriter();
        foreach (var name in names)
        {
            response.Message(1, new ProtoWriter().String(1, name).String(2, "Other").Bool(3, name == "v_invoke_ping"));
        }

        return FakeGrpc.Response(FakeGrpc.Body(response.ToArray()));
    }

    private Task WaitUntilKnown() => WaitUntil(() => _actions.IsKnown && Volatile.Read(ref _known) > 0);

    /// <summary>Waits until the read, running off the test's thread, has got as far as the condition says.</summary>
    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var tries = 0; !condition(); tries++)
        {
            Assert.True(tries < 500, "The read did not get there in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
