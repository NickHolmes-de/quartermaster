using System.Globalization;
using System.Text;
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
/// them, and its objectives done and their total, each null where the stream does not send it. It is a value, so
/// that a frame's facts cost no allocation.
/// </summary>
internal readonly record struct TrackedContract(string Title, string? Issuer, int? Done, int? Total);

/// <summary>
/// Reads <see cref="FrameFacts"/> from a frame with the running build's schema. Each field is resolved by name
/// once, so that a field the build lacks is simply not known. Its fields are registered in a <see cref="FrameTree"/>,
/// so that one walk of a frame feeds it with the other decoders. It keeps the last strings it made, so that a text
/// whose bytes are the last frame's is not made again; so it is called by one thread at a time, as the tree is.
/// </summary>
internal sealed class TelemetryFacts
{
    private readonly FrameTree _tree;
    private readonly Resolved? _seat;
    private readonly Resolved? _role;
    private readonly Resolved? _ship;
    private readonly Resolved? _landed;
    private readonly Resolved? _power;
    private readonly ContractFields? _contract;

    private readonly LastText _shipText = new();
    private readonly LastText _titleText = new();
    private readonly LastText _giverText = new();

    /// <summary>A decoder with a tree of its own, which walks a frame for it alone.</summary>
    public TelemetryFacts(ProtoSchema schema)
        : this(schema, new FrameTree(schema))
    {
    }

    /// <summary>A decoder whose fields are registered in <paramref name="tree"/>, which is not yet walked.</summary>
    public TelemetryFacts(ProtoSchema schema, FrameTree tree)
    {
        _tree = tree;
        _contract = ResolveContract(schema, tree);
        _seat = Resolve(schema, tree, "actor.state.locomotion", ProtoFieldType.Enum);
        _role = Resolve(schema, tree, "actor.state.crew_role", ProtoFieldType.Enum);
        _ship = Resolve(schema, tree, "vehicle.state.class_name", ProtoFieldType.String);
        _landed = Resolve(schema, tree, "vehicle.state.flight.state.is_landed", ProtoFieldType.Bool);
        _power = Resolve(schema, tree, "vehicle.state.power.powerplants", ProtoFieldType.Bool);
    }

    /// <summary>The facts of a frame walked alone.</summary>
    public FrameFacts Decode(ReadOnlySpan<byte> frame) => Read(_tree.Walk(frame), frame);

    /// <summary>The facts of <paramref name="frame"/>, from the values its walk found.</summary>
    public FrameFacts Read(FrameValues values, ReadOnlySpan<byte> frame) =>
        new(
            Name(values, _seat),
            Name(values, _role),
            Text(values, frame, _ship, _shipText),
            Flag(values, _landed),
            Flag(values, _power),
            Contract(values, frame));

    /// <summary>The tracked contract, or null for none, or for a build that does not send one.</summary>
    private TrackedContract? Contract(FrameValues values, ReadOnlySpan<byte> frame)
    {
        if (_contract is not { } field
            || !values.Sent(field.Node)
            || _titleText.Of(values.Text(field.Title, frame)) is not { } title)
        {
            return null;
        }

        var giver = field.Giver is { } slot ? _giverText.Of(values.Text(slot, frame)) : null;
        return new TrackedContract(title, giver, Count(values, field.Done), Count(values, field.Total));
    }

    private static int? Count(FrameValues values, int? slot) =>
        slot is { } varint ? (int)Math.Min(values.Varint(varint), int.MaxValue) : null;

    /// <summary>An enum's value without the prefix its values share, null for a missing field or the first value.</summary>
    private static string? Name(FrameValues values, Resolved? field)
    {
        if (field is null || !values.Sent(field.Node))
        {
            return null;
        }

        var number = values.Varint(field.Slot);
        if (number == 0)
        {
            return null;
        }

        var value = unchecked((int)number);
        return field.Names?.GetValueOrDefault(value) ?? value.ToString(CultureInfo.InvariantCulture);
    }

    private static string? Text(FrameValues values, ReadOnlySpan<byte> frame, Resolved? field, LastText last) =>
        field is not null && values.Sent(field.Node) ? last.Of(values.Text(field.Slot, frame)) : null;

    private static bool? Flag(FrameValues values, Resolved? field) =>
        field is not null && values.Sent(field.Node) ? values.Varint(field.Slot) != 0 : null;

    private static Resolved? Resolve(ProtoSchema schema, FrameTree tree, string path, ProtoFieldType type)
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

        var node = tree.Node([.. fields.SkipLast(1).Select(part => part.Number)]);
        var slot = type == ProtoFieldType.String ? tree.Text(node, leaf.Number) : tree.Varint(node, leaf.Number);
        return new Resolved(node, slot, names);
    }

    /// <summary>
    /// The tracked contract's fields, found by the names <c>title</c>, <c>giver</c>, <c>objectives_done</c> and
    /// <c>objectives_total</c> (docs/telemetry.md "What the Stream Holds"). Without a title there is no contract to
    /// record, so a build that names its fields otherwise records none.
    /// </summary>
    private static ContractFields? ResolveContract(ProtoSchema schema, FrameTree tree)
    {
        if (schema.FieldPath(TelemetryClient.FrameMessage, "actor.tracked_contract") is not { Count: 2 } path
            || path.Any(part => part.Repeated)
            || path[1] is not { Type: ProtoFieldType.Message, TypeName: { } typeName }
            || schema.Message(typeName) is not { } message
            || message.Field("title") is not { Type: ProtoFieldType.String, Repeated: false } title)
        {
            return null;
        }

        var node = tree.Node([path[0].Number, path[1].Number]);
        return new ContractFields(
            node,
            tree.Text(node, title.Number),
            message.Field("giver") is { Type: ProtoFieldType.String, Repeated: false } giver ? tree.Text(node, giver.Number) : null,
            Number(message, "objectives_done") is { } done ? tree.Varint(node, done) : null,
            Number(message, "objectives_total") is { } total ? tree.Varint(node, total) : null);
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

    /// <summary>A field resolved in a schema: the tree's node of the message that holds it, its slot, and an enum's names.</summary>
    private sealed record Resolved(int Node, int Slot, Dictionary<int, string>? Names);

    /// <summary>The tracked contract's node and slots: its title, then the others where the build has them.</summary>
    private sealed record ContractFields(int Node, int Title, int? Giver, int? Done, int? Total);

    /// <summary>The last string one text field made, and its bytes, so that the same bytes give the same string.</summary>
    private sealed class LastText
    {
        private byte[] _bytes = [];
        private string? _text;

        /// <summary>The text of these UTF-8 bytes; null when there are none, as for a string left at its default.</summary>
        public string? Of(ReadOnlySpan<byte> utf8)
        {
            if (utf8.IsEmpty)
            {
                return null;
            }

            if (_text is null || !utf8.SequenceEqual(_bytes))
            {
                _bytes = utf8.ToArray();
                _text = Encoding.UTF8.GetString(utf8);
            }

            return _text;
        }
    }
}
