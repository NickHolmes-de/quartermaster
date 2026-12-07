using System.Globalization;
using System.Net.Http.Headers;

namespace Quartermaster.Game.Telemetry.Grpc;

/// <summary>
/// A call's outcome, from the <c>grpc-status</c> and <c>grpc-message</c> of the response's trailers, or of
/// its headers when the server sent no body (gRPC's "trailers-only" response).
/// </summary>
/// <param name="Message">The server's text, percent-decoded; empty when it sent none.</param>
public readonly record struct GrpcStatus(GrpcStatusCode Code, string Message)
{
    public const string StatusHeader = "grpc-status";
    public const string MessageHeader = "grpc-message";

    public bool IsOk => Code == GrpcStatusCode.Ok;

    /// <summary>
    /// The status of a response whose body has been read to its end, so that its trailers have arrived. A
    /// response with no <c>grpc-status</c>, or one that is not a number, is <see cref="GrpcStatusCode.Unknown"/>.
    /// </summary>
    public static GrpcStatus Read(HttpResponseMessage response)
    {
        HttpHeaders headers = response.TrailingHeaders.Contains(StatusHeader) ? response.TrailingHeaders : response.Headers;
        if (!headers.TryGetValues(StatusHeader, out var values))
        {
            return new GrpcStatus(GrpcStatusCode.Unknown, "The response has no grpc-status.");
        }

        var text = values.FirstOrDefault();
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var code))
        {
            return new GrpcStatus(GrpcStatusCode.Unknown, $"The response's grpc-status is not a number: {text}");
        }

        var message = headers.TryGetValues(MessageHeader, out var messages) ? Uri.UnescapeDataString(messages.FirstOrDefault() ?? "") : "";
        return new GrpcStatus((GrpcStatusCode)code, message);
    }

    public override string ToString() => Message.Length == 0 ? Code.ToString() : $"{Code}: {Message}";
}
