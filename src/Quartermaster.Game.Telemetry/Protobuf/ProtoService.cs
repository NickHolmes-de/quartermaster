namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>A gRPC service and its methods.</summary>
/// <param name="FullName">Its full name, such as <c>sc.game.telemetry.v1.GameTelemetryService</c>.</param>
public sealed record ProtoService(string FullName, IReadOnlyList<ProtoMethod> Methods)
{
    /// <summary>The method of that name; null when missing.</summary>
    public ProtoMethod? Method(string name) => Methods.FirstOrDefault(method => method.Name == name);
}
