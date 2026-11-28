using System.Globalization;
using System.Net.Http.Headers;

namespace Quartermaster.Game.Telemetry.Grpc;

/// <summary>
/// A call's outcome, from the <c>grpc-status</c> and <c>grpc-message</c> of the response's trailers, or of
/// its headers when the server sent no body (gRPC's "trailers-only" response).
/// </summary>
/// <param name="Message">The server's text, percent-decoded; empty when it sent none.</param>
internal readonly record struct GrpcStatus(GrpcStatusCode Code, string Message)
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

/// <summary>gRPC's status codes, numbered as on the wire.</summary>
internal enum GrpcStatusCode
{
    Ok = 0,
    Cancelled = 1,
    Unknown = 2,
    InvalidArgument = 3,
    DeadlineExceeded = 4,
    NotFound = 5,
    AlreadyExists = 6,
    PermissionDenied = 7,
    ResourceExhausted = 8,
    FailedPrecondition = 9,
    Aborted = 10,
    OutOfRange = 11,
    Unimplemented = 12,
    Internal = 13,
    Unavailable = 14,
    DataLoss = 15,
    Unauthenticated = 16,
}

/// <summary>A call that the server answered with a status other than OK, or with no gRPC response at all.</summary>
internal sealed class GrpcException : Exception
{
    public GrpcException()
        : this(new GrpcStatus(GrpcStatusCode.Unknown, ""))
    {
    }

    public GrpcException(string message)
        : this(new GrpcStatus(GrpcStatusCode.Unknown, message))
    {
    }

    public GrpcException(string message, Exception innerException)
        : base(message, innerException)
    {
        Status = new GrpcStatus(GrpcStatusCode.Unknown, message);
    }

    public GrpcException(GrpcStatus status)
        : base(status.ToString())
    {
        Status = status;
    }

    public GrpcStatus Status { get; }
}
