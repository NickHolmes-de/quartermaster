using System.Globalization;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry;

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
internal readonly record struct FrameFacts(string? Seat, string? Role, string? Ship, bool? Landed, bool? Power);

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

    public TelemetryFacts(ProtoSchema schema)
    {
        _seat = Resolve(schema, "actor.state.locomotion", ProtoFieldType.Enum);
        _role = Resolve(schema, "actor.state.crew_role", ProtoFieldType.Enum);
        _ship = Resolve(schema, "vehicle.state.class_name", ProtoFieldType.String);
        _landed = Resolve(schema, "vehicle.state.flight.state.is_landed", ProtoFieldType.Bool);
        _power = Resolve(schema, "vehicle.state.power.powerplants", ProtoFieldType.Bool);
    }

    public FrameFacts Decode(ReadOnlySpan<byte> frame) =>
        new(Name(frame, _seat), Name(frame, _role), Text(frame, _ship), Flag(frame, _landed), Flag(frame, _power));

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

    private static string? Text(ReadOnlySpan<byte> frame, Resolved? field)
    {
        if (field is null || !TelemetryReadings.Descend(frame, field.Parent, out var parent))
        {
            return null;
        }

        string? text = null;
        var reader = new ProtoReader(parent);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            if (number == field.Leaf && wireType == WireType.LengthDelimited)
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

            var prefix = CommonPrefix(values.Values.Select(value => value.Name).ToList());
            names = values.Values.ToDictionary(value => value.Number, value => value.Name[prefix.Length..]);
        }

        return new Resolved([.. fields.SkipLast(1).Select(part => part.Number)], leaf.Number, names);
    }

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
}
