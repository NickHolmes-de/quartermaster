using Quartermaster.Pipe;
using Quartermaster.Ui.Link;

namespace Quartermaster.Tests.Ui.Link;

public sealed class BackgroundLinkTests : IDisposable
{
    private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    private readonly Queue<Func<PipeHandshake>> _outcomes = new();
    private readonly List<LinkState> _states = [];

    public void Dispose() => _stop.Dispose();

    [Fact]
    public void State_BeforeRunning_IsReaching()
    {
        var link = Link();

        Assert.IsType<Reaching>(link.State.Value);
        Assert.Equal("Reaching the background app…", link.State.Text);
    }

    [Fact]
    public async Task RunAsync_NoApp_SaysNotRunningOnceAndKeepsTrying()
    {
        _outcomes.Enqueue(() => new HandshakeUnreached());
        _outcomes.Enqueue(() => new HandshakeUnreached());
        _outcomes.Enqueue(() => new HandshakeUnreached());

        await Link().RunAsync(_stop.Token);

        var state = Assert.Single(_states);
        Assert.IsType<NotRunning>(state.Value);
        Assert.Empty(_outcomes);
    }

    [Fact]
    public async Task RunAsync_AppAnswersThenGoes_SaysConnectedThenNotRunning()
    {
        _outcomes.Enqueue(() => new HandshakeOpened(new MemoryStream()));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value));
    }

    [Fact]
    public async Task RunAsync_AppStartsAfterTheWindow_ConnectsOnceItAnswers()
    {
        _outcomes.Enqueue(() => new HandshakeUnreached());
        _outcomes.Enqueue(() => new HandshakeOpened(new MemoryStream()));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<NotRunning>(state.Value),
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value));
    }

    [Fact]
    public async Task RunAsync_FailureNotForeseen_SaysNotRunningAndKeepsTrying()
    {
        _outcomes.Enqueue(() => new HandshakeOpened(new MemoryStream()));
        _outcomes.Enqueue(() => throw new InvalidOperationException("a failure the pipe's handling did not foresee"));
        _outcomes.Enqueue(() => new HandshakeOpened(new MemoryStream()));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value),
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.IsType<NotRunning>(state.Value));
    }

    [Fact]
    public async Task RunAsync_AppRefusesTheVersion_SaysSoAndStopsTrying()
    {
        _outcomes.Enqueue(() => new HandshakeRefused("The background app speaks protocol 2, not 1"));
        _outcomes.Enqueue(() => throw new InvalidOperationException("tried again after a refusal"));

        await Link().RunAsync(_stop.Token);

        var state = Assert.Single(_states);
        Assert.IsType<TurnedAway>(state.Value);
        Assert.Equal("The background app refused this window: The background app speaks protocol 2, not 1.", state.Text);
        Assert.Single(_outcomes);
    }

    [Fact]
    public async Task RunAsync_AppRefusesWhileConnected_SaysSoAndStopsTrying()
    {
        var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new Refused("The app is stopping"), TestContext.Current.CancellationToken);
        stream.Position = 0;
        _outcomes.Enqueue(() => new HandshakeOpened(stream));
        _outcomes.Enqueue(() => throw new InvalidOperationException("tried again after a refusal"));

        await Link().RunAsync(_stop.Token);

        Assert.Collection(
            _states,
            state => Assert.IsType<Connected>(state.Value),
            state => Assert.Equal("The app is stopping", Assert.IsType<TurnedAway>(state.Value).Reason));
        Assert.Throws<ObjectDisposedException>(() => stream.Position);
    }

    /// <summary>
    /// A link whose handshakes are the queued outcomes, in turn, with no wait between them; once they are used up, the
    /// test's token is cancelled, which ends the run.
    /// </summary>
    private BackgroundLink Link()
    {
        var link = new BackgroundLink(
            _ =>
            {
                if (_outcomes.Count == 0)
                {
                    _stop.Cancel();
                    return Task.FromResult<PipeHandshake>(new HandshakeUnreached());
                }

                return Task.FromResult(_outcomes.Dequeue()());
            },
            TimeSpan.Zero);
        link.Changed += _states.Add;
        return link;
    }
}
