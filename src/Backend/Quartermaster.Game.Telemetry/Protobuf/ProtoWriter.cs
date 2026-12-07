using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// Writes the protobuf wire format, for the few requests the app sends and the descriptor set it caches
/// (ADR 0004). Fields are written in the order they are added, with the field numbers the schema gives.
/// </summary>
internal sealed class ProtoWriter
{
    private readonly ArrayBufferWriter<byte> _buffer = new();

    /// <summary>The bytes written so far.</summary>
    public ReadOnlySpan<byte> WrittenSpan => _buffer.WrittenSpan;

    /// <summary>Writes a varint field: an integer, an enum or a boolean as 0 or 1.</summary>
    public ProtoWriter Varint(int fieldNumber, ulong value)
    {
        Tag(fieldNumber, WireType.Varint);
        RawVarint(value);
        return this;
    }

    /// <summary>Writes an <c>int32</c> or an enum field, a negative value as ten bytes as protobuf does.</summary>
    public ProtoWriter Int32(int fieldNumber, int value) => Varint(fieldNumber, unchecked((ulong)(long)value));

    /// <summary>Writes a <c>bool</c> field.</summary>
    public ProtoWriter Bool(int fieldNumber, bool value) => Varint(fieldNumber, value ? 1UL : 0UL);

    /// <summary>Writes a <c>float</c> field.</summary>
    public ProtoWriter Float(int fieldNumber, float value)
    {
        Tag(fieldNumber, WireType.Fixed32);
        BinaryPrimitives.WriteSingleLittleEndian(_buffer.GetSpan(4), value);
        _buffer.Advance(4);
        return this;
    }

    /// <summary>Writes a length-delimited field: bytes, or a message written by another writer.</summary>
    public ProtoWriter Bytes(int fieldNumber, ReadOnlySpan<byte> value)
    {
        Tag(fieldNumber, WireType.LengthDelimited);
        RawVarint((ulong)value.Length);
        _buffer.Write(value);
        return this;
    }

    /// <summary>Writes a string field, encoded as UTF-8 straight into the buffer.</summary>
    public ProtoWriter String(int fieldNumber, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Tag(fieldNumber, WireType.LengthDelimited);
        var length = Encoding.UTF8.GetByteCount(value);
        RawVarint((ulong)length);
        _buffer.Advance(Encoding.UTF8.GetBytes(value, _buffer.GetSpan(length)));
        return this;
    }

    /// <summary>Writes a message field.</summary>
    public ProtoWriter Message(int fieldNumber, ProtoWriter message) => Bytes(fieldNumber, message.WrittenSpan);

    /// <summary>The bytes written, without a copy, valid until the next write; for an <c>async</c> send.</summary>
    public ReadOnlyMemory<byte> WrittenMemory => _buffer.WrittenMemory;

    /// <summary>The bytes written, as a new array.</summary>
    public byte[] ToArray() => _buffer.WrittenSpan.ToArray();

    private void Tag(int fieldNumber, WireType wireType)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fieldNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fieldNumber, ProtoReader.MaxFieldNumber);
        RawVarint(((ulong)fieldNumber << 3) | (ulong)wireType);
    }

    private void RawVarint(ulong value)
    {
        var span = _buffer.GetSpan(10);
        var count = 0;
        while (value >= 0x80)
        {
            span[count++] = (byte)(value | 0x80);
            value >>= 7;
        }

        span[count++] = (byte)value;
        _buffer.Advance(count);
    }
}
