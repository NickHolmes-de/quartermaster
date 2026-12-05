using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The field numbers the decoders read, built once per schema, so that one walk of a frame finds every field a
/// signal, reading or fact needs, and counts the ones the schema does not recognise (docs/telemetry-stream.md "The Feed").
/// It has a node for each message on a field's path, from the frame's root down, and on each node the leaves read
/// there. Each decoder registers its fields as it is built; the first walk seals the tree. The walk writes into one
/// <see cref="FrameValues"/> the tree reuses, so that a tree is walked by one thread at a time.
/// </summary>
internal sealed class FrameTree
{
    /// <summary>The frame's root, whose children are the parts.</summary>
    public const int Root = 0;

    private const int MaxDepth = 32;

    private readonly ProtoSchema _schema;
    private readonly ProtoMessage? _message;
    private readonly List<Branch> _nodes = [new Branch(-1, Root)];
    private readonly List<ProtoFieldType> _scalarTypes = [];
    private readonly Dictionary<(int Node, int Number, Kind Kind, ProtoFieldType Type), int> _slots = [];
    private int _varints;
    private int _texts;
    private FrameValues? _values;

    public FrameTree(ProtoSchema schema, string messageFullName = TelemetryClient.FrameMessage)
    {
        _schema = schema;
        _message = schema.Message(messageFullName);
    }

    private enum Kind
    {
        Varint,
        Scalar,
        Text,
    }

    /// <summary>
    /// The numbers of every field of <paramref name="path"/> but its last, the path to the message that holds the leaf,
    /// written into <paramref name="into"/>, of at least that many, so that a caller passes a span on its stack.
    /// </summary>
    public static ReadOnlySpan<int> ParentNumbers(IReadOnlyList<ProtoField> path, Span<int> into)
    {
        ArgumentNullException.ThrowIfNull(path);
        var count = path.Count - 1;
        for (var i = 0; i < count; i++)
        {
            into[i] = path[i].Number;
        }

        return into[..count];
    }

    /// <summary>The node of the message at the end of a path of field numbers from the root, made where it is missing.</summary>
    public int Node(ReadOnlySpan<int> numbers)
    {
        var node = Root;
        foreach (var number in numbers)
        {
            node = Child(node, number);
        }

        return node;
    }

    /// <summary>The node of a message field of a node, made where it is missing.</summary>
    public int Child(int node, int number)
    {
        var parent = Open(node);
        if (parent.Children.TryGetValue(number, out var child))
        {
            return child;
        }

        child = _nodes.Count;
        _nodes.Add(new Branch(node, node == Root ? child : parent.Part));
        parent.Children[number] = child;
        return child;
    }

    /// <summary>A varint leaf of a node, as it is on the wire; 0 when it is missing.</summary>
    public int Varint(int node, int number) => Slot(node, number, Kind.Varint, ProtoFieldType.Unknown, ref _varints);

    /// <summary>A number leaf of <paramref name="type"/>; 0 when it is missing or only sent on another wire type.</summary>
    public int Scalar(int node, int number, ProtoFieldType type)
    {
        var count = _scalarTypes.Count;
        var slot = Slot(node, number, Kind.Scalar, type, ref count);
        if (slot == _scalarTypes.Count)
        {
            _scalarTypes.Add(type);
        }

        return slot;
    }

    /// <summary>A string leaf of a node; empty when it is missing.</summary>
    public int Text(int node, int number) => Slot(node, number, Kind.Text, ProtoFieldType.Unknown, ref _texts);

    /// <summary>
    /// A number slot of the parent of <paramref name="items"/>, a repeated message's node: as each item ends, it
    /// takes the item's <paramref name="amount"/> when the item's <paramref name="type"/> is <paramref name="wanted"/>,
    /// so that the last such item stands; 0 while none is. Both are scalar slots of the item.
    /// </summary>
    public int Pick(int items, int type, int wanted, int amount)
    {
        var item = Open(items);
        var slot = _scalarTypes.Count;
        _scalarTypes.Add(ProtoFieldType.TypeDouble);
        item.Picks.Add(new PickRule(type, wanted, amount, slot));
        _nodes[item.Parent].Scalars.Add(slot);
        return slot;
    }

    /// <summary>
    /// Walks a frame once, and gives what it found. The values are overwritten by the next walk, and a text's place is
    /// in this frame. Malformed input throws <see cref="InvalidDataException"/>.
    /// </summary>
    public FrameValues Walk(ReadOnlySpan<byte> frame)
    {
        var values = _values ??= Seal();
        values.Begin();
        values.Unrecognised = Walk(values, _message, frame, 0, Root, 0);
        return values;
    }

    private Branch Open(int node)
    {
        if (_values is not null)
        {
            throw new InvalidOperationException("A field is registered after the tree was first walked.");
        }

        return _nodes[node];
    }

    private int Slot(int node, int number, Kind kind, ProtoFieldType type, ref int count)
    {
        var owner = Open(node);
        if (_slots.TryGetValue((node, number, kind, type), out var slot))
        {
            return slot;
        }

        slot = count++;
        _slots[(node, number, kind, type)] = slot;
        if (!owner.Leaves.TryGetValue(number, out var leaves))
        {
            leaves = [];
            owner.Leaves[number] = leaves;
        }

        leaves.Add(new Leaf(kind, slot));
        (kind switch
        {
            Kind.Varint => owner.Varints,
            Kind.Scalar => owner.Scalars,
            Kind.Text => owner.Texts,

            // Only a value cast from a number no member has reaches here (CS8524); it throws rather than borrow a list.
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of leaf"),
        }).Add(slot);
        return slot;
    }

    /// <summary>Fixes each node's subtree, which entering an occurrence clears, and makes the values the walks reuse.</summary>
    private FrameValues Seal()
    {
        var nodes = new FrameValues.NodeInfo[_nodes.Count];
        for (var i = _nodes.Count - 1; i >= 0; i--)
        {
            var node = _nodes[i];
            List<int> subtree = [i];
            List<int> varints = [.. node.Varints];
            List<int> scalars = [.. node.Scalars];
            List<int> texts = [.. node.Texts];
            foreach (var child in node.Children.Values)
            {
                // A child's number is higher than its parent's, so that it is already sealed.
                subtree.AddRange(nodes[child].Subtree);
                varints.AddRange(nodes[child].Varints);
                scalars.AddRange(nodes[child].Scalars);
                texts.AddRange(nodes[child].Texts);
            }

            nodes[i] = new FrameValues.NodeInfo(node.Part, [.. subtree], [.. varints], [.. scalars], [.. texts]);
        }

        return new FrameValues(nodes, _varints, [.. _scalarTypes], _texts);
    }

    private int Walk(FrameValues values, ProtoMessage? message, ReadOnlySpan<byte> data, int offset, int nodeIndex, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidDataException($"Messages nest deeper than {MaxDepth}.");
        }

        var node = nodeIndex >= 0 ? _nodes[nodeIndex] : null;
        var unrecognised = 0;
        var reader = new ProtoReader(data);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            values.FieldsRead++;
            var field = message?.Field(number);
            if (field is { Type: ProtoFieldType.TypeMessage } && wireType == WireType.LengthDelimited)
            {
                var inner = reader.ReadBytes();
                var start = offset + reader.Position - inner.Length;
                var child = node is not null && node.Children.TryGetValue(number, out var found) ? found : -1;
                if (child >= 0)
                {
                    values.Enter(child);
                }

                unrecognised += Walk(values, field.TypeName is { } typeName ? _schema.Message(typeName) : null, inner, start, child, depth + 1);
                if (child >= 0)
                {
                    foreach (var pick in _nodes[child].Picks)
                    {
                        values.Pick(pick.Type, pick.Wanted, pick.Amount, pick.Slot);
                    }
                }

                continue;
            }

            if (!UnrecognisedFields.IsRecognised(field, wireType))
            {
                unrecognised++;
            }

            if (node is not null && node.Leaves.TryGetValue(number, out var leaves))
            {
                Keep(values, ref reader, wireType, offset, leaves);
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        return unrecognised;
    }

    /// <summary>Reads a leaf's value once, and keeps it in each slot whose kind takes its wire type.</summary>
    private static void Keep(FrameValues values, ref ProtoReader reader, WireType wireType, int offset, List<Leaf> leaves)
    {
        ulong raw = 0;
        var start = 0;
        var length = 0;
        switch (wireType)
        {
            case WireType.Varint:
                raw = reader.ReadVarint();
                break;
            case WireType.Fixed32:
                raw = reader.ReadFixed32();
                break;
            case WireType.Fixed64:
                raw = reader.ReadFixed64();
                break;
            case WireType.LengthDelimited:
                length = reader.ReadBytes().Length;
                start = offset + reader.Position - length;
                break;
            default:
                reader.Skip(wireType);
                return;
        }

        foreach (var leaf in leaves)
        {
            switch (leaf.Kind)
            {
                case Kind.Varint when wireType == WireType.Varint:
                    values.SetVarint(leaf.Slot, raw);
                    break;
                case Kind.Text when wireType == WireType.LengthDelimited:
                    values.SetText(leaf.Slot, start, length);
                    break;
                case Kind.Scalar:
                    values.SetScalar(leaf.Slot, wireType, raw);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>A message on a field's path, with what is read on it, as it is registered.</summary>
    /// <param name="Parent">The node whose message holds it; -1 for the root.</param>
    /// <param name="Part">The part it is in: the root's child it descends from, or itself for a part.</param>
    private sealed record Branch(int Parent, int Part)
    {
        public Dictionary<int, int> Children { get; } = [];

        public Dictionary<int, List<Leaf>> Leaves { get; } = [];

        public List<int> Varints { get; } = [];

        public List<int> Scalars { get; } = [];

        public List<int> Texts { get; } = [];

        public List<PickRule> Picks { get; } = [];
    }

    private readonly record struct Leaf(Kind Kind, int Slot);

    private readonly record struct PickRule(int Type, int Wanted, int Amount, int Slot);
}

/// <summary>
/// What one walk of a frame found (<see cref="FrameTree.Walk"/>): which parts were sent, and the value of each leaf
/// the decoders registered, by its slot. A walk overwrites the last one's.
/// </summary>
internal sealed class FrameValues
{
    private readonly NodeInfo[] _nodes;
    private readonly bool[] _entered;
    private readonly ulong[] _varints;
    private readonly ProtoFieldType[] _scalarTypes;
    private readonly double[] _scalars;
    private readonly (int Start, int Length)[] _texts;

    internal FrameValues(NodeInfo[] nodes, int varints, ProtoFieldType[] scalarTypes, int texts)
    {
        _nodes = nodes;
        _entered = new bool[nodes.Length];
        _varints = new ulong[varints];
        _scalarTypes = scalarTypes;
        _scalars = new double[scalarTypes.Length];
        _texts = new (int, int)[texts];
    }

    /// <summary>How many fields the frame holds that the schema does not recognise, at any depth (GAME-10).</summary>
    public int Unrecognised { get; internal set; }

    /// <summary>How many fields' tags the walk read, at every depth: each field of the frame once.</summary>
    public int FieldsRead { get; internal set; }

    /// <summary>Whether the part a node is in was sent; a node missing inside a part that is sent reads as empty.</summary>
    public bool Sent(int node) => _entered[_nodes[node].Part];

    /// <summary>Whether the message of a node itself was sent, for a field whose own message counts as its part.</summary>
    public bool Entered(int node) => _entered[node];

    /// <summary>A varint leaf, as it is on the wire; 0 when it is missing.</summary>
    public ulong Varint(int slot) => _varints[slot];

    /// <summary>A number leaf, or a pick; 0 when it is missing.</summary>
    public double Scalar(int slot) => _scalars[slot];

    /// <summary>A string leaf's bytes in <paramref name="frame"/>, the frame walked; empty when it is missing.</summary>
    public ReadOnlySpan<byte> Text(int slot, ReadOnlySpan<byte> frame)
    {
        var (start, length) = _texts[slot];
        return frame.Slice(start, length);
    }

    internal void Begin()
    {
        Unrecognised = 0;
        FieldsRead = 0;
        Enter(FrameTree.Root);
    }

    /// <summary>An occurrence of a node starts: everything an earlier one wrote under it is cleared, so that the last stands.</summary>
    internal void Enter(int node)
    {
        var info = _nodes[node];
        foreach (var inner in info.Subtree)
        {
            _entered[inner] = false;
        }

        foreach (var slot in info.Varints)
        {
            _varints[slot] = 0;
        }

        foreach (var slot in info.Scalars)
        {
            _scalars[slot] = 0;
        }

        foreach (var slot in info.Texts)
        {
            _texts[slot] = default;
        }

        _entered[node] = true;
    }

    internal void Pick(int type, int wanted, int amount, int slot)
    {
        if (_scalars[type] == wanted)
        {
            _scalars[slot] = _scalars[amount];
        }
    }

    internal void SetVarint(int slot, ulong value) => _varints[slot] = value;

    internal void SetText(int slot, int start, int length) => _texts[slot] = (start, length);

    /// <summary>Keeps a number of the slot's type, read as the wire gives it; an occurrence on another wire type is skipped.</summary>
    internal void SetScalar(int slot, WireType wireType, ulong raw)
    {
        double? value = (_scalarTypes[slot], wireType) switch
        {
            (ProtoFieldType.TypeFloat, WireType.Fixed32) => BitConverter.Int32BitsToSingle(unchecked((int)raw)),
            (ProtoFieldType.TypeDouble, WireType.Fixed64) => BitConverter.Int64BitsToDouble(unchecked((long)raw)),
            (ProtoFieldType.TypeInt32 or ProtoFieldType.TypeEnum, WireType.Varint) => unchecked((int)raw),
            (ProtoFieldType.TypeInt64, WireType.Varint) => unchecked((long)raw),
            (ProtoFieldType.TypeUInt32 or ProtoFieldType.TypeUInt64 or ProtoFieldType.TypeBool, WireType.Varint) => raw,
            (ProtoFieldType.TypeSInt32, WireType.Varint) => ZigZag32(unchecked((uint)raw)),
            (ProtoFieldType.TypeSInt64, WireType.Varint) => unchecked((long)(raw >> 1) ^ -(long)(raw & 1)),
            _ => null,
        };

        if (value is { } number)
        {
            _scalars[slot] = number;
        }
    }

    private static int ZigZag32(uint value) => unchecked((int)(value >> 1) ^ -(int)(value & 1));

    /// <summary>A node as the walk needs it: its part, and the nodes and slots under it, itself included.</summary>
    internal sealed record NodeInfo(int Part, int[] Subtree, int[] Varints, int[] Scalars, int[] Texts);
}
