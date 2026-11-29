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
        if (!frame.TryDescend(field.Parent, out var parent))
        {
            return null;
        }

        return field.Shape switch
        {
            NumberField number => parent.LastScalar(number.Leaf, number.Type),
            GaugeField gauge => Gauge(parent.LastMessage(gauge.Leaf), gauge),
            CountField count => Count(parent, count),
        };
    }

    /// <summary>A gauge's <c>current</c> over its <c>max</c>; null when the max is not above 0 or either is unknown.</summary>
    private static double? Gauge(ReadOnlySpan<byte> gauge, GaugeField field)
    {
        var max = Known(gauge.LastScalar(field.Max, field.ValueType));
        var current = Known(gauge.LastScalar(field.Current, field.ValueType));
        return max is > 0 && current is { } now ? now / max : null;
    }

    /// <summary>The amount of the last item of the repeated field whose type is the one asked for; 0 for none.</summary>
    private static double Count(ReadOnlySpan<byte> parent, CountField field)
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
            var type = item.LastScalar(field.ItemTypeField, ProtoFieldType.Enum);
            if (type == field.ItemType)
            {
                amount = item.LastScalar(field.Amount, field.AmountType) ?? 0;
            }
        }

        return amount;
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
        Shape? shape = field.Shape switch
        {
            ReadingShape.Number => ResolveNumber(leaf),
            ReadingShape.Gauge => ResolveGauge(schema, leaf),
            ReadingShape.Count => ResolveCount(schema, leaf, field.ItemType),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field.Shape, "A reading's shape the table does not know."),
        };
        return shape is { } resolved ? new Resolved(field.Reading, parent, resolved) : null;
    }

    private static NumberField? ResolveNumber(ProtoField leaf) =>
        IsNumber(leaf.Type) && !leaf.Repeated ? new NumberField(leaf.Number, leaf.Type) : null;

    private static GaugeField? ResolveGauge(ProtoSchema schema, ProtoField leaf)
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

        return new GaugeField(leaf.Number, current.Number, max.Number, current.Type);
    }

    private static CountField? ResolveCount(ProtoSchema schema, ProtoField leaf, string? wanted)
    {
        if (wanted is null
            || !leaf.Repeated
            || leaf.Type != ProtoFieldType.Message
            || leaf.TypeName is not { } name
            || schema.Message(name) is not { } item
            || item.Field("type") is not { Type: ProtoFieldType.Enum, Repeated: false, TypeName: { } enumName } type
            || schema.Enum(enumName) is not { } itemTypes
            || itemTypes.Values.FirstOrDefault(value => value.Name == wanted || value.Name.EndsWith("_" + wanted, StringComparison.Ordinal)) is not { Name: not null } itemType
            || Number(item, "amount") is not { } amount)
        {
            return null;
        }

        return new CountField(leaf.Number, type.Number, itemType.Number, amount.Number, amount.Type);
    }

    /// <summary>A number field of a message by name; null when it is missing, repeated or not a number.</summary>
    private static ProtoField? Number(ProtoMessage message, string name) =>
        message.Field(name) is { Repeated: false } field && IsNumber(field.Type) ? field : null;

    private static bool IsNumber(ProtoFieldType type) =>
        type is ProtoFieldType.Float or ProtoFieldType.Double or ProtoFieldType.Int32 or ProtoFieldType.Int64
            or ProtoFieldType.UInt32 or ProtoFieldType.UInt64 or ProtoFieldType.SInt32 or ProtoFieldType.SInt64;

    /// <summary>A reading's field resolved in a schema, as field numbers.</summary>
    /// <param name="Parent">The numbers of the fields down to the message that holds the leaf.</param>
    /// <param name="Shape">How the leaf is read, with only the field numbers its shape needs.</param>
    private sealed record Resolved(string Reading, int[] Parent, Shape Shape);

    /// <summary>A resolved reading's shape: one of three, so that a fourth is a compile error in <see cref="Read"/>.</summary>
    private union Shape(NumberField, GaugeField, CountField);

    /// <summary>The leaf is the number.</summary>
    private sealed record NumberField(int Leaf, ProtoFieldType Type);

    /// <summary>The leaf is a <c>Gauge</c>, read as its <c>current</c> over its <c>max</c>, both of <paramref name="ValueType"/>.</summary>
    private sealed record GaugeField(int Leaf, int Current, int Max, ProtoFieldType ValueType);

    /// <summary>
    /// The leaf is a repeated message: the number is the <c>amount</c> of the last item whose <c>type</c> field,
    /// <paramref name="ItemTypeField"/>, is <paramref name="ItemType"/>.
    /// </summary>
    private sealed record CountField(int Leaf, int ItemTypeField, int ItemType, int Amount, ProtoFieldType AmountType);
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
