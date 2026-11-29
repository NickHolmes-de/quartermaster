using System.Buffers.Binary;
using System.Text;

namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// Reads the protobuf wire format from a span, one field at a time, with no package and no reflection
/// (ADR 0004). A caller reads each tag, reads the fields it knows, and skips the rest, so that a field a
/// patch adds costs nothing. Malformed input throws <see cref="InvalidDataException"/>.
/// </summary>
internal ref struct ProtoReader
{
    /// <summary>The largest field number protobuf allows, 2^29 - 1.</summary>
    public const int MaxFieldNumber = (1 << 29) - 1;

    private const int MaxVarintBytes = 10;
    private const int MaxGroupDepth = 64;

    private readonly ReadOnlySpan<byte> _data;

    public ProtoReader(ReadOnlySpan<byte> data)
    {
        _data = data;
    }

    /// <summary>The offset of the next byte to read.</summary>
    public int Position { get; private set; }

    /// <summary>Whether every byte has been read.</summary>
    public readonly bool AtEnd => Position >= _data.Length;

    /// <summary>
    /// Reads the next field's tag; false at the end of the data. A field number of 0 or a wire type that
    /// protobuf does not have throws.
    /// </summary>
    public bool TryReadTag(out int fieldNumber, out WireType wireType)
    {
        if (AtEnd)
        {
            fieldNumber = 0;
            wireType = default;
            return false;
        }

        var tag = ReadVarint();
        var number = tag >> 3;
        var type = (int)(tag & 7);
        if (number == 0 || number > MaxFieldNumber)
        {
            throw new InvalidDataException($"A tag at byte {Position} has the field number {number}.");
        }

        if (type > (int)WireType.Fixed32)
        {
            throw new InvalidDataException($"A tag at byte {Position} has the wire type {type}.");
        }

        fieldNumber = (int)number;
        wireType = (WireType)type;
        return true;
    }

    /// <summary>
    /// Reads a varint of up to ten bytes. The tenth holds only bit 63, so one above 1 overflows 64 bits and throws, so
    /// that a corrupt frame is never read as a wrong number.
    /// </summary>
    public ulong ReadVarint()
    {
        ulong value = 0;
        for (var i = 0; i < MaxVarintBytes; i++)
        {
            if (AtEnd)
            {
                throw new InvalidDataException("A varint runs past the end of the data.");
            }

            var b = _data[Position++];
            value |= (ulong)(b & 0x7F) << (7 * i);
            if (b < 0x80 && (i < MaxVarintBytes - 1 || b <= 1))
            {
                return value;
            }
        }

        // The tenth byte went on to an eleventh, or held more than bit 63.
        throw new InvalidDataException($"A varint before byte {Position} is longer than ten bytes or overflows 64 bits.");
    }

    /// <summary>Reads an <c>int32</c> or an enum, which a negative value writes as ten bytes.</summary>
    public int ReadInt32() => unchecked((int)ReadVarint());

    /// <summary>Reads an <c>int64</c>.</summary>
    public long ReadInt64() => unchecked((long)ReadVarint());

    /// <summary>Reads a <c>uint32</c>.</summary>
    public uint ReadUInt32() => unchecked((uint)ReadVarint());

    /// <summary>Reads a <c>sint32</c>, zigzag-encoded.</summary>
    public int ReadSInt32()
    {
        var value = ReadUInt32();
        return unchecked((int)(value >> 1) ^ -(int)(value & 1));
    }

    /// <summary>Reads a <c>sint64</c>, zigzag-encoded.</summary>
    public long ReadSInt64()
    {
        var value = ReadVarint();
        return unchecked((long)(value >> 1) ^ -(long)(value & 1));
    }

    /// <summary>Reads a <c>bool</c>.</summary>
    public bool ReadBool() => ReadVarint() != 0;

    /// <summary>Reads four bytes, little-endian.</summary>
    public uint ReadFixed32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

    /// <summary>Reads eight bytes, little-endian.</summary>
    public ulong ReadFixed64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));

    /// <summary>Reads a <c>float</c>.</summary>
    public float ReadFloat() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

    /// <summary>Reads a <c>double</c>.</summary>
    public double ReadDouble() => BinaryPrimitives.ReadDoubleLittleEndian(Take(8));

    /// <summary>Reads a length-delimited field's bytes: a string, bytes, a message or a packed list.</summary>
    public ReadOnlySpan<byte> ReadBytes()
    {
        var length = ReadVarint();
        if (length > (ulong)(_data.Length - Position))
        {
            throw new InvalidDataException($"A field of {length} bytes runs past the end of the data.");
        }

        return Take((int)length);
    }

    /// <summary>Reads a string, as UTF-8.</summary>
    public string ReadString() => Encoding.UTF8.GetString(ReadBytes());

    /// <summary>Skips the value of a field whose tag was just read, a group included.</summary>
    public void Skip(WireType wireType) => Skip(wireType, 0);

    private void Skip(WireType wireType, int depth)
    {
        switch (wireType)
        {
            case WireType.Varint:
                ReadVarint();
                break;
            case WireType.Fixed64:
                Take(8);
                break;
            case WireType.LengthDelimited:
                ReadBytes();
                break;
            case WireType.Fixed32:
                Take(4);
                break;
            case WireType.StartGroup:
                SkipGroup(depth);
                break;
            case WireType.EndGroup:
            default:
                throw new InvalidDataException($"A group ends at byte {Position} where none started.");
        }
    }

    /// <summary>Skips a group's fields up to its end, groups nested in it included.</summary>
    private void SkipGroup(int depth)
    {
        if (depth >= MaxGroupDepth)
        {
            throw new InvalidDataException($"Groups nest deeper than {MaxGroupDepth}.");
        }

        var start = Position;
        while (TryReadTag(out _, out var type))
        {
            if (type == WireType.EndGroup)
            {
                return;
            }

            Skip(type, depth + 1);
        }

        throw new InvalidDataException($"A group that starts at byte {start} has no end.");
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _data.Length - Position)
        {
            throw new InvalidDataException($"A value of {count} bytes runs past the end of the data.");
        }

        var bytes = _data.Slice(Position, count);
        Position += count;
        return bytes;
    }
}
