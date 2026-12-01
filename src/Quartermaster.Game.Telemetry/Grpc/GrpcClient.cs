using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;

namespace Quartermaster.Game.Telemetry.Grpc;

/// <summary>
/// Calls gRPC methods with .NET's own <see cref="HttpClient"/>, over HTTP/2 without TLS, with no package
/// (ADR 0004). Requests and responses are protobuf bytes, framed by <see cref="GrpcFraming"/>. A server
/// that does not answer throws <see cref="HttpRequestException"/>; one that answers with a status other
/// than OK throws <see cref="GrpcException"/>; a broken frame throws <see cref="InvalidDataException"/>.
/// </summary>
public sealed class GrpcClient : IDisposable
{
    /// <summary>How long a connection to the loopback address may take before the server counts as not answering.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);

    private const string ContentType = "application/grpc";

    private readonly HttpClient _http;

    /// <param name="handler">The handler, disposed with the client.</param>
    /// <param name="address">The server's address, such as <c>http://127.0.0.1:2942/</c>.</param>
    public GrpcClient(HttpMessageHandler handler, Uri address)
    {
        _http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = address,
            // A stream runs as long as the game does.
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    /// <summary>A client for a server on <c>127.0.0.1</c>, with no proxy.</summary>
    public static GrpcClient Loopback(int port) =>
        new(
            new SocketsHttpHandler { ConnectTimeout = ConnectTimeout, UseProxy = false },
            new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/")));

    /// <summary>The path of a method: <c>&lt;service&gt;/&lt;method&gt;</c>, relative to the address.</summary>
    public static Uri MethodPath(string service, string method) => new($"{service}/{method}", UriKind.Relative);

    /// <summary>Calls a unary method and gives its response, copied out of the reader's buffer, since the caller keeps it.</summary>
    public async Task<byte[]> UnaryAsync(Uri method, ReadOnlyMemory<byte> request, CancellationToken cancellationToken)
    {
        using var sent = Request(method, request);
        using var response = await SendAsync(sent, cancellationToken);
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        var reader = new GrpcFrameReader(body);
        var message = (await reader.ReadAsync(cancellationToken))?.ToArray();
        // Read to the end, so that the trailers arrive.
        while (await reader.ReadAsync(cancellationToken) is not null)
        {
        }

        ThrowUnlessOk(GrpcStatus.Read(response));
        return message ?? throw new GrpcException(new GrpcStatus(GrpcStatusCode.Internal, "The response holds no message."));
    }

    /// <summary>
    /// Calls a server-streaming method and gives each response as it arrives. The enumeration ends when the
    /// server ends the stream with OK. Each response is in one reused buffer, valid only until the enumeration
    /// moves on, so that a stream of frames costs no allocation per frame.
    /// </summary>
    /// <param name="answered">Called when the server's headers arrive, before the first response, so that
    /// a server that answers but sends nothing yet is told apart from one that is not there.</param>
    public async IAsyncEnumerable<ReadOnlyMemory<byte>> ServerStreamAsync(
        Uri method,
        ReadOnlyMemory<byte> request,
        Action? answered,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The request is kept until the stream ends, with the response it belongs to, so that its lifetime is plain.
        using var sent = Request(method, request);
        using var response = await SendAsync(sent, cancellationToken);
        answered?.Invoke();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        var reader = new GrpcFrameReader(body);
        while (await reader.ReadAsync(cancellationToken) is { } message)
        {
            yield return message;
        }

        ThrowUnlessOk(GrpcStatus.Read(response));
    }

    public void Dispose() => _http.Dispose();

    private static HttpRequestMessage Request(Uri method, ReadOnlyMemory<byte> request)
    {
        // The request framed in one buffer and sent from it, with no copy to an array of its own.
        var framed = new ArrayBufferWriter<byte>(GrpcFraming.PrefixLength + request.Length);
        GrpcFraming.Frame(request.Span, framed);
        var message = new HttpRequestMessage(HttpMethod.Post, method)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ReadOnlyMemoryContent(framed.WrittenMemory),
        };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue(ContentType);
        message.Headers.TE.Add(new TransferCodingWithQualityHeaderValue("trailers"));
        return message;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var code = (int)response.StatusCode;
            response.Dispose();
            throw new GrpcException(new GrpcStatus(GrpcStatusCode.Unknown, string.Create(CultureInfo.InvariantCulture, $"The server answered HTTP {code}.")));
        }

        return response;
    }

    private static void ThrowUnlessOk(GrpcStatus status)
    {
        if (!status.IsOk)
        {
            throw new GrpcException(status);
        }
    }
}
