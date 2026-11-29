namespace Quartermaster.Game.Telemetry;

/// <summary>What a value of a frame is, for how it is summed up and whether a capture keeps it.</summary>
internal enum FieldKind
{
    Message,
    Enum,
    Bool,
    Number,
    Text,
    Unknown,
}
