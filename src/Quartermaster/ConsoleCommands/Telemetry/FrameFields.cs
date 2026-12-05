using System.Globalization;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.ConsoleCommands.Telemetry;

/// <summary>
/// Every value a message holds, as a dotted path of field names with its type and its value as text, read
/// with the schema (docs/telemetry-recording.md "Watching the Stream"). It is for looking at a frame, not for the
/// game-state layer, which reads only the fields its signals need. A repeated field's items get
/// <c>[i]</c>; a field the schema lacks is <c>#&lt;number&gt;</c>, so that a field a build adds shows.
/// </summary>
internal static class FrameFields
{
    private const int MaxDepth = 32;

    /// <summary>
    /// The paths made so far, so that a path a frame repeats, which is nearly every path of every frame, is looked up
    /// by the span it is built in rather than made again. One a thread, since the reads share it.
    /// </summary>
    [ThreadStatic]
    private static Dictionary<string, string>? t_paths;

    /// <summary>Each depth's count of a field's items, reused from message to message.</summary>
    [ThreadStatic]
    private static Dictionary<int, int>[]? t_counts;

    /// <summary>The values of a message, in the order they are on the wire, each message before its fields.</summary>
    public static List<FieldValue> Read(ProtoSchema schema, string messageFullName, ReadOnlySpan<byte> data)
    {
        var values = new List<FieldValue>();
        var path = new PathBuilder(t_paths ??= new Dictionary<string, string>(StringComparer.Ordinal));
        Walk(schema, schema.Message(messageFullName), data, path, values, 0);
        return values;
    }

    private static void Walk(ProtoSchema schema, ProtoMessage? message, ReadOnlySpan<byte> data, PathBuilder path, List<FieldValue> values, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new InvalidDataException($"Messages nest deeper than {MaxDepth}.");
        }

        var reader = new ProtoReader(data);
        var counts = (t_counts ??= new Dictionary<int, int>[MaxDepth + 1])[depth] ??= [];
        counts.Clear();
        var prefix = path.Length;
        while (reader.TryReadTag(out var number, out var wireType))
        {
            var field = message?.Field(number);
            path.Length = prefix;
            if (prefix > 0)
            {
                path.Append('.');
            }

            if (field?.Name is { } name)
            {
                path.Append(name);
            }
            else
            {
                path.Append('#').Append(number);
            }

            if (field is null || wireType is WireType.StartGroup or WireType.EndGroup)
            {
                var itemPath = Indexed(path, number, field, counts);
                values.Add(new FieldValue(itemPath, $"unknown {wireType}", Unknown(ref reader, wireType), FieldKind.Unknown));
                continue;
            }

            if (field.Type == ProtoFieldType.TypeMessage && wireType == WireType.LengthDelimited)
            {
                var itemPath = Indexed(path, number, field, counts);
                var bytes = reader.ReadBytes();
                values.Add(new FieldValue(itemPath, TypeText(field), "present", FieldKind.Message));
                Walk(schema, field.TypeName is { } typeName ? schema.Message(typeName) : null, bytes, path, values, depth + 1);
            }
            else if (wireType == ExpectedWireType(field.Type))
            {
                var itemPath = Indexed(path, number, field, counts);
                var (text, kind, value) = Scalar(ref reader, field, schema);
                values.Add(new FieldValue(itemPath, TypeText(field), text, kind, value));
            }
            else if (field.Repeated && wireType == WireType.LengthDelimited && ExpectedWireType(field.Type) is WireType.Varint or WireType.Fixed32 or WireType.Fixed64)
            {
                // A packed list: its items, one after another, in one length-delimited field.
                var packed = new ProtoReader(reader.ReadBytes());
                var itemStart = path.Length;
                while (!packed.AtEnd)
                {
                    path.Length = itemStart;
                    var itemPath = Indexed(path, number, field, counts);
                    var (text, kind, value) = Scalar(ref packed, field, schema);
                    values.Add(new FieldValue(itemPath, TypeText(field), text, kind, value));
                }
            }
            else
            {
                var itemPath = Indexed(path, number, field, counts);
                values.Add(new FieldValue(itemPath, $"{TypeText(field)}, on the wire as {wireType}", Unknown(ref reader, wireType), FieldKind.Unknown));
            }
        }

        path.Length = prefix;
    }

    /// <summary>
    /// The path of a repeated field's next item, <c>path[i]</c>, left in <paramref name="path"/> for its fields; a field
    /// the schema lacks gets an index from its second item.
    /// </summary>
    private static string Indexed(PathBuilder path, int number, ProtoField? field, Dictionary<int, int> counts)
    {
        var index = counts.GetValueOrDefault(number);
        counts[number] = index + 1;
        if (field is { Repeated: true } || index > 0)
        {
            path.Append('[').Append(index).Append(']');
        }

        return path.ToPath();
    }

    private static WireType? ExpectedWireType(ProtoFieldType type) => UnrecognisedFields.ExpectedWireType(type);

    /// <summary>
    /// A scalar's text, its kind, and for a number its value, so that a tally needs no parse of the text. A float's
    /// value is its text read back, so that it is the number the text shows, as the tally showed it.
    /// </summary>
    private static (string Text, FieldKind Kind, double? Value) Scalar(ref ProtoReader reader, ProtoField field, ProtoSchema schema)
    {
        var invariant = CultureInfo.InvariantCulture;
        switch (field.Type)
        {
            case ProtoFieldType.TypeDouble:
                var real = reader.ReadDouble();
                return (real.ToString("R", invariant), FieldKind.Number, real);
            case ProtoFieldType.TypeFloat:
                var text = reader.ReadFloat().ToString("R", invariant);
                return (text, FieldKind.Number, double.Parse(text, NumberStyles.Float, invariant));
            case ProtoFieldType.TypeInt64:
                return Number(reader.ReadInt64());
            case ProtoFieldType.TypeUInt64:
                var unsigned = reader.ReadVarint();
                return (unsigned.ToString(invariant), FieldKind.Number, unsigned);
            case ProtoFieldType.TypeInt32:
                return Number(reader.ReadInt32());
            case ProtoFieldType.TypeUInt32:
                return Number(reader.ReadUInt32());
            case ProtoFieldType.TypeSInt32:
                return Number(reader.ReadSInt32());
            case ProtoFieldType.TypeSInt64:
                return Number(reader.ReadSInt64());
            case ProtoFieldType.TypeFixed32:
                return Number(reader.ReadFixed32());
            case ProtoFieldType.TypeFixed64:
                var fixed64 = reader.ReadFixed64();
                return (fixed64.ToString(invariant), FieldKind.Number, fixed64);
            case ProtoFieldType.TypeSFixed32:
                return Number(unchecked((int)reader.ReadFixed32()));
            case ProtoFieldType.TypeSFixed64:
                return Number(unchecked((long)reader.ReadFixed64()));
            case ProtoFieldType.TypeBool:
                return (reader.ReadBool() ? "true" : "false", FieldKind.Bool, null);
            case ProtoFieldType.TypeEnum:
                var (name, kind) = EnumText(reader.ReadInt32(), field, schema);
                return (name, kind, null);
            case ProtoFieldType.TypeString:
                return (reader.ReadString(), FieldKind.Text, null);
            default:
                return (string.Create(invariant, $"{reader.ReadBytes().Length} bytes"), FieldKind.Text, null);
        }
    }

    private static (string Text, FieldKind Kind, double? Value) Number(long value) =>
        (value.ToString(CultureInfo.InvariantCulture), FieldKind.Number, value);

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

    /// <summary>
    /// A path built in one growing buffer, part by part, and made a string only the first time it is seen, through an
    /// alternate lookup of the paths made before.
    /// </summary>
    private sealed class PathBuilder(Dictionary<string, string> paths)
    {
        private readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _paths = paths.GetAlternateLookup<ReadOnlySpan<char>>();
        private char[] _buffer = new char[256];

        public int Length { get; set; }

        public PathBuilder Append(char c)
        {
            Room(1);
            _buffer[Length++] = c;
            return this;
        }

        public PathBuilder Append(string text)
        {
            Room(text.Length);
            text.CopyTo(_buffer.AsSpan(Length));
            Length += text.Length;
            return this;
        }

        public PathBuilder Append(int number)
        {
            Room(11);
            number.TryFormat(_buffer.AsSpan(Length), out var written, provider: CultureInfo.InvariantCulture);
            Length += written;
            return this;
        }

        /// <summary>The path built so far, as the one string it always is.</summary>
        public string ToPath()
        {
            var span = _buffer.AsSpan(0, Length);
            if (!_paths.TryGetValue(span, out var path))
            {
                path = new string(span);
                _paths[span] = path;
            }

            return path;
        }

        private void Room(int more)
        {
            if (Length + more > _buffer.Length)
            {
                Array.Resize(ref _buffer, Math.Max(Length + more, 2 * _buffer.Length));
            }
        }
    }
}

/// <summary>One value of a message.</summary>
/// <param name="Path">Its dotted path of field names, such as <c>vehicle.state.flight.state.gear</c>.</param>
/// <param name="Type">Its type, such as <c>float</c> or <c>enum GearState</c>.</param>
/// <param name="Value">Its value as text: an enum's value name, <c>present</c> for a message.</param>
/// <param name="Number">A number's value, so that it need not be parsed from its text; null for any other value.</param>
internal readonly record struct FieldValue(string Path, string Type, string Value, FieldKind Kind, double? Number = null);
