using System.IO.Pipes;
using Mags.Logging;
using Mags.Pipe;
using Mags.Protocol;

namespace Mags.Tests.Protocol;

public sealed class PipeClientTests : IDisposable
{
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(200);

    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly string _name = $"Mags.Tests.{Guid.NewGuid():N}";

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
        var outcome = await new PipeClient(_name, connectWait: ShortWait).ConnectAsync(Token);

        Assert.IsType<HandshakeUnreached>(outcome.Value);
    }

    [Fact]
    public async Task ConnectAsync_TheAppsServer_OpensTheConnection()
    {
        using var server = new PipeServer(_name, item => item(), _log);
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Connected += connected.SetResult;
        server.Start();

        var outcome = await new PipeClient(_name).ConnectAsync(Token);

        var opened = Assert.IsType<HandshakeOpened>(outcome.Value);
        await using var stream = opened.Stream;
        await connected.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
    }

    [Theory]
    [InlineData(RefusalReason.VersionDiffers)]
    [InlineData(RefusalReason.NoHelloInTime)]
    [InlineData(RefusalReason.FirstMessageNotHello)]
    [InlineData(RefusalReason.LengthOutsideBound)]
    [InlineData(RefusalReason.NotAMessage)]
    public async Task ConnectAsync_ServerRefuses_GivesItsReasonAndVersion(RefusalReason reason)
    {
        var serving = ServeOnceAsync(new AppMessage.Refused(reason, ProtocolVersion.Current + 1));

        var outcome = await new PipeClient(_name).ConnectAsync(Token);

        Assert.Equal(new HandshakeRefused(reason, ProtocolVersion.Current + 1), outcome.Value);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_ServerAnswersNoHello_IsRefusedAsFirstMessageNotHello()
    {
        var serving = ServeOnceAsync(new AppMessage.CloseUi());

        var outcome = await new PipeClient(_name).ConnectAsync(Token);

        Assert.Equal(new HandshakeRefused(RefusalReason.FirstMessageNotHello, null), outcome.Value);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_ServerAnswersAnotherVersion_IsRefusedWithItsVersion()
    {
        var serving = ServeOnceAsync(new AppMessage.Hello(ProtocolVersion.Current + 1));

        var outcome = await new PipeClient(_name).ConnectAsync(Token);

        Assert.Equal(new HandshakeRefused(RefusalReason.VersionDiffers, ProtocolVersion.Current + 1), outcome.Value);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_ServerClosesWithoutAnswer_IsUnreached()
    {
        var serving = ServeOnceAsync(answer: null);

        var outcome = await new PipeClient(_name).ConnectAsync(Token);

        Assert.IsType<HandshakeUnreached>(outcome.Value);
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_NoAnswerWithinItsWait_IsUnreached()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var serving = ServeOnceAsync(answer: null, holdUntil: stop.Token);

        var outcome = await new PipeClient(_name, answerWait: ShortWait).ConnectAsync(Token);

        Assert.IsType<HandshakeUnreached>(outcome.Value);
        await stop.CancelAsync();
        await serving;
    }

    [Fact]
    public async Task ConnectAsync_Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new PipeClient(_name).ConnectAsync(cancelled.Token));
    }

    /// <summary>A server of the test's own that takes one client's hello, sends <paramref name="answer"/> unless it is
    /// null, holds the connection until <paramref name="holdUntil"/> is cancelled, if given, and closes.</summary>
    private Task ServeOnceAsync(AppMessage? answer, CancellationToken? holdUntil = null)
    {
        var server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        return Task.Run(
            async () =>
            {
                await using (server)
                {
                    await server.WaitForConnectionAsync(Token);
                    Assert.IsType<UiMessage.Hello>(await PipeFraming.ReadUiMessageAsync(server, Token));
                    if (answer is not null)
                    {
                        await PipeFraming.WriteAsync(server, answer, Token);
                    }

                    if (holdUntil is { } hold)
                    {
                        // Until the client has given up waiting; the test cancels it.
                        try
                        {
                            await Task.Delay(Timeout.InfiniteTimeSpan, hold);
                        }
                        catch (OperationCanceledException)
                        {
                        }
                    }
                }
            },
            Token);
    }
}
