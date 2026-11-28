using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The readings a frame feeds, read with the running build's schema. Each field
/// is resolved by name once, when the decoder is made, so that a field the build lacks is never read. It holds
/// no state, so that any thread may decode with it.
/// </summary>
internal sealed class TelemetryReadings
{
    /// <summary>A value at or above this, in either direction, is the game's <c>FLT_MAX</c>: no reading.</summary>
    private const double NoReading = 1e38;

    private readonly List<Resolved> _fields = [];

    public TelemetryReadings(ProtoSchema schema)
    {
        foreach (var field in Table)
        {
            if (Resolve(schema, field) is { } resolved)
            {
                _fields.Add(resolved);
            }
        }
    }

    /// <summary>
    /// The table of readings: each reading and the path of its field from
    /// <c>TelemetryStreamResponse</c>, whose first field is the part. The instruments and the heart rate are read
    /// as they are, the other vitals as a <c>Gauge</c>'s <c>current</c> over its <c>max</c>, and a
    /// countermeasure's <c>amount</c> from the item of its type. <c>hull</c> and <c>shields</c> are in the 5.0 definitions only.
    /// </summary>
    public static IReadOnlyList<ReadingField> Table { get; } =
    [
        new(GameReadings.HydrogenFuel, "vehicle.state.flight.instruments.hydrogen_fuel"),
        new(GameReadings.QuantumFuel, "vehicle.state.flight.instruments.quantum_fuel"),
        new(GameReadings.Balance, "actor.state.uec_balance"),
        new(GameReadings.BoostReserves, "vehicle.state.flight.instruments.boost.reserves"),
        new(GameReadings.Speed, "vehicle.state.flight.instruments.speed"),
        new(GameReadings.RadarAltitude, "vehicle.state.flight.instruments.radar_altitude"),
        new(GameReadings.Health, "actor.vitals.health", ReadingShape.Gauge),
        new(GameReadings.Oxygen, "actor.vitals.oxygen", ReadingShape.Gauge),
        new(GameReadings.Hunger, "actor.vitals.hunger", ReadingShape.Gauge),
        new(GameReadings.Thirst, "actor.vitals.thirst", ReadingShape.Gauge),
        new(GameReadings.HeartRate, "actor.vitals.heart_rate"),
        new(GameReadings.Decoys, "weapons.countermeasures", ReadingShape.Count, "DECOY"),
        new(GameReadings.Noise, "weapons.countermeasures", ReadingShape.Count, "NOISE"),
        new(GameReadings.Hull, "vehicle.state.health"),
        new(GameReadings.Shields, "vehicle.state.shields.level"),
    ];

    /// <summary>The readings this build's stream feeds.</summary>
    public IEnumerable<string> Readings => _fields.Select(resolved => resolved.Reading);

    /// <summary>
    /// The value of each reading this build feeds, or null when it is unknown: the part it is in is not sent, a
    /// <c>Gauge</c> has a <c>max</c> of 0, or the game gave <c>FLT_MAX</c>. A field missing inside a part that is
    /// sent is 0.
    /// </summary>
    public Dictionary<string, double?> Decode(ReadOnlySpan<byte> frame)
    {
        var values = new Dictionary<string, double?>(_fields.Count, StringComparer.Ordinal);
        foreach (var field in _fields)
        {
            values[field.Reading] = Known(Read(frame, field));
        }

        return values;
    }

    private static double? Known(double? value) =>
        value is { } number && double.IsFinite(number) && Math.Abs(number) < NoReading ? number : null;

    private static double? Read(ReadOnlySpan<byte> frame, Resolved field)
    {
        if (!Descend(frame, field.Parent, out var parent))
        {
            return null;
        }

        switch (field.Shape)
        {
            case ReadingShape.Number:
                return Scalar(parent, field.Leaf, field.LeafType);
            case ReadingShape.Gauge:
                {
                    var gauge = Last(parent, field.Leaf);
                    var max = Known(Scalar(gauge, field.Max, field.ValueType));
                    var current = Known(Scalar(gauge, field.Current, field.ValueType));
                    return max is > 0 && current is { } now ? now / max : null;
                }

            default:
                return Count(parent, field);
        }
    }

    /// <summary>The amount of the last item of the repeated field whose type is the one asked for; 0 for none.</summary>
    private static double Count(ReadOnlySpan<byte> parent, Resolved field)
    {
        double amount = 0;
        var reader = new ProtoReader(parent);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            if (number != field.Leaf || wireType != WireType.LengthDelimited)
            {
                reader.Skip(wireType);
                continue;
            }

            var item = reader.ReadBytes();
            var type = Scalar(item, field.ItemTypeField, ProtoFieldType.Enum);
            if (type == field.ItemType)
            {
                amount = Scalar(item, field.Amount, field.ValueType) ?? 0;
            }
        }

        return amount;
    }

    /// <summary>
    /// The message inside the frame at the path of field numbers, which is empty when a field after the part is
    /// missing; false when the first field, the part, is missing.
    /// </summary>
    internal static bool Descend(ReadOnlySpan<byte> data, int[] numbers, out ReadOnlySpan<byte> inner)
    {
        for (var depth = 0; depth < numbers.Length; depth++)
        {
            var found = Last(data, numbers[depth], out var next);
            if (!found)
            {
                inner = default;
                return depth > 0;
            }

            data = next;
        }

        inner = data;
        return true;
    }

    private static ReadOnlySpan<byte> Last(ReadOnlySpan<byte> data, int number) =>
        Last(data, number, out var inner) ? inner : default;

    /// <summary>The last occurrence of a message field, since a protobuf reader takes the last.</summary>
    internal static bool Last(ReadOnlySpan<byte> data, int number, out ReadOnlySpan<byte> inner)
    {
        var found = false;
        inner = default;
        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var tag, out var wireType))
        {
            if (tag == number && wireType == WireType.LengthDelimited)
            {
                inner = reader.ReadBytes();
                found = true;
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        return found;
    }

    /// <summary>The number in a field of a message, 0 when the field is missing; the last occurrence wins.</summary>
    private static double? Scalar(ReadOnlySpan<byte> data, int number, ProtoFieldType type)
    {
        double? value = 0;
        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var tag, out var wireType))
        {
            if (tag != number)
            {
                reader.Skip(wireType);
                continue;
            }

            switch (type, wireType)
            {
                case (ProtoFieldType.Float, WireType.Fixed32):
                    value = reader.ReadFloat();
                    break;
                case (ProtoFieldType.Double, WireType.Fixed64):
                    value = reader.ReadDouble();
                    break;
                case (ProtoFieldType.Int32 or ProtoFieldType.Enum, WireType.Varint):
                    value = reader.ReadInt32();
                    break;
                case (ProtoFieldType.Int64, WireType.Varint):
                    value = reader.ReadInt64();
                    break;
                case (ProtoFieldType.UInt32 or ProtoFieldType.UInt64 or ProtoFieldType.Bool, WireType.Varint):
                    value = reader.ReadVarint();
                    break;
                case (ProtoFieldType.SInt32, WireType.Varint):
                    value = reader.ReadSInt32();
                    break;
                case (ProtoFieldType.SInt64, WireType.Varint):
                    value = reader.ReadSInt64();
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        return value;
    }

    private static Resolved? Resolve(ProtoSchema schema, ReadingField field)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, field.Path) is not { Count: > 1 } path
            || path.SkipLast(1).Any(part => part.Repeated))
        {
            return null;
        }

        var leaf = path[^1];
        int[] parent = [.. path.SkipLast(1).Select(part => part.Number)];
        switch (field.Shape)
        {
            case ReadingShape.Number:
                return IsNumber(leaf.Type) && !leaf.Repeated
                    ? new Resolved(field.Reading, field.Shape, parent, leaf.Number, leaf.Type)
                    : null;
            case ReadingShape.Gauge:
                {
                    if (leaf.Repeated
                        || leaf.Type != ProtoFieldType.Message
                        || leaf.TypeName is not { } name
                        || schema.Message(name) is not { } gauge
                        || Number(gauge, "current") is not { } current
                        || Number(gauge, "max") is not { } max
                        || current.Type != max.Type)
                    {
                        return null;
                    }

                    return new Resolved(field.Reading, field.Shape, parent, leaf.Number, leaf.Type, current.Number, max.Number, current.Type);
                }

            default:
                {
                    if (!leaf.Repeated
                        || leaf.Type != ProtoFieldType.Message
                        || leaf.TypeName is not { } name
                        || schema.Message(name) is not { } item
                        || item.Field("type") is not { Type: ProtoFieldType.Enum, Repeated: false, TypeName: { } enumName } type
                        || schema.Enum(enumName) is not { } itemTypes
                        || itemTypes.Values.FirstOrDefault(value => value.Name == field.ItemType || value.Name.EndsWith("_" + field.ItemType, StringComparison.Ordinal)) is not { Name: not null } itemType
                        || Number(item, "amount") is not { } amount)
                    {
                        return null;
                    }

                    return new Resolved(
                        field.Reading,
                        field.Shape,
                        parent,
                        leaf.Number,
                        leaf.Type,
                        Max: amount.Number,
                        ValueType: amount.Type,
                        ItemTypeField: type.Number,
                        ItemType: itemType.Number);
                }
        }
    }

    /// <summary>A number field of a message by name; null when it is missing, repeated or not a number.</summary>
    private static ProtoField? Number(ProtoMessage message, string name) =>
        message.Field(name) is { Repeated: false } field && IsNumber(field.Type) ? field : null;

    private static bool IsNumber(ProtoFieldType type) =>
        type is ProtoFieldType.Float or ProtoFieldType.Double or ProtoFieldType.Int32 or ProtoFieldType.Int64
            or ProtoFieldType.UInt32 or ProtoFieldType.UInt64 or ProtoFieldType.SInt32 or ProtoFieldType.SInt64;

    /// <summary>A reading's field resolved in a schema, as field numbers.</summary>
    /// <param name="Parent">The numbers of the fields down to the message that holds the leaf.</param>
    /// <param name="Leaf">The leaf's number: the value, the <c>Gauge</c>, or the repeated field.</param>
    /// <param name="Current">For a gauge, its <c>current</c> field's number.</param>
    /// <param name="Max">For a gauge, its <c>max</c>; for a count, its <c>amount</c>.</param>
    /// <param name="ValueType">The type of the gauge's fields or of the amount.</param>
    private sealed record Resolved(
        string Reading,
        ReadingShape Shape,
        int[] Parent,
        int Leaf,
        ProtoFieldType LeafType,
        int Current = 0,
        int Max = 0,
        ProtoFieldType ValueType = ProtoFieldType.Unknown,
        int ItemTypeField = 0,
        int ItemType = 0)
    {
        public int Amount => Max;
    }
}

/// <summary>How a reading's field is read.</summary>
internal enum ReadingShape
{
    /// <summary>The field is the number.</summary>
    Number,

    /// <summary>The field is a <c>Gauge</c>: the number is its <c>current</c> over its <c>max</c>.</summary>
    Gauge,

    /// <summary>The field is a repeated message whose items have a type and an amount: the number is the amount of the item of one type.</summary>
    Count,
}

/// <summary>One reading's field in the stream.</summary>
/// <param name="Path">The dotted path of field names from <c>TelemetryStreamResponse</c>; its first field is the part.</param>
/// <param name="ItemType">For a count, the end of the name of the item type's enum value: <c>DECOY</c>.</param>
internal sealed record ReadingField(string Reading, string Path, ReadingShape Shape = ReadingShape.Number, string? ItemType = null);
