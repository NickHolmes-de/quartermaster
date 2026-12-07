namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>A field of a message.</summary>
/// <param name="Name">Its name in the <c>.proto</c> file, such as <c>landing_gear</c>.</param>
/// <param name="Number">Its field number on the wire.</param>
/// <param name="Repeated">Whether it is a list, maps included.</param>
/// <param name="TypeName">For a message or enum field, the full name of its type, without the leading dot.</param>
public sealed record ProtoField(string Name, int Number, ProtoFieldType Type, bool Repeated, string? TypeName);
