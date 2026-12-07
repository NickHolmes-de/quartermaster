using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The readings a frame feeds, read with the running build's schema. Each field
/// is resolved by name once, when the decoder is made, so that a field the build lacks is never read. Its fields
/// are registered in a <see cref="FrameTree"/>, so that one walk of a frame feeds it with the other decoders, and
/// it reads their values from the walk (docs/telemetry-stream.md "The Feed").
/// </summary>
internal sealed class TelemetryReadings
{
    /// <summary>A value at or above this, in either direction, is the game's <c>FLT_MAX</c>: no reading.</summary>
    private const double NoReading = 1e38;

    private readonly FrameTree _tree;
    private readonly List<Resolved> _fields = [];
    private readonly string[] _names;

    /// <summary>A decoder with a tree of its own, which walks a frame for it alone.</summary>
    public TelemetryReadings(ProtoSchema schema)
        : this(schema, new FrameTree(schema))
    {
    }

    /// <summary>A decoder whose fields are registered in <paramref name="tree"/>, which is not yet walked.</summary>
    public TelemetryReadings(ProtoSchema schema, FrameTree tree)
    {
        _tree = tree;
        foreach (var field in Table)
        {
            if (Resolve(schema, tree, field) is { } resolved)
            {
                _fields.Add(resolved);
            }
        }

        _names = [.. _fields.Select(resolved => resolved.Reading)];
    }

    /// <summary>
    /// The table of readings: each reading and the path of its field from
    /// <c>TelemetryStreamResponse</c>, whose first field is the part. The instruments, the heart rate, the outside
    /// temperature and the crime stat are read as they are, the body temperature as its <c>Gauge</c>'s <c>current</c>
    /// alone, the other vitals as a <c>Gauge</c>'s <c>current</c> over its <c>max</c>, and a countermeasure's
    /// <c>amount</c> from the item of its type. <c>hull</c>, <c>shields</c> and <c>crime_stat</c> are in the 5.0
    /// definitions only. The outside temperature at -273 °C or below is no reading, as the game sends -273.15 for none.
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
        new(GameReadings.BodyTemperature, "actor.vitals.body_temperature", ReadingShape.GaugeCurrent),
        new(GameReadings.ExternalTemperature, "actor.environment.external_temperature", NoReadingAtOrBelow: -273, OwnPart: true),
        new(GameReadings.CrimeStat, "actor.crime_stat"),
    ];

    /// <summary>The readings this build's stream feeds, in the order <see cref="Read"/> gives their values.</summary>
    public IReadOnlyList<string> Readings => _names;

    /// <summary>
    /// The value of each reading this build feeds, in a frame walked alone, or null when it is unknown: the part it
    /// is in is not sent, a <c>Gauge</c> has a <c>max</c> of 0, the game gave <c>FLT_MAX</c>, or a value at or below
    /// the reading's floor of no reading. A field missing inside a part that is sent is 0.
    /// </summary>
    public Dictionary<string, double?> Decode(ReadOnlySpan<byte> frame)
    {
        var read = new double?[_names.Length];
        Read(_tree.Walk(frame), read);
        var byName = new Dictionary<string, double?>(_names.Length, StringComparer.Ordinal);
        for (var i = 0; i < _names.Length; i++)
        {
            byName[_names[i]] = read[i];
        }

        return byName;
    }

    /// <summary>Writes each reading's value, as <see cref="Decode"/> gives it, into <paramref name="readings"/>, indexed like <see cref="Readings"/>.</summary>
    public void Read(FrameValues values, Span<double?> readings)
    {
        for (var i = 0; i < _fields.Count; i++)
        {
            var field = _fields[i];
            var value = Known(Read(values, field));
            readings[i] = value <= field.NoReadingAtOrBelow ? null : value;
        }
    }

    private static double? Known(double? value) =>
        value is { } number && double.IsFinite(number) && Math.Abs(number) < NoReading ? number : null;

    private static double? Read(FrameValues values, Resolved field)
    {
        if (!(field.OwnPart ? values.Entered(field.Node) : values.Sent(field.Node)))
        {
            return null;
        }

        return field.Shape switch
        {
            NumberField number => values.Scalar(number.Slot),
            GaugeField gauge => Gauge(values, gauge),
            CountField count => values.Scalar(count.Slot),
        };
    }

    /// <summary>
    /// A gauge's <c>current</c> over its <c>max</c>, or its <c>current</c> alone when it is not a ratio; null when the
    /// max is not above 0 or either is unknown.
    /// </summary>
    private static double? Gauge(FrameValues values, GaugeField field)
    {
        var max = Known(values.Scalar(field.Max));
        var current = Known(values.Scalar(field.Current));
        return max is > 0 && current is { } now ? (field.Ratio ? now / max : now) : null;
    }

    private static Resolved? Resolve(ProtoSchema schema, FrameTree tree, ReadingField field)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, field.Path) is not { Count: > 1 } path
            || path.SkipLast(1).Any(part => part.Repeated))
        {
            return null;
        }

        var leaf = path[^1];
        var parent = FrameTree.ParentNumbers(path, stackalloc int[path.Count - 1]);
        Shape? shape = field.Shape switch
        {
            ReadingShape.Number => ResolveNumber(tree, parent, leaf),
            ReadingShape.Gauge => ResolveGauge(schema, tree, parent, leaf, ratio: true),
            ReadingShape.GaugeCurrent => ResolveGauge(schema, tree, parent, leaf, ratio: false),
            ReadingShape.Count => ResolveCount(schema, tree, parent, leaf, field.ItemType),
            _ => throw new ArgumentOutOfRangeException(nameof(field), field.Shape, "A reading's shape the table does not know."),
        };
        return shape is { } resolved ? new Resolved(field.Reading, tree.Node(parent), resolved, field.NoReadingAtOrBelow, field.OwnPart) : null;
    }

    // Each registers its fields in the tree only once the schema has them all, so that a field the build lacks costs
    // the walk nothing.
    private static NumberField? ResolveNumber(FrameTree tree, ReadOnlySpan<int> parent, ProtoField leaf) =>
        IsNumber(leaf.Type) && !leaf.Repeated ? new NumberField(tree.Scalar(tree.Node(parent), leaf.Number, leaf.Type)) : null;

    private static GaugeField? ResolveGauge(ProtoSchema schema, FrameTree tree, ReadOnlySpan<int> parent, ProtoField leaf, bool ratio)
    {
        if (leaf.Repeated
            || leaf.Type != ProtoFieldType.TypeMessage
            || leaf.TypeName is not { } name
            || schema.Message(name) is not { } gauge
            || Number(gauge, "current") is not { } current
            || Number(gauge, "max") is not { } max
            || current.Type != max.Type)
        {
            return null;
        }

        var node = tree.Child(tree.Node(parent), leaf.Number);
        return new GaugeField(tree.Scalar(node, current.Number, current.Type), tree.Scalar(node, max.Number, max.Type), ratio);
    }

    private static CountField? ResolveCount(ProtoSchema schema, FrameTree tree, ReadOnlySpan<int> parent, ProtoField leaf, string? wanted)
    {
        if (wanted is null
            || !leaf.Repeated
            || leaf.Type != ProtoFieldType.TypeMessage
            || leaf.TypeName is not { } name
            || schema.Message(name) is not { } item
            || item.Field("type") is not { Type: ProtoFieldType.TypeEnum, Repeated: false, TypeName: { } enumName } type
            || schema.Enum(enumName) is not { } itemTypes
            || itemTypes.Values.FirstOrDefault(value => value.Name == wanted || value.Name.EndsWith("_" + wanted, StringComparison.Ordinal)) is not { Name: not null } itemType
            || Number(item, "amount") is not { } amount)
        {
            return null;
        }

        var items = tree.Child(tree.Node(parent), leaf.Number);
        var typeSlot = tree.Scalar(items, type.Number, ProtoFieldType.TypeEnum);
        return new CountField(tree.Pick(items, typeSlot, itemType.Number, tree.Scalar(items, amount.Number, amount.Type)));
    }

    /// <summary>A number field of a message by name; null when it is missing, repeated or not a number.</summary>
    private static ProtoField? Number(ProtoMessage message, string name) =>
        message.Field(name) is { Repeated: false } field && IsNumber(field.Type) ? field : null;

    private static bool IsNumber(ProtoFieldType type) =>
        type is ProtoFieldType.TypeFloat or ProtoFieldType.TypeDouble or ProtoFieldType.TypeInt32 or ProtoFieldType.TypeInt64
            or ProtoFieldType.TypeUInt32 or ProtoFieldType.TypeUInt64 or ProtoFieldType.TypeSInt32 or ProtoFieldType.TypeSInt64;

    /// <summary>A reading's field resolved in a schema, as slots of the tree.</summary>
    /// <param name="Node">The tree's node of the message that holds the leaf, whose part must be sent.</param>
    /// <param name="Shape">How the leaf is read, with only the slots its shape needs.</param>
    /// <param name="NoReadingAtOrBelow">A value at or below which the game sends for no reading; null when it has none.</param>
    /// <param name="OwnPart">Whether <paramref name="Node"/>'s own message must be sent, and not only the part it is in.</param>
    private sealed record Resolved(string Reading, int Node, Shape Shape, double? NoReadingAtOrBelow, bool OwnPart);

    /// <summary>A resolved reading's shape: one of three, so that a fourth is a compile error in <see cref="Read(FrameValues, Resolved)"/>.</summary>
    private union Shape(NumberField, GaugeField, CountField);

    /// <summary>The leaf is the number, in its scalar slot.</summary>
    private sealed record NumberField(int Slot);

    /// <summary>
    /// The leaf is a <c>Gauge</c>, each of its numbers in its scalar slot, read as its <c>current</c> over its
    /// <c>max</c>, or as its <c>current</c> alone when it is not a <paramref name="Ratio"/>.
    /// </summary>
    private sealed record GaugeField(int Current, int Max, bool Ratio);

    /// <summary>
    /// The leaf is a repeated message: the number is the <c>amount</c> of the last item whose <c>type</c> is the one
    /// asked for, which the tree picks into its slot as each item ends.
    /// </summary>
    private sealed record CountField(int Slot);
}

/// <summary>How a reading's field is read.</summary>
internal enum ReadingShape
{
    /// <summary>The field is the number.</summary>
    Number,

    /// <summary>The field is a <c>Gauge</c>: the number is its <c>current</c> over its <c>max</c>.</summary>
    Gauge,

    /// <summary>
    /// The field is a <c>Gauge</c> whose <c>current</c> is the number, as for a temperature, where a share of the
    /// <c>max</c> means nothing. It is unknown while the <c>max</c> is not above 0, as another <c>Gauge</c> is.
    /// </summary>
    GaugeCurrent,

    /// <summary>The field is a repeated message whose items have a type and an amount: the number is the amount of the item of one type.</summary>
    Count,
}

/// <summary>One reading's field in the stream.</summary>
/// <param name="Path">The dotted path of field names from <c>TelemetryStreamResponse</c>; its first field is the part.</param>
/// <param name="ItemType">For a count, the end of the name of the item type's enum value: <c>DECOY</c>.</param>
/// <param name="NoReadingAtOrBelow">A value at or below which the game sends for no reading, read as unknown: -273 for a temperature.</param>
/// <param name="OwnPart">Whether the message that holds the field counts as its part, so that the reading is unknown
/// while that message is not sent, as for <c>actor.environment</c>, and not only while the top part is not.</param>
internal sealed record ReadingField(
    string Reading,
    string Path,
    ReadingShape Shape = ReadingShape.Number,
    string? ItemType = null,
    double? NoReadingAtOrBelow = null,
    bool OwnPart = false);
