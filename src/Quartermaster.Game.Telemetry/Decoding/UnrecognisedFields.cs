using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The fields of a frame the schema does not recognise (GAME-10), so that a patch that changes the stream shows as a
/// count. The feed counts them in the frame's one walk (<see cref="FrameTree"/>); this says which field is one.
/// </summary>
public static class UnrecognisedFields
{
    /// <summary>
    /// How many fields of a message the schema does not recognise: a field number its message lacks, or a wire type
    /// other than its type's, at any depth. The decoders skip such a field; this counts it, without reading any value.
    /// </summary>
    internal static int Count(ProtoSchema schema, string messageFullName, ReadOnlySpan<byte> data) =>
        new FrameTree(schema, messageFullName).Walk(data).Unrecognised;

    /// <summary>
    /// Whether a field that is not a message entered is one the schema recognises: a field of its message, on its
    /// type's wire type, or a packed list of numbers. A message is entered only on its own wire type.
    /// </summary>
    internal static bool IsRecognised(ProtoField? field, WireType wireType) =>
        field is not null
            && wireType is not (WireType.StartGroup or WireType.EndGroup)
            && (wireType == ExpectedWireType(field.Type)
                || (field.Repeated && wireType == WireType.LengthDelimited && ExpectedWireType(field.Type) is WireType.Varint or WireType.Fixed32 or WireType.Fixed64));

    /// <summary>The wire type a field of <paramref name="type"/> is sent as; null for a group or an unknown type.</summary>
    public static WireType? ExpectedWireType(ProtoFieldType type) => type switch
    {
        ProtoFieldType.TypeDouble or ProtoFieldType.TypeFixed64 or ProtoFieldType.TypeSFixed64 => WireType.Fixed64,
        ProtoFieldType.TypeFloat or ProtoFieldType.TypeFixed32 or ProtoFieldType.TypeSFixed32 => WireType.Fixed32,
        ProtoFieldType.TypeString or ProtoFieldType.TypeBytes or ProtoFieldType.TypeMessage => WireType.LengthDelimited,
        ProtoFieldType.TypeGroup or ProtoFieldType.Unknown => null,
        _ => WireType.Varint,
    };
}
