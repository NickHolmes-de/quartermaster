namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>A method of a service, with the full names of its request and response messages.</summary>
public sealed record ProtoMethod(string Name, string InputType, string OutputType, bool ClientStreaming, bool ServerStreaming);
