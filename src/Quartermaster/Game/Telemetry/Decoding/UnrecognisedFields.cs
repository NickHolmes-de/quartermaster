using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The fields of a frame the schema does not recognise, counted for each frame (GAME-10), so that a patch that changes
/// the stream shows as a count.
/// </summary>
internal static class UnrecognisedFields
{
    private const int MaxDepth = 32;

    /// <summary>
    /// How many fields of a message the schema does not recognise: a field number its message lacks, or a wire type
    /// other than its type's, at any depth. The decoders skip such a field; this counts it, without reading any value.
    /// </summary>
    public static int Count(ProtoSchema schema, string messageFullName, ReadOnlySpan<byte> data) =>
        Count(schema, schema.Message(messageFullName), data, 0);

    /// <summary>The wire type a field of <paramref name="type"/> is sent as; null for a group or an unknown type.</summary>
    internal static WireType? ExpectedWireType(ProtoFieldType type) => type switch
    {
        ProtoFieldType.Double or ProtoFieldType.Fixed64 or ProtoFieldType.SFixed64 => WireType.Fixed64,
        ProtoFieldType.Float or ProtoFieldType.Fixed32 or ProtoFieldType.SFixed32 => WireType.Fixed32,
        ProtoFieldType.String or ProtoFieldType.Bytes or ProtoFieldType.Message => WireType.LengthDelimited,
        ProtoFieldType.Group or ProtoFieldType.Unknown => null,
        _ => WireType.Varint,
    };

    private static int Count(ProtoSchema schema, ProtoMessage? message, ReadOnlySpan<byte> data, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidDataException($"Messages nest deeper than {MaxDepth}.");
        }

        var count = 0;
        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            var field = message?.Field(number);
            if (field is not null && field.Type == ProtoFieldType.Message && wireType == WireType.LengthDelimited)
            {
                count += Count(schema, field.TypeName is { } typeName ? schema.Message(typeName) : null, reader.ReadBytes(), depth + 1);
                continue;
            }

            var known = field is not null
                && wireType is not (WireType.StartGroup or WireType.EndGroup)
                && (wireType == ExpectedWireType(field.Type)
                    || (field.Repeated && wireType == WireType.LengthDelimited && ExpectedWireType(field.Type) is WireType.Varint or WireType.Fixed32 or WireType.Fixed64));
            if (!known)
            {
                count++;
            }

            reader.Skip(wireType);
        }

        return count;
    }
}
