using System.Net;
using System.Net.Http.Headers;
using Quartermaster.Game.Telemetry.Grpc;

namespace Quartermaster.Tests.Game.Telemetry.Grpc;

/// <summary>What a fake server saw of one request.</summary>
internal sealed record SeenRequest(HttpMethod Method, Version Version, HttpVersionPolicy Policy, Uri Uri, string? ContentType, string TE, byte[] Body);

/// <summary>
/// A handler that answers each request with a response the test makes, so that the gRPC client is tested
/// with made-up frames and no server.
/// </summary>
internal sealed class FakeGrpcHandler(Func<SeenRequest, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<SeenRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var seen = new SeenRequest(
            request.Method,
            request.Version,
            request.VersionPolicy,
            request.RequestUri!,
            request.Content?.Headers.ContentType?.MediaType,
            request.Headers.TE.ToString(),
            request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken));
        lock (Requests)
        {
            Requests.Add(seen);
        }

        return await respond(seen, cancellationToken);
    }
}

/// <summary>Made-up gRPC responses.</summary>
internal static class FakeGrpc
{
    public static readonly Uri Address = new("http://127.0.0.1:2942/");

    /// <summary>The messages, each framed, one after another.</summary>
    public static byte[] Body(params byte[][] messages) => [.. messages.SelectMany(message => GrpcFraming.Frame(message))];

    /// <summary>A response with a body and a status in its trailers; no status at all when <paramref name="status"/> is null.</summary>
    public static HttpResponseMessage Response(Stream body, int? status = 0, string? message = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        if (status is { } code)
        {
            response.TrailingHeaders.Add(GrpcStatus.StatusHeader, code.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (message is not null)
        {
            response.TrailingHeaders.Add(GrpcStatus.MessageHeader, message);
        }

        return response;
    }

    public static HttpResponseMessage Response(byte[] body, int? status = 0, string? message = null) =>
        Response(new TrickleStream(body), status, message);
}

/// <summary>
/// A body that gives one byte per read, so that every message is split across reads; with
/// <paramref name="breaks"/>, a read past its end throws, as a connection the game closed.
/// </summary>
internal sealed class TrickleStream(byte[] bytes, bool breaks = false) : Stream
{
    private int _position;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => bytes.Length;

    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (_position >= bytes.Length && breaks)
        {
            throw new IOException("The request was aborted.");
        }

        if (_position >= bytes.Length || buffer.Length == 0)
        {
            return 0;
        }

        buffer[0] = bytes[_position++];
        return 1;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Read(buffer.Span));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        Task.FromResult(Read(buffer.AsSpan(offset, count)));

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>A body that never ends: each read waits until it is cancelled, as a stream that sends nothing yet.</summary>
internal sealed class EndlessStream : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        await ReadAsync(buffer.AsMemory(offset, count), cancellationToken);

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
