namespace Quartermaster.Game.Telemetry.Grpc;

/// <summary>A call that the server answered with a status other than OK, or with no gRPC response at all.</summary>
public sealed class GrpcException : Exception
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
