using System.Globalization;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.ConsoleCommands.Telemetry;

/// <summary>
/// Every value a message holds, as a dotted path of field names with its type and its value as text, read
/// with the schema (docs/telemetry.md "Watching the Stream"). It is for looking at a frame, not for the
/// game-state layer, which reads only the fields its signals need. A repeated field's items get
/// <c>[i]</c>; a field the schema lacks is <c>#&lt;number&gt;</c>, so that a field a build adds shows.
/// </summary>
internal static class FrameFields
{
    private const int MaxDepth = 32;

    /// <summary>The values of a message, in the order they are on the wire, each message before its fields.</summary>
    public static List<FieldValue> Read(ProtoSchema schema, string messageFullName, ReadOnlySpan<byte> data)
    {
        var values = new List<FieldValue>();
        Walk(schema, schema.Message(messageFullName), data, "", values, 0);
        return values;
    }

    private static void Walk(ProtoSchema schema, ProtoMessage? message, ReadOnlySpan<byte> data, string prefix, List<FieldValue> values, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidDataException($"Messages nest deeper than {MaxDepth}.");
        }

        var reader = new ProtoReader(data);
        var counts = new Dictionary<int, int>();
        while (reader.TryReadTag(out var number, out var wireType))
        {
            var field = message?.Field(number);
            var path = prefix.Length == 0 ? "" : prefix + ".";
            path += field?.Name ?? string.Create(CultureInfo.InvariantCulture, $"#{number}");

            if (field is null || wireType is WireType.StartGroup or WireType.EndGroup)
            {
                values.Add(new FieldValue(Indexed(path, number, field, counts), $"unknown {wireType}", Unknown(ref reader, wireType), FieldKind.Unknown));
                continue;
            }

            if (field.Type == ProtoFieldType.TypeMessage && wireType == WireType.LengthDelimited)
            {
                var itemPath = Indexed(path, number, field, counts);
                var bytes = reader.ReadBytes();
                values.Add(new FieldValue(itemPath, TypeText(field), "present", FieldKind.Message));
                Walk(schema, field.TypeName is { } typeName ? schema.Message(typeName) : null, bytes, itemPath, values, depth + 1);
            }
            else if (wireType == ExpectedWireType(field.Type))
            {
                var (text, kind) = Scalar(ref reader, field, schema);
                values.Add(new FieldValue(Indexed(path, number, field, counts), TypeText(field), text, kind));
            }
            else if (field.Repeated && wireType == WireType.LengthDelimited && ExpectedWireType(field.Type) is WireType.Varint or WireType.Fixed32 or WireType.Fixed64)
            {
                // A packed list: its items, one after another, in one length-delimited field.
                var packed = new ProtoReader(reader.ReadBytes());
                while (!packed.AtEnd)
                {
                    var (text, kind) = Scalar(ref packed, field, schema);
                    values.Add(new FieldValue(Indexed(path, number, field, counts), TypeText(field), text, kind));
                }
            }
            else
            {
                values.Add(new FieldValue(Indexed(path, number, field, counts), $"{TypeText(field)}, on the wire as {wireType}", Unknown(ref reader, wireType), FieldKind.Unknown));
            }
        }
    }

    /// <summary>The path of a repeated field's next item, <c>path[i]</c>; a field the schema lacks gets an index from its second item.</summary>
    private static string Indexed(string path, int number, ProtoField? field, Dictionary<int, int> counts)
    {
        var index = counts.GetValueOrDefault(number);
        counts[number] = index + 1;
        return field is { Repeated: true } || index > 0 ? string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]") : path;
    }

    private static WireType? ExpectedWireType(ProtoFieldType type) => UnrecognisedFields.ExpectedWireType(type);

    private static (string Text, FieldKind Kind) Scalar(ref ProtoReader reader, ProtoField field, ProtoSchema schema)
    {
        var invariant = CultureInfo.InvariantCulture;
        return field.Type switch
        {
            ProtoFieldType.TypeDouble => (reader.ReadDouble().ToString("R", invariant), FieldKind.Number),
            ProtoFieldType.TypeFloat => (reader.ReadFloat().ToString("R", invariant), FieldKind.Number),
            ProtoFieldType.TypeInt64 => (reader.ReadInt64().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeUInt64 => (reader.ReadVarint().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeInt32 => (reader.ReadInt32().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeUInt32 => (reader.ReadUInt32().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeSInt32 => (reader.ReadSInt32().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeSInt64 => (reader.ReadSInt64().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeFixed32 => (reader.ReadFixed32().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeFixed64 => (reader.ReadFixed64().ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeSFixed32 => (unchecked((int)reader.ReadFixed32()).ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeSFixed64 => (unchecked((long)reader.ReadFixed64()).ToString(invariant), FieldKind.Number),
            ProtoFieldType.TypeBool => (reader.ReadBool() ? "true" : "false", FieldKind.Bool),
            ProtoFieldType.TypeEnum => EnumText(reader.ReadInt32(), field, schema),
            ProtoFieldType.TypeString => (reader.ReadString(), FieldKind.Text),
            _ => (string.Create(invariant, $"{reader.ReadBytes().Length} bytes"), FieldKind.Text),
        };
    }

    private static (string Text, FieldKind Kind) EnumText(int number, ProtoField field, ProtoSchema schema) =>
        (field.TypeName is { } typeName && schema.Enum(typeName)?.Name(number) is { } name ? name : number.ToString(CultureInfo.InvariantCulture), FieldKind.Enum);

    private static string Unknown(ref ProtoReader reader, WireType wireType)
    {
        switch (wireType)
        {
            case WireType.Varint:
                return reader.ReadVarint().ToString(CultureInfo.InvariantCulture);
            case WireType.Fixed32:
                return reader.ReadFixed32().ToString(CultureInfo.InvariantCulture);
            case WireType.Fixed64:
                return reader.ReadFixed64().ToString(CultureInfo.InvariantCulture);
            case WireType.LengthDelimited:
                return string.Create(CultureInfo.InvariantCulture, $"{reader.ReadBytes().Length} bytes");
            default:
                reader.Skip(wireType);
                return "group";
        }
    }

    private static string TypeText(ProtoField field) =>
        field.Type is ProtoFieldType.TypeEnum or ProtoFieldType.TypeMessage ? $"{ProtoFieldTypes.Keyword(field.Type)} {ShortName(field.TypeName)}" : ProtoFieldTypes.Keyword(field.Type);

    private static string ShortName(string? typeName) =>
        typeName is null ? "?" : typeName[(typeName.LastIndexOf('.') + 1)..];
}

/// <summary>One value of a message.</summary>
/// <param name="Path">Its dotted path of field names, such as <c>vehicle.state.flight.state.gear</c>.</param>
/// <param name="Type">Its type, such as <c>float</c> or <c>enum GearState</c>.</param>
/// <param name="Value">Its value as text: an enum's value name, <c>present</c> for a message.</param>
internal readonly record struct FieldValue(string Path, string Type, string Value, FieldKind Kind);
