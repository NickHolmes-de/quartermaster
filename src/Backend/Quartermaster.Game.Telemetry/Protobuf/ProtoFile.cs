namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>One decoded <c>.proto</c> file, with its nested messages and enums listed flat by full name.</summary>
/// <param name="Name">Its path, such as <c>sc/game/telemetry/v1/api.proto</c>.</param>
/// <param name="Package">Its package, such as <c>sc.game.telemetry.v1</c>; empty when it has none.</param>
/// <param name="Dependencies">The paths of the files it imports.</param>
public sealed record ProtoFile(
    string Name,
    string Package,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<ProtoMessage> Messages,
    IReadOnlyList<ProtoEnumType> Enums,
    IReadOnlyList<ProtoService> Services);
