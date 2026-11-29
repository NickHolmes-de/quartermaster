using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// The decoders' one way through a message's bytes, by field numbers resolved from the schema (docs/game.md
/// "Telemetry"): down a path of fields, to a field's last occurrence, and to a value. It is an extension block over
/// <see cref="ReadOnlySpan{T}"/> of bytes, so that a decoder writes <c>frame.TryDescend(...)</c> and
/// <c>message.LastVarint(n)</c>. A protobuf reader takes a field's last occurrence, so each of these does too. It
/// allocates nothing but the strings it returns, and each call walks the message it is given once.
/// </summary>
internal static class MessageNavigator
{
    extension(ReadOnlySpan<byte> message)
    {
        /// <summary>
        /// The message at the path of field numbers. False when the first field, the part, is missing; a field
        /// missing further in gives an empty message, whose fields all read as missing.
        /// </summary>
        public bool TryDescend(ReadOnlySpan<int> numbers, out ReadOnlySpan<byte> inner)
        {
            var data = message;
            for (var depth = 0; depth < numbers.Length; depth++)
            {
                if (!data.TryLastMessage(numbers[depth], out var next))
                {
                    inner = default;
                    return depth > 0;
                }

                data = next;
            }

            inner = data;
            return true;
        }

        /// <summary>The last occurrence of a message field; false when there is none.</summary>
        public bool TryLastMessage(int number, out ReadOnlySpan<byte> inner)
        {
            var found = false;
            inner = default;
            var reader = new ProtoReader(message);
            while (reader.TryReadTag(out var tag, out var wireType))
            {
                if (tag == number && wireType == WireType.LengthDelimited)
                {
                    inner = reader.ReadBytes();
                    found = true;
                }
                else
                {
                    reader.Skip(wireType);
                }
            }

            return found;
        }

        /// <summary>The last occurrence of a message field; an empty message when there is none.</summary>
        public ReadOnlySpan<byte> LastMessage(int number) =>
            message.TryLastMessage(number, out var inner) ? inner : default;

        /// <summary>A varint field, as it is on the wire; 0 when it is missing.</summary>
        public ulong LastVarint(int number)
        {
            ulong value = 0;
            var reader = new ProtoReader(message);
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

        /// <summary>
        /// A number field of <paramref name="type"/>; 0 when it is missing. An occurrence on another wire type than
        /// its type's is skipped, and a type that is not a number reads as 0.
        /// </summary>
        public double? LastScalar(int number, ProtoFieldType type)
        {
            double? value = 0;
            var reader = new ProtoReader(message);
            while (reader.TryReadTag(out var tag, out var wireType))
            {
                if (tag != number)
                {
                    reader.Skip(wireType);
                    continue;
                }

                switch (type, wireType)
                {
                    case (ProtoFieldType.Float, WireType.Fixed32):
                        value = reader.ReadFloat();
                        break;
                    case (ProtoFieldType.Double, WireType.Fixed64):
                        value = reader.ReadDouble();
                        break;
                    case (ProtoFieldType.Int32 or ProtoFieldType.Enum, WireType.Varint):
                        value = reader.ReadInt32();
                        break;
                    case (ProtoFieldType.Int64, WireType.Varint):
                        value = reader.ReadInt64();
                        break;
                    case (ProtoFieldType.UInt32 or ProtoFieldType.UInt64 or ProtoFieldType.Bool, WireType.Varint):
                        value = reader.ReadVarint();
                        break;
                    case (ProtoFieldType.SInt32, WireType.Varint):
                        value = reader.ReadSInt32();
                        break;
                    case (ProtoFieldType.SInt64, WireType.Varint):
                        value = reader.ReadSInt64();
                        break;
                    default:
                        reader.Skip(wireType);
                        break;
                }
            }

            return value;
        }

        /// <summary>A string field; null when it is missing or empty.</summary>
        public string? LastText(int number)
        {
            string? text = null;
            var reader = new ProtoReader(message);
            while (reader.TryReadTag(out var tag, out var wireType))
            {
                if (tag == number && wireType == WireType.LengthDelimited)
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
    }
}
