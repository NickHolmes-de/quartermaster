using System.Net;
using Quartermaster.Game.Telemetry.Grpc;

namespace Quartermaster.Tests.Game.Telemetry.Grpc;

public class GrpcClientTests
{
    private static readonly Uri Method = GrpcClient.MethodPath("p.Service", "Method");

    [Fact]
    public async Task ServerStreamAsync_TheRequest_IsGrpcOverHttp2()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body())));
        using var client = new GrpcClient(handler, FakeGrpc.Address);

        await foreach (var _ in client.ServerStreamAsync(Method, new byte[] { 8, 1 }, null, CancellationToken.None))
        {
        }

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(HttpVersion.Version20, request.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionExact, request.Policy);
        Assert.Equal("http://127.0.0.1:2942/p.Service/Method", request.Uri.AbsoluteUri);
        Assert.Equal("application/grpc", request.ContentType);
        Assert.Equal("trailers", request.TE);
        Assert.Equal([0, 0, 0, 0, 2, 8, 1], request.Body);
    }

    [Fact]
    public async Task ServerStreamAsync_FramesThenOk_GivesEachFrameAfterTheAnswer()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body([1], [2, 3]))));
        using var client = new GrpcClient(handler, FakeGrpc.Address);
        var seen = new List<string>();

        await foreach (var frame in client.ServerStreamAsync(Method, ReadOnlyMemory<byte>.Empty, () => seen.Add("answered"), CancellationToken.None))
        {
            seen.Add(string.Join(" ", frame.ToArray()));
        }

        Assert.Equal(["answered", "1", "2 3"], seen);
    }

    [Fact]
    public async Task ServerStreamAsync_AnErrorInTheTrailers_ThrowsAfterTheFrames()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body([1]), status: 12, message: "no%20such%20method")));
        using var client = new GrpcClient(handler, FakeGrpc.Address);
        var frames = 0;

        var error = await Assert.ThrowsAsync<GrpcException>(async () =>
        {
            await foreach (var _ in client.ServerStreamAsync(Method, ReadOnlyMemory<byte>.Empty, null, CancellationToken.None))
            {
                frames++;
            }
        });

        Assert.Equal(1, frames);
        Assert.Equal(GrpcStatusCode.Unimplemented, error.Status.Code);
        Assert.Equal("no such method", error.Status.Message);
    }

    [Fact]
    public async Task ServerStreamAsync_FramesAfterTheHeaders_KeepTheRequestUntilTheStreamEnds()
    {
        HttpRequestMessage? sent = null;
        var handler = new RecordingHandler(request => sent = request, FakeGrpc.Body([1], [2]));
        using var client = new GrpcClient(handler, FakeGrpc.Address);
        var frames = new List<string>();
        var disposedWhileStreaming = new List<bool>();

        await foreach (var frame in client.ServerStreamAsync(Method, new byte[] { 8, 1 }, null, CancellationToken.None))
        {
            frames.Add(string.Join(" ", frame.ToArray()));
            disposedWhileStreaming.Add(RequestDisposed(sent!));
        }

        Assert.Equal(["1", "2"], frames);
        Assert.Equal([false, false], disposedWhileStreaming);
        Assert.True(RequestDisposed(sent!));
    }

    [Fact]
    public async Task UnaryAsync_AMessageThenOk_GivesTheMessage()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body([4, 5]))));
        using var client = new GrpcClient(handler, FakeGrpc.Address);

        Assert.Equal([4, 5], await client.UnaryAsync(Method, ReadOnlyMemory<byte>.Empty, CancellationToken.None));
    }

    [Fact]
    public async Task UnaryAsync_AStatusInTheHeadersOnly_Throws()
    {
        // gRPC's "trailers-only" response: no body, and the status in the headers.
        var handler = new FakeGrpcHandler((_, _) =>
        {
            var response = FakeGrpc.Response([], status: null);
            response.Headers.Add(GrpcStatus.StatusHeader, "14");
            return Task.FromResult(response);
        });
        using var client = new GrpcClient(handler, FakeGrpc.Address);

        var error = await Assert.ThrowsAsync<GrpcException>(() => client.UnaryAsync(Method, ReadOnlyMemory<byte>.Empty, CancellationToken.None));

        Assert.Equal(GrpcStatusCode.Unavailable, error.Status.Code);
    }

    [Fact]
    public async Task UnaryAsync_NoStatus_ThrowsUnknown()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body([1]), status: null)));
        using var client = new GrpcClient(handler, FakeGrpc.Address);

        var error = await Assert.ThrowsAsync<GrpcException>(() => client.UnaryAsync(Method, ReadOnlyMemory<byte>.Empty, CancellationToken.None));

        Assert.Equal(GrpcStatusCode.Unknown, error.Status.Code);
    }

    [Fact]
    public async Task UnaryAsync_AnHttpError_Throws()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var client = new GrpcClient(handler, FakeGrpc.Address);

        var error = await Assert.ThrowsAsync<GrpcException>(() => client.UnaryAsync(Method, ReadOnlyMemory<byte>.Empty, CancellationToken.None));

        Assert.Contains("404", error.Status.Message, StringComparison.Ordinal);
    }

    /// <summary>Whether the request was disposed, which disposes its content.</summary>
    private static bool RequestDisposed(HttpRequestMessage request)
    {
        try
        {
            request.Content!.ReadAsStream().Dispose();
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>A handler that keeps the request it is sent and answers with a body and OK.</summary>
    private sealed class RecordingHandler(Action<HttpRequestMessage> sent, byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            sent(request);
            return Task.FromResult(FakeGrpc.Response(body));
        }
    }
}
