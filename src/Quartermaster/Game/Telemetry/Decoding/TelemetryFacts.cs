using System.Globalization;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// What a frame says that the signals and readings do not: the movement state and the crew role under the names
/// the game gives them, the ship's class, whether it is landed, and whether its power is on. The ledger keeps
/// these (docs/ledger.md "The Context"). A value is null when it is not known: the part is not sent, or the
/// field is at its default and so means nothing for an enum or a string. A flag in a part that is sent is
/// <c>false</c> when it is missing, as everywhere in the stream (docs/telemetry.md "What the Stream Holds").
/// </summary>
/// <param name="Seat">The movement state, as the game names it without the enum's prefix: <c>SEATED</c>.</param>
/// <param name="Role">The crew role, the same way: <c>PILOT</c>.</param>
/// <param name="Ship">The ship's class, such as <c>AEGS_Example</c>; never the instance's name (DATA-4).</param>
/// <param name="Landed">The ship's <c>is_landed</c>, while the ship is sent.</param>
/// <param name="Power">The ship's powerplants, while the ship is sent.</param>
/// <param name="Contract">The tracked contract, on a build whose stream has one; null for none.</param>
internal readonly record struct FrameFacts(string? Seat, string? Role, string? Ship, bool? Landed, bool? Power, TrackedContract? Contract = null);

/// <summary>
/// The contract the player tracks, on 5.0 (docs/ledger.md "A Contract"): its title and giver as the game names
/// them, and its objectives done and their total, each null where the stream does not send it.
/// </summary>
internal sealed record TrackedContract(string Title, string? Issuer, int? Done, int? Total);

/// <summary>
/// Reads <see cref="FrameFacts"/> from a frame with the running build's schema. Each field is resolved by name
/// once, so that a field the build lacks is simply not known. It holds no state, so that any thread may decode
/// with it.
/// </summary>
internal sealed class TelemetryFacts
{
    private readonly Resolved? _seat;
    private readonly Resolved? _role;
    private readonly Resolved? _ship;
    private readonly Resolved? _landed;
    private readonly Resolved? _power;
    private readonly ContractFields? _contract;

    public TelemetryFacts(ProtoSchema schema)
    {
        _contract = ResolveContract(schema);
        _seat = Resolve(schema, "actor.state.locomotion", ProtoFieldType.Enum);
        _role = Resolve(schema, "actor.state.crew_role", ProtoFieldType.Enum);
        _ship = Resolve(schema, "vehicle.state.class_name", ProtoFieldType.String);
        _landed = Resolve(schema, "vehicle.state.flight.state.is_landed", ProtoFieldType.Bool);
        _power = Resolve(schema, "vehicle.state.power.powerplants", ProtoFieldType.Bool);
    }

    public FrameFacts Decode(ReadOnlySpan<byte> frame) =>
        new(Name(frame, _seat), Name(frame, _role), Text(frame, _ship), Flag(frame, _landed), Flag(frame, _power), Contract(frame));

    /// <summary>The tracked contract, or null for none, or for a build that does not send one.</summary>
    private TrackedContract? Contract(ReadOnlySpan<byte> frame)
    {
        if (_contract is not { } field
            || !TelemetryReadings.Descend(frame, field.Message, out var contract)
            || Text(contract, field.Title) is not { } title)
        {
            return null;
        }

        return new TrackedContract(title, Text(contract, field.Giver), Count(contract, field.Done), Count(contract, field.Total));
    }

    private static int? Count(ReadOnlySpan<byte> contract, int? number) =>
        number is { } field ? (int)Math.Min(Varint(contract, field), int.MaxValue) : null;

    /// <summary>An enum's value without the prefix its values share, null for a missing field or the first value.</summary>
    private static string? Name(ReadOnlySpan<byte> frame, Resolved? field)
    {
        if (field is null || !TelemetryReadings.Descend(frame, field.Parent, out var parent))
        {
            return null;
        }

        var number = Varint(parent, field.Leaf);
        if (number == 0)
        {
            return null;
        }

        var value = unchecked((int)number);
        return field.Names?.GetValueOrDefault(value) ?? value.ToString(CultureInfo.InvariantCulture);
    }

    private static string? Text(ReadOnlySpan<byte> frame, Resolved? field) =>
        field is not null && TelemetryReadings.Descend(frame, field.Parent, out var parent) ? Text(parent, field.Leaf) : null;

    /// <summary>The string field of a message; null when it is missing or empty. The last occurrence wins.</summary>
    private static string? Text(ReadOnlySpan<byte> message, int leaf)
    {
        string? text = null;
        var reader = new ProtoReader(message);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            if (number == leaf && wireType == WireType.LengthDelimited)
            {
                text = reader.ReadString();
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string? Text(ReadOnlySpan<byte> message, int? leaf) => leaf is { } number ? Text(message, number) : null;

    private static bool? Flag(ReadOnlySpan<byte> frame, Resolved? field) =>
        field is not null && TelemetryReadings.Descend(frame, field.Parent, out var parent) ? Varint(parent, field.Leaf) != 0 : null;

    /// <summary>The varint field of a message, 0 when it is missing; the last occurrence wins.</summary>
    private static ulong Varint(ReadOnlySpan<byte> data, int number)
    {
        ulong value = 0;
        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var tag, out var wireType))
        {
            if (tag == number && wireType == WireType.Varint)
            {
                value = reader.ReadVarint();
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        return value;
    }

    private static Resolved? Resolve(ProtoSchema schema, string path, ProtoFieldType type)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, path) is not { Count: > 1 } fields
            || fields.Any(part => part.Repeated)
            || fields[^1] is not { } leaf
            || leaf.Type != type)
        {
            return null;
        }

        Dictionary<int, string>? names = null;
        if (type == ProtoFieldType.Enum)
        {
            if (leaf.TypeName is not { } typeName || schema.Enum(typeName) is not { } values)
            {
                return null;
            }

            // An enum with allow_alias holds a number more than once: the first name is the one taken.
            var prefix = CommonPrefix(values.Values.Select(value => value.Name).ToList());
            names = [];
            foreach (var value in values.Values)
            {
                names.TryAdd(value.Number, value.Name[prefix.Length..]);
            }
        }

        return new Resolved([.. fields.SkipLast(1).Select(part => part.Number)], leaf.Number, names);
    }

    /// <summary>
    /// The tracked contract's fields, found by the names <c>title</c>, <c>giver</c>, <c>objectives_done</c> and
    /// <c>objectives_total</c> (docs/telemetry.md "What the Stream Holds"). Without a title there is no contract to
    /// record, so a build that names its fields otherwise records none.
    /// </summary>
    private static ContractFields? ResolveContract(ProtoSchema schema)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, "actor.tracked_contract") is not { Count: 2 } path
            || path.Any(part => part.Repeated)
            || path[1] is not { Type: ProtoFieldType.Message, TypeName: { } typeName }
            || schema.Message(typeName) is not { } message
            || message.Field("title") is not { Type: ProtoFieldType.String, Repeated: false } title)
        {
            return null;
        }

        return new ContractFields(
            [path[0].Number, path[1].Number],
            title.Number,
            message.Field("giver") is { Type: ProtoFieldType.String, Repeated: false } giver ? giver.Number : null,
            Number(message, "objectives_done"),
            Number(message, "objectives_total"));
    }

    private static int? Number(ProtoMessage message, string name) =>
        message.Field(name) is { Repeated: false, Type: ProtoFieldType.Int32 or ProtoFieldType.UInt32 or ProtoFieldType.Int64 or ProtoFieldType.UInt64 } field
            ? field.Number
            : null;

    /// <summary>The prefix the names share, up to and including its last underscore.</summary>
    private static string CommonPrefix(List<string> names)
    {
        if (names.Count < 2)
        {
            return "";
        }

        var first = names[0];
        var length = first.Length;
        foreach (var name in names)
        {
            var same = 0;
            while (same < length && same < name.Length && name[same] == first[same])
            {
                same++;
            }

            length = same;
        }

        var cut = first.LastIndexOf('_', Math.Max(length - 1, 0));
        return cut < 0 || length == 0 ? "" : first[..(cut + 1)];
    }

    /// <summary>A field resolved in a schema: the numbers down to the message that holds it, its own number, and an enum's names.</summary>
    private sealed record Resolved(int[] Parent, int Leaf, Dictionary<int, string>? Names);

    /// <summary>The tracked contract's field numbers: the path to its message, then its fields, the last three where the build has them.</summary>
    private sealed record ContractFields(int[] Message, int Title, int? Giver, int? Done, int? Total);
}
