using System.Buffers.Binary;
using System.IO.Pipes;
using Mags.Protocol;

namespace Mags.Tests.Protocol;

/// <summary>The server's half of the handshake and refusing, against the client's half or a UI's end.</summary>
public sealed class AppEndTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly string _name = $"Mags.Tests.{Guid.NewGuid():N}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnswerHelloAsync_TheClientsHello_OpensBothHalves()
    {
        var answering = AnswerOnceAsync(Wait);

        var outcome = await new PipeClient(_name).ConnectAsync(Token);

        var opened = Assert.IsType<HandshakeOpened>(outcome.Value);
        await using var end = opened.End;
        Assert.IsType<ClientOpened>((await answering.WaitAsync(Wait, Token)).Value);
    }

    [Fact]
    public async Task AnswerHelloAsync_HelloOfAnotherVersion_RefusesWithTheAppsVersion()
    {
        var answering = AnswerOnceAsync(Wait);
        await using var ui = await ConnectAsync();

        await ui.WriteAsync(new UiMessage.Hello(Contract.ProtocolVersion + 1), Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.VersionDiffers, Contract.ProtocolVersion), await ui.ReadAsync(Token).WaitAsync(Wait, Token));
        Assert.Equal(new ClientRefused(RefusalReason.VersionDiffers, Contract.ProtocolVersion + 1), (await answering.WaitAsync(Wait, Token)).Value);
    }

    [Fact]
    public async Task AnswerHelloAsync_NoHelloInTime_Refuses()
    {
        var answering = AnswerOnceAsync(TimeSpan.FromMilliseconds(200));
        await using var ui = await ConnectAsync();

        Assert.Equal(new AppMessage.Refused(RefusalReason.NoHelloInTime, Contract.ProtocolVersion), await ui.ReadAsync(Token).WaitAsync(Wait, Token));
        Assert.Equal(new ClientRefused(RefusalReason.NoHelloInTime, null), (await answering.WaitAsync(Wait, Token)).Value);
    }

    [Fact]
    public async Task AnswerHelloAsync_FirstMessageNotHello_Refuses()
    {
        var answering = AnswerOnceAsync(Wait);
        await using var ui = await ConnectAsync();

        await ui.WriteAsync(new UiMessage.SetCallouts(On: true), Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.FirstMessageNotHello, Contract.ProtocolVersion), await ui.ReadAsync(Token).WaitAsync(Wait, Token));
        Assert.Equal(new ClientRefused(RefusalReason.FirstMessageNotHello, null), (await answering.WaitAsync(Wait, Token)).Value);
    }

    [Fact]
    public async Task AnswerHelloAsync_LengthOutsideTheBound_RefusesWithItsReason()
    {
        var answering = AnswerOnceAsync(Wait);
        await using var client = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(Wait, Token);
        var prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, PipeFraming.MaxLength + 1);

        await client.WriteAsync(prefix, Token);
        await client.FlushAsync(Token);

        Assert.Equal(new AppMessage.Refused(RefusalReason.LengthOutsideBound, Contract.ProtocolVersion), await PipeFraming.ReadAppMessageAsync(client, Token).WaitAsync(Wait, Token));
        Assert.Equal(new ClientRefused(RefusalReason.LengthOutsideBound, null), (await answering.WaitAsync(Wait, Token)).Value);
    }

    [Fact]
    public async Task AnswerHelloAsync_PipeClosedEarly_IsGone()
    {
        var answering = AnswerOnceAsync(Wait);
        var ui = await ConnectAsync();

        await ui.DisposeAsync();

        Assert.IsType<ClientGone>((await answering.WaitAsync(Wait, Token)).Value);
    }

    [Fact]
    public async Task RefuseAsync_ClientReadsAndCloses_EndsOnceItCloses()
    {
        await using var server = Server();
        var refusing = Task.Run(
            async () =>
            {
                await server.WaitForConnectionAsync(Token);
                using var end = new AppEnd(server);
                await end.RefuseAsync(RefusalReason.NotAMessage, Token);
            },
            Token);
        var ui = await ConnectAsync();

        Assert.Equal(new AppMessage.Refused(RefusalReason.NotAMessage, Contract.ProtocolVersion), await ui.ReadAsync(Token).WaitAsync(Wait, Token));
        await ui.DisposeAsync();

        await refusing.WaitAsync(AppEnd.RefusedWait / 2, Token);
    }

    /// <summary>
    /// The app's end of one connection, answering its hello within <paramref name="helloWait"/>. Its wait for the client
    /// begins before this returns, so that a client that connects and closes at once is seen as gone, never as a
    /// client closed before the wait (<see cref="Mags.Pipe.PipeServer.WaitForClientAsync"/>).
    /// </summary>
    private Task<ClientHandshake> AnswerOnceAsync(TimeSpan helloWait)
    {
        var server = Server();
        var connecting = server.WaitForConnectionAsync(Token);
        return Task.Run(
            async () =>
            {
                await using (server)
                {
                    await connecting;
                    using var end = new AppEnd(server);
                    return await end.AnswerHelloAsync(helloWait, Token);
                }
            },
            Token);
    }

    private NamedPipeServerStream Server() =>
        new(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    /// <summary>A UI's end of a connection that has made no handshake, to send what the client's half never does.</summary>
    private async Task<UiEnd> ConnectAsync()
    {
        var client = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(Wait, Token);
        return new UiEnd(client);
    }
}
