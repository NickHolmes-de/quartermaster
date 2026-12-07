using System.IO.Pipes;
using Quartermaster.Logging;
using Quartermaster.Pipe;
using Quartermaster.Protocol;

namespace Quartermaster.Tests.Protocol;

public sealed class PipeClientTests : IDisposable
{
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(200);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly string _name = $"Quartermaster.Tests.{Guid.NewGuid():N}";

    public PipeClientTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConnectAsync_NoPipe_IsUnreached()
    {
        var outcome = await PipeClient.ConnectAsync(_name, Token, ShortWait);

        Assert.IsType<HandshakeUnreached>(outcome.Value);
    }

    [Fact]
    public async Task ConnectAsync_TheAppsServer_OpensTheConnection()
    {
        using var server = new PipeServer(_name, item => item(), _log);
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Connected += connected.SetResult;
        server.Start();

        var outcome = await PipeClient.ConnectAsync(_name, Token);

        var opened = Assert.IsType<HandshakeOpened>(outcome.Value);
        await using var stream = opened.Stream;
        await connected.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
    }

    [Fact]
    public async Task ConnectAsync_ServerRefuses_GivesItsReason()
    {
        var serving = ServeOnceAsync(new Refused("The background app speaks protocol 2, not 1"));

        var outcome = await PipeClient.ConnectAsync(_name, Token);

        var refused = Assert.IsType<HandshakeRefused>(outcome.Value);
        Assert.Equal("The background app speaks protocol 2, not 1", refused.Reason);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_ServerAnswersAnotherVersion_IsRefusedNamingBoth()
    {
        var serving = ServeOnceAsync(new Hello(PipeFraming.Version + 1));

        var outcome = await PipeClient.ConnectAsync(_name, Token);

        var refused = Assert.IsType<HandshakeRefused>(outcome.Value);
        Assert.Equal($"The background app speaks protocol {PipeFraming.Version + 1}, not {PipeFraming.Version}", refused.Reason);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_ServerClosesWithoutAnswer_IsUnreached()
    {
        var serving = ServeOnceAsync(answer: null);

        var outcome = await PipeClient.ConnectAsync(_name, Token);

        Assert.IsType<HandshakeUnreached>(outcome.Value);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PipeClient.ConnectAsync(_name, cancelled.Token));
    }

    /// <summary>A server of the test's own that takes one client's hello, sends <paramref name="answer"/> unless it is
    /// null, and closes.</summary>
    private Task ServeOnceAsync(PipeMessage? answer)
    {
        var server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        return Task.Run(
            async () =>
            {
                await using (server)
                {
                    await server.WaitForConnectionAsync(Token);
                    Assert.IsType<Hello>(await PipeFraming.ReadAsync(server, Token));
                    if (answer is not null)
                    {
                        await PipeFraming.WriteAsync(server, answer, Token);
                    }
                }
            },
            Token);
    }
}
