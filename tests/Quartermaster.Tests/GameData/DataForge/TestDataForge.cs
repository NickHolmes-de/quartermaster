using System.Buffers.Binary;
using System.Text;

namespace Quartermaster.Tests.GameData.DataForge;

/// <summary>
/// Writes a small DataForge database in the game's version 8 format (docs/locations.md "The DataForge Database"),
/// from made-up structs, instances and records, with no bytes from the game (DEV-7).
/// </summary>
internal sealed class TestDataForge
{
    public const int BooleanType = 0x01;
    public const int Int32Type = 0x04;
    public const int Int64Type = 0x05;
    public const int UInt32Type = 0x08;
    public const int StringType = 0x0A;
    public const int SingleType = 0x0B;
    public const int DoubleType = 0x0C;
    public const int LocaleType = 0x0D;
    public const int GuidType = 0x0E;
    public const int EnumChoiceType = 0x0F;
    public const int ClassType = 0x10;
    public const int StrongPointerType = 0x110;
    public const int WeakPointerType = 0x210;
    public const int ReferenceType = 0x310;

    // The value arrays, in the order the file holds them.
    private static readonly int[] ValueOrder = [0x02, 0x03, Int32Type, Int64Type, 0x06, 0x07, UInt32Type, 0x09, BooleanType, SingleType, DoubleType, GuidType, StringType, LocaleType, EnumChoiceType, StrongPointerType, WeakPointerType, ReferenceType];

    // The header's counts of the value arrays, in its order.
    private static readonly int[] HeaderOrder = [BooleanType, 0x02, 0x03, Int32Type, Int64Type, 0x06, 0x07, UInt32Type, 0x09, SingleType, DoubleType, GuidType, StringType, LocaleType, EnumChoiceType, StrongPointerType, WeakPointerType, ReferenceType];

    private readonly List<(string Name, int Parent, List<Field> Fields)> _structs = [];
    private readonly List<List<object?[]>> _instances = [];
    private readonly List<(string Name, string FileName, int Struct, Guid Id, int Instance)> _records = [];

    /// <summary>
    /// A field of a struct: its name, its data type, whether it is an array, and the struct it names for a class or pointer.
    /// </summary>
    public sealed record Field(string Name, int Type, bool IsArray = false, int Struct = 0);

    /// <summary>
    /// A reference's value: the record it names, or <see cref="Guid.Empty"/> for none.
    /// </summary>
    public sealed record Ref(Guid Id);

    /// <summary>
    /// A pointer's value: a struct and an instance index, or a struct of -1 for none.
    /// </summary>
    public sealed record Ptr(int Struct, int Index);

    /// <summary>
    /// An array of classes' value: a run of the class's instances.
    /// </summary>
    public sealed record Run(int First, int Count);

    /// <summary>
    /// Changes the version the header gives.
    /// </summary>
    public int Version { get; init; } = 8;

    /// <summary>
    /// Bytes added after the data section, which the reader must refuse.
    /// </summary>
    public int TrailingBytes { get; init; }

    public int Struct(string name, int parent = -1, params Field[] fields)
    {
        _structs.Add((name, parent, [.. fields]));
        _instances.Add([]);
        return _structs.Count - 1;
    }

    /// <summary>
    /// Adds an instance of <paramref name="structIndex"/>, with a value for each of its fields, its parents' first,
    /// and gives its index among the struct's instances.
    /// </summary>
    public int Instance(int structIndex, params object?[] values)
    {
        _instances[structIndex].Add(values);
        return _instances[structIndex].Count - 1;
    }

    public Guid Record(string name, int structIndex, int instance, Guid? id = null)
    {
        var guid = id ?? Guid.NewGuid();
        _records.Add((name, $"libs/foundry/records/{name.ToLowerInvariant()}.xml", structIndex, guid, instance));
        return guid;
    }

    public byte[] Write()
    {
        var first = new StringTable();
        var second = new StringTable();
        var values = ValueOrder.ToDictionary(type => type, _ => new MemoryStream());
        var counts = ValueOrder.ToDictionary(type => type, _ => 0);

        // The properties, each struct's own in a run.
        var properties = new List<(Field Field, int Struct)>();
        var firstField = new int[_structs.Count];
        for (var s = 0; s < _structs.Count; s++)
        {
            firstField[s] = properties.Count;
            properties.AddRange(_structs[s].Fields.Select(field => (field, s)));
        }

        // The data section, each struct's instances in turn.
        using var data = new MemoryStream();
        for (var s = 0; s < _structs.Count; s++)
        {
            foreach (var instance in _instances[s])
            {
                var fields = AllFields(s);
                if (fields.Count != instance.Length)
                {
                    throw new ArgumentException($"{_structs[s].Name} has {fields.Count} fields, given {instance.Length} values");
                }

                for (var f = 0; f < fields.Count; f++)
                {
                    WriteInline(data, fields[f], instance[f], first, values, counts);
                }
            }
        }

        using var file = new MemoryStream();
        Int(file, 0);
        Int(file, Version);
        Int(file, 0);
        Int(file, 0);
        Int(file, _structs.Count);
        Int(file, properties.Count);
        Int(file, 0);
        Int(file, _structs.Count);
        Int(file, _records.Count);
        foreach (var type in HeaderOrder)
        {
            Int(file, counts[type]);
        }

        Int(file, 0);

        // The string tables' lengths are only known once every name is in them, so they are written last into the header.
        var lengthsAt = file.Position;
        Int(file, 0);
        Int(file, 0);

        for (var s = 0; s < _structs.Count; s++)
        {
            Int(file, second.Add(_structs[s].Name));
            Int(file, _structs[s].Parent);
            Short(file, _structs[s].Fields.Count);
            Short(file, firstField[s]);
            Int(file, Size(s));
        }

        foreach (var (field, _) in properties)
        {
            Int(file, second.Add(field.Name));
            Short(file, field.Struct);
            Short(file, field.Type);
            Short(file, field.IsArray ? 1 : 0);
            Short(file, 0);
        }

        for (var s = 0; s < _structs.Count; s++)
        {
            Int(file, _instances[s].Count);
            Int(file, s);
        }

        foreach (var (name, fileName, structIndex, id, instance) in _records)
        {
            Int(file, second.Add(name));
            Int(file, first.Add(fileName));
            Int(file, 0);
            Int(file, structIndex);
            WriteGuid(file, id);
            Short(file, instance);
            Short(file, 0);
        }

        foreach (var type in ValueOrder)
        {
            values[type].WriteTo(file);
        }

        var firstBytes = first.ToArray();
        var secondBytes = second.ToArray();
        file.Write(firstBytes);
        file.Write(secondBytes);
        data.WriteTo(file);
        file.Write(new byte[TrailingBytes]);

        var bytes = file.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((int)lengthsAt), firstBytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((int)lengthsAt + 4), secondBytes.Length);
        return bytes;
    }

    /// <summary>
    /// A GUID as DataForge stores it: an <c>int16</c> c, an <c>int16</c> b, an <c>int32</c> a, then the last eight bytes reversed.
    /// </summary>
    public static void WriteGuid(Stream stream, Guid id)
    {
        var standard = id.ToByteArray();
        var bytes = new byte[16];
        standard.AsSpan(6, 2).CopyTo(bytes);
        standard.AsSpan(4, 2).CopyTo(bytes.AsSpan(2));
        standard.AsSpan(0, 4).CopyTo(bytes.AsSpan(4));
        for (var i = 0; i < 8; i++)
        {
            bytes[8 + i] = standard[15 - i];
        }

        stream.Write(bytes);
    }

    private static void Int(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    private static void Short(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        stream.Write(bytes);
    }

    private static void WriteScalar(Stream stream, int type, object? value, StringTable strings)
    {
        switch (type)
        {
            case BooleanType:
                stream.WriteByte((bool)value! ? (byte)1 : (byte)0);
                break;
            case Int32Type:
                Int(stream, (int)value!);
                break;
            case UInt32Type:
                Int(stream, unchecked((int)(uint)value!));
                break;
            case SingleType:
                Int(stream, BitConverter.SingleToInt32Bits((float)value!));
                break;
            case Int64Type:
                stream.Write(BitConverter.GetBytes((long)value!));
                break;
            case DoubleType:
                stream.Write(BitConverter.GetBytes((double)value!));
                break;
            case GuidType:
                WriteGuid(stream, (Guid)value!);
                break;
            case StringType or LocaleType or EnumChoiceType:
                Int(stream, strings.Add((string)value!));
                break;
            case StrongPointerType or WeakPointerType:
                var pointer = (Ptr)value!;
                Int(stream, pointer.Struct);
                Int(stream, pointer.Index);
                break;
            case ReferenceType:
                Int(stream, 0);
                WriteGuid(stream, ((Ref)value!).Id);
                break;
            default:
                throw new ArgumentException($"The test writer has no scalar of type 0x{type:x}");
        }
    }

    private List<Field> AllFields(int structIndex)
    {
        var chain = new List<int>();
        for (var s = structIndex; s >= 0; s = _structs[s].Parent)
        {
            chain.Insert(0, s);
        }

        return [.. chain.SelectMany(s => _structs[s].Fields)];
    }

    private int Size(int structIndex) => AllFields(structIndex).Sum(InlineSize);

    private int InlineSize(Field field) => field.IsArray ? 8 : field.Type switch
    {
        BooleanType => 1,
        Int32Type or UInt32Type or SingleType or StringType or LocaleType or EnumChoiceType => 4,
        Int64Type or DoubleType or StrongPointerType or WeakPointerType => 8,
        GuidType => 16,
        ReferenceType => 20,
        ClassType => Size(field.Struct),
        _ => throw new ArgumentException($"The test writer has no type 0x{field.Type:x}"),
    };

    private void WriteInline(Stream data, Field field, object? value, StringTable strings, Dictionary<int, MemoryStream> values, Dictionary<int, int> counts)
    {
        if (field.IsArray && field.Type == ClassType)
        {
            var run = (Run)value!;
            Int(data, run.Count);
            Int(data, run.First);
        }
        else if (field.IsArray)
        {
            var items = (object?[])value!;
            Int(data, items.Length);
            Int(data, counts[field.Type]);
            foreach (var item in items)
            {
                WriteScalar(values[field.Type], field.Type, item, strings);
            }

            counts[field.Type] += items.Length;
        }
        else if (field.Type == ClassType)
        {
            var inner = (object?[])value!;
            var fields = AllFields(field.Struct);
            for (var f = 0; f < fields.Count; f++)
            {
                WriteInline(data, fields[f], inner[f], strings, values, counts);
            }
        }
        else
        {
            WriteScalar(data, field.Type, value, strings);
        }
    }

    private sealed class StringTable
    {
        private readonly List<byte> _bytes = [];
        private readonly Dictionary<string, int> _offsets = new(StringComparer.Ordinal);

        public int Add(string text)
        {
            if (!_offsets.TryGetValue(text, out var offset))
            {
                offset = _bytes.Count;
                _bytes.AddRange(Encoding.UTF8.GetBytes(text));
                _bytes.Add(0);
                _offsets[text] = offset;
            }

            return offset;
        }

        public byte[] ToArray() => _bytes.ToArray();
    }
}
