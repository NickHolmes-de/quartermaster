using System.Buffers.Binary;
using System.Text;

namespace Mags.GameData.DataForge;

/// <summary>
/// The game's DataForge database, <c>Data\Game2.dcb</c>, read from its bytes: its definitions, its records and
/// their instances, its value arrays and its two string tables (docs/locations.md "The DataForge Database").
/// The layout is this reader's: the header's 26 counts in the order the constructor reads them, after an
/// <c>int32</c> 0, the version and 8 bytes, and each table's entry length in the constants below.
/// Only version 8 is read, and the data section must end at the file's end, so that a patch that changes the
/// format fails with a message rather than giving wrong places.
/// </summary>
internal sealed class DataForgeDatabase
{
    /// <summary>
    /// The one version the reader takes.
    /// </summary>
    public const int SupportedVersion = 8;

    private const int CountsOffset = 16;
    private const int CountCount = 26;
    private const int HeaderLength = CountsOffset + (CountCount * 4);
    private const int StructLength = 16;
    private const int PropertyLength = 12;
    private const int EnumLength = 8;
    private const int MappingLength = 8;
    private const int RecordLength = 36;
    private const int PointerLength = 8;
    private const int ReferenceLength = 20;
    private const int GuidLength = 16;
    private const uint NoParent = uint.MaxValue;

    private readonly byte[] _data;
    private readonly StructDefinition[] _structs;
    private readonly PropertyDefinition[] _properties;
    private readonly int[] _instanceStart;
    private readonly int[] _instanceCount;
    private readonly Dictionary<string, FieldLayout>?[] _fields;
    private readonly DataForgeRecord[] _records;
    private readonly Dictionary<Guid, DataForgeRecord> _byId = [];
    private readonly Dictionary<string, List<DataForgeRecord>> _byStruct = new(StringComparer.Ordinal);
    private readonly Dictionary<DataType, int> _values = [];
    private readonly Dictionary<DataType, int> _valueCounts;
    private readonly int _firstTable;
    private readonly int _firstTableLength;
    private readonly int _secondTable;
    private readonly int _secondTableLength;

    private DataForgeDatabase(byte[] data)
    {
        _data = data;
        if (data.Length < HeaderLength)
        {
            throw new InvalidDataException($"A DataForge database of {data.Length} bytes, shorter than its header");
        }

        var version = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
        if (version != SupportedVersion)
        {
            throw new InvalidDataException($"A DataForge database of version {version}; the reader takes only version {SupportedVersion}");
        }

        Span<int> counts = stackalloc int[CountCount];
        for (var i = 0; i < CountCount; i++)
        {
            counts[i] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(CountsOffset + (i * 4)));
            if (counts[i] < 0)
            {
                throw new InvalidDataException($"A DataForge database with a negative count in its header: {counts[i]}");
            }
        }

        var (structCount, propertyCount, enumCount, mappingCount, recordCount) = (counts[0], counts[1], counts[2], counts[3], counts[4]);

        // The header counts the values from booleans on; the arrays follow from the 8-bit integers on.
        var valueCounts = _valueCounts = new Dictionary<DataType, int>
        {
            [DataType.Boolean] = counts[5],
            [DataType.SByte] = counts[6],
            [DataType.Int16] = counts[7],
            [DataType.Int32] = counts[8],
            [DataType.Int64] = counts[9],
            [DataType.Byte] = counts[10],
            [DataType.UInt16] = counts[11],
            [DataType.UInt32] = counts[12],
            [DataType.UInt64] = counts[13],
            [DataType.Single] = counts[14],
            [DataType.Double] = counts[15],
            [DataType.Guid] = counts[16],
            [DataType.String] = counts[17],
            [DataType.Locale] = counts[18],
            [DataType.EnumChoice] = counts[19],
            [DataType.StrongPointer] = counts[20],
            [DataType.WeakPointer] = counts[21],
            [DataType.Reference] = counts[22],
        };
        var enumOptionCount = counts[23];
        _firstTableLength = counts[24];
        _secondTableLength = counts[25];

        long position = HeaderLength;
        var structsAt = Take(ref position, structCount, StructLength);
        var propertiesAt = Take(ref position, propertyCount, PropertyLength);
        _ = Take(ref position, enumCount, EnumLength);
        var mappingsAt = Take(ref position, mappingCount, MappingLength);
        var recordsAt = Take(ref position, recordCount, RecordLength);
        foreach (var type in ValueOrder)
        {
            _values[type] = Take(ref position, valueCounts[type], ValueLength(type));
        }

        _ = Take(ref position, enumOptionCount, 4);
        _firstTable = Take(ref position, _firstTableLength, 1);
        _secondTable = Take(ref position, _secondTableLength, 1);
        var dataSection = position;

        _structs = new StructDefinition[structCount];
        for (var i = 0; i < structCount; i++)
        {
            var at = structsAt + (i * StructLength);
            var parent = ReadUInt32(at + 4);
            _structs[i] = new StructDefinition(
                SecondTableString(ReadUInt32(at)),
                parent == NoParent ? -1 : CheckIndex(parent, structCount, "struct"),
                ReadUInt16(at + 8),
                ReadUInt16(at + 10),
                CheckSize(ReadUInt32(at + 12)));
            if (_structs[i].FirstField + _structs[i].FieldCount > propertyCount)
            {
                throw new InvalidDataException($"The DataForge struct {_structs[i].Name} names fields past the {propertyCount} defined");
            }
        }

        _properties = new PropertyDefinition[propertyCount];
        for (var i = 0; i < propertyCount; i++)
        {
            var at = propertiesAt + (i * PropertyLength);
            var type = (DataType)ReadUInt16(at + 6);
            if (!Enum.IsDefined(type))
            {
                throw new InvalidDataException($"A DataForge property of unknown data type 0x{(int)type:x}");
            }

            var structIndex = ReadUInt16(at + 4);
            if (type is DataType.Class or DataType.StrongPointer or DataType.WeakPointer && structIndex >= structCount)
            {
                throw new InvalidDataException($"A DataForge property names struct {structIndex}, past the {structCount} defined");
            }

            _properties[i] = new PropertyDefinition(SecondTableString(ReadUInt32(at)), structIndex, type, ReadUInt16(at + 8) != 0);
        }

        _fields = new Dictionary<string, FieldLayout>?[structCount];
        _instanceStart = new int[structCount];
        _instanceCount = new int[structCount];
        for (var i = 0; i < mappingCount; i++)
        {
            var at = mappingsAt + (i * MappingLength);
            var count = CheckSize(ReadUInt32(at));
            var structIndex = CheckIndex(ReadUInt32(at + 4), structCount, "struct");
            _instanceStart[structIndex] = Checked(position);
            _instanceCount[structIndex] = count;
            position += (long)count * _structs[structIndex].Size;
            if (position > data.Length)
            {
                throw new InvalidDataException($"The DataForge data section runs past the file's end, at {position} of {data.Length} bytes");
            }
        }

        if (position != data.Length)
        {
            throw new InvalidDataException($"The DataForge data section, from {dataSection}, ends at {position}, not at the file's end at {data.Length}");
        }

        _records = new DataForgeRecord[recordCount];
        for (var i = 0; i < recordCount; i++)
        {
            var at = recordsAt + (i * RecordLength);
            var structIndex = CheckIndex(ReadUInt32(at + 12), structCount, "struct");

            // The names stay offsets until read; checked now, so that one outside its table is still a fault of the read.
            var record = new DataForgeRecord(
                this,
                CheckString(ReadUInt32(at), _secondTableLength, "second"),
                CheckString(ReadUInt32(at + 4), _firstTableLength, "first"),
                ReadGuid(at + 16),
                Instance(structIndex, ReadUInt16(at + 32)));
            _records[i] = record;
            _byId.TryAdd(record.Id, record);
            if (!_byStruct.TryGetValue(record.StructName, out var list))
            {
                _byStruct[record.StructName] = list = [];
            }

            list.Add(record);
        }
    }

    /// <summary>
    /// The number of records in the database.
    /// </summary>
    public int RecordCount => _records.Length;

    // The order of the value arrays after the records.
    private static readonly DataType[] ValueOrder =
    [
        DataType.SByte, DataType.Int16, DataType.Int32, DataType.Int64,
        DataType.Byte, DataType.UInt16, DataType.UInt32, DataType.UInt64,
        DataType.Boolean, DataType.Single, DataType.Double, DataType.Guid,
        DataType.String, DataType.Locale, DataType.EnumChoice,
        DataType.StrongPointer, DataType.WeakPointer, DataType.Reference,
    ];

    /// <summary>
    /// Reads the database in <paramref name="data"/>, the decompressed <c>Game2.dcb</c>.
    /// </summary>
    /// <exception cref="InvalidDataException">It is not version 8, its data section does not end at its end, or it points outside itself.</exception>
    public static DataForgeDatabase Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new DataForgeDatabase(data);
    }

    /// <summary>
    /// The records whose struct is named <paramref name="structName"/>, in the database's order; none when there is no such struct.
    /// </summary>
    public IReadOnlyList<DataForgeRecord> RecordsOf(string structName) =>
        _byStruct.TryGetValue(structName, out var list) ? list : [];

    /// <summary>
    /// The record with the GUID <paramref name="id"/>, or null.
    /// </summary>
    public DataForgeRecord? Find(Guid id) => _byId.GetValueOrDefault(id);

    internal string StructName(int structIndex) => _structs[structIndex].Name;

    internal FieldLayout? FindField(int structIndex, string name)
    {
        var fields = _fields[structIndex] ??= LayOut(structIndex);
        return fields.GetValueOrDefault(name);
    }

    internal bool ReadBoolean(int at) => _data[at] != 0;

    internal int ReadInt32(int at) => BinaryPrimitives.ReadInt32LittleEndian(Span(at, 4));

    internal long ReadInt64(int at) => BinaryPrimitives.ReadInt64LittleEndian(Span(at, 8));

    internal uint ReadUInt32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(Span(at, 4));

    internal float ReadSingle(int at) => BinaryPrimitives.ReadSingleLittleEndian(Span(at, 4));

    internal double ReadDouble(int at) => BinaryPrimitives.ReadDoubleLittleEndian(Span(at, 8));

    /// <summary>
    /// A GUID in DataForge's order: an <c>int16</c> c, an <c>int16</c> b, an <c>int32</c> a, then the last eight bytes reversed.
    /// </summary>
    internal Guid ReadGuid(int at)
    {
        var bytes = Span(at, GuidLength);
        var c = BinaryPrimitives.ReadInt16LittleEndian(bytes);
        var b = BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]);
        var a = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        return new Guid(a, b, c, bytes[15], bytes[14], bytes[13], bytes[12], bytes[11], bytes[10], bytes[9], bytes[8]);
    }

    internal string ReadValueString(int at) => FirstTableString(ReadUInt32(at));

    /// <summary>Whether the string a value at <paramref name="at"/> names is <paramref name="utf8"/>, compared as bytes, so that nothing is decoded.</summary>
    internal bool ValueStringIs(int at, ReadOnlySpan<byte> utf8) => TableBytes(_firstTable, _firstTableLength, ReadUInt32(at), "first").SequenceEqual(utf8);

    internal DataForgeRecord? ReadReference(int at)
    {
        var id = ReadGuid(at + 4);
        return id == Guid.Empty ? null : Find(id);
    }

    internal IReadOnlyList<string> ReadStringArray(DataType type, int at)
    {
        var (count, first) = ArrayAt(at, type);
        var result = new string[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = ReadValueString(_values[type] + ((first + i) * 4));
        }

        return result;
    }

    internal IReadOnlyList<DataForgeRecord?> ReadReferenceArray(int at)
    {
        var (count, first) = ArrayAt(at, DataType.Reference);
        var result = new DataForgeRecord?[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = ReadReference(_values[DataType.Reference] + ((first + i) * ReferenceLength));
        }

        return result;
    }

    internal IReadOnlyList<DataForgeInstance> ReadClassArray(int structIndex, int at)
    {
        var count = CheckSize(ReadUInt32(at));
        var first = CheckSize(ReadUInt32(at + 4));

        // Checked before the array is allocated, so that a count the file can't hold is a format fault, not a huge allocation.
        if ((long)first + count > _instanceCount[structIndex])
        {
            throw new InvalidDataException($"A DataForge class array of {count} {_structs[structIndex].Name} from {first}, past its {_instanceCount[structIndex]}");
        }

        var result = new DataForgeInstance[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = Instance(structIndex, first + i);
        }

        return result;
    }

    internal DataForgeInstance? ReadPointer(int at)
    {
        var structIndex = ReadUInt32(at);
        return structIndex == NoParent ? null : Instance(CheckIndex(structIndex, _structs.Length, "struct"), CheckSize(ReadUInt32(at + 4)));
    }

    internal IReadOnlyList<DataForgeInstance?> ReadPointerArray(DataType type, int at)
    {
        var (count, first) = ArrayAt(at, type);
        var result = new DataForgeInstance?[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = ReadPointer(_values[type] + ((first + i) * PointerLength));
        }

        return result;
    }

    private static int ValueLength(DataType type) => type switch
    {
        DataType.Boolean or DataType.SByte or DataType.Byte => 1,
        DataType.Int16 or DataType.UInt16 => 2,
        DataType.Int32 or DataType.UInt32 or DataType.Single or DataType.String or DataType.Locale or DataType.EnumChoice => 4,
        DataType.Int64 or DataType.UInt64 or DataType.Double or DataType.StrongPointer or DataType.WeakPointer => 8,
        DataType.Guid => GuidLength,
        DataType.Reference => ReferenceLength,
        DataType.Class => throw new InvalidOperationException("A class has no value array"),
        _ => throw new InvalidDataException($"A DataForge value of unknown data type 0x{(int)type:x}"),
    };

    private static int CheckIndex(uint index, int count, string what) =>
        index < count ? (int)index : throw new InvalidDataException($"A DataForge {what} index {index}, past the {count} defined");

    private static int CheckSize(uint value) =>
        value <= int.MaxValue ? (int)value : throw new InvalidDataException($"A DataForge count or size too large: {value}");

    private static int Checked(long position) =>
        position <= int.MaxValue ? (int)position : throw new InvalidDataException($"A DataForge offset too large: {position}");

    private int Take(ref long position, int count, int length)
    {
        var at = position;
        position += (long)count * length;
        return position <= _data.Length
            ? (int)at
            : throw new InvalidDataException($"A DataForge table at {at} runs past the file's end at {_data.Length}");
    }

    private Dictionary<string, FieldLayout> LayOut(int structIndex)
    {
        // The struct's parents' fields come first, from the root down.
        var chain = new List<int>();
        for (var s = structIndex; s >= 0; s = _structs[s].Parent)
        {
            if (chain.Count > _structs.Length)
            {
                throw new InvalidDataException($"The DataForge struct {_structs[structIndex].Name} has a cycle in its parents");
            }

            chain.Add(s);
        }

        chain.Reverse();
        var fields = new Dictionary<string, FieldLayout>(StringComparer.Ordinal);
        var offset = 0;
        foreach (var s in chain)
        {
            for (var i = 0; i < _structs[s].FieldCount; i++)
            {
                var property = _properties[_structs[s].FirstField + i];
                fields.TryAdd(property.Name, new FieldLayout(property, offset));
                offset += InlineLength(property);
            }
        }

        return offset <= _structs[structIndex].Size
            ? fields
            : throw new InvalidDataException($"The DataForge struct {_structs[structIndex].Name}'s fields take {offset} bytes, more than its size of {_structs[structIndex].Size}");
    }

    private int InlineLength(PropertyDefinition property) => property.IsArray
        ? 8
        : property.Type == DataType.Class ? _structs[property.Struct].Size : ValueLength(property.Type);

    private DataForgeInstance Instance(int structIndex, int index) =>
        index < _instanceCount[structIndex]
            ? new DataForgeInstance(this, structIndex, _instanceStart[structIndex] + (index * _structs[structIndex].Size))
            : throw new InvalidDataException($"A DataForge instance {index} of {_structs[structIndex].Name}, past its {_instanceCount[structIndex]}");

    private (int Count, int First) ArrayAt(int at, DataType type)
    {
        var count = CheckSize(ReadUInt32(at));
        var first = CheckSize(ReadUInt32(at + 4));
        var length = ValueLength(type);
        var end = _values[type] + (((long)first + count) * length);
        var next = (long)_values[type] + ((long)_valueCounts[type] * length);
        return end <= next
            ? (count, first)
            : throw new InvalidDataException($"A DataForge array of {count} {type} values from {first}, past its value array");
    }

    private ushort ReadUInt16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(Span(at, 2));

    private ReadOnlySpan<byte> Span(int at, int length) =>
        at >= 0 && (long)at + length <= _data.Length
            ? _data.AsSpan(at, length)
            : throw new InvalidDataException($"A DataForge read at {at}, outside the file's {_data.Length} bytes");

    /// <summary>
    /// A string of the first table, decoded once for each offset, so that a value many records share, such as a
    /// type's name, is one string.
    /// </summary>
    internal string FirstTableString(uint offset)
    {
        if (_firstStrings.TryGetValue(offset, out var text))
        {
            return text;
        }

        text = Encoding.UTF8.GetString(TableBytes(_firstTable, _firstTableLength, offset, "first"));
        _firstStrings[offset] = text;
        return text;
    }

    internal string SecondTableString(uint offset) => Encoding.UTF8.GetString(TableBytes(_secondTable, _secondTableLength, offset, "second"));

    private readonly Dictionary<uint, string> _firstStrings = [];

    private static uint CheckString(uint offset, int length, string which) =>
        offset < length ? offset : throw new InvalidDataException($"A DataForge string at {offset}, outside the {which} string table of {length} bytes");

    /// <summary>A string's bytes in its table, up to its terminating zero.</summary>
    private ReadOnlySpan<byte> TableBytes(int table, int length, uint offset, string which)
    {
        CheckString(offset, length, which);
        var text = _data.AsSpan(table + (int)offset, length - (int)offset);
        var end = text.IndexOf((byte)0);
        return end < 0 ? text : text[..end];
    }
}
