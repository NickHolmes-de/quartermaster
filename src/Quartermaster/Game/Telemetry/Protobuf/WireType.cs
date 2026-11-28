namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// The protobuf wire types, the low three bits of a field's tag.
/// </summary>
internal enum WireType
{
    /// <summary>A varint: integers, booleans and enums.</summary>
    Varint = 0,

    /// <summary>Eight bytes, little-endian: <c>double</c>, <c>fixed64</c>, <c>sfixed64</c>.</summary>
    Fixed64 = 1,

    /// <summary>A varint length, then that many bytes: strings, bytes, messages and packed repeated fields.</summary>
    LengthDelimited = 2,

    /// <summary>The start of a group, a deprecated form of a nested message, which is only skipped.</summary>
    StartGroup = 3,

    /// <summary>The end of a group.</summary>
    EndGroup = 4,

    /// <summary>Four bytes, little-endian: <c>float</c>, <c>fixed32</c>, <c>sfixed32</c>.</summary>
    Fixed32 = 5,
}
