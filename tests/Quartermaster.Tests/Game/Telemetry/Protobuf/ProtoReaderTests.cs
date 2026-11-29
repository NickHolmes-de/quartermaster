using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Tests.Game.Telemetry.Protobuf;

public class ProtoReaderTests
{
    [Theory]
    [InlineData(new byte[] { 0x01 }, 1UL)]
    [InlineData(new byte[] { 0x96, 0x01 }, 150UL)]
    [InlineData(new byte[] { 0xAC, 0x02 }, 300UL)]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x01 }, ulong.MaxValue)]
    public void ReadVarint_KnownBytes_GiveTheValue(byte[] bytes, ulong expected)
    {
        var reader = new ProtoReader(bytes);

        Assert.Equal(expected, reader.ReadVarint());
        Assert.True(reader.AtEnd);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(42)]
    public void ReadInt32_AValueTheWriterWrote_IsTheSame(int value)
    {
        var bytes = new ProtoWriter().Int32(1, value).ToArray();
        var reader = new ProtoReader(bytes);

        reader.TryReadTag(out _, out _);

        Assert.Equal(value, reader.ReadInt32());
    }

    [Theory]
    [InlineData(new byte[] { 0x00 }, 0)]
    [InlineData(new byte[] { 0x01 }, -1)]
    [InlineData(new byte[] { 0x02 }, 1)]
    [InlineData(new byte[] { 0x03 }, -2)]
    public void ReadSInt32_ZigzagBytes_GiveTheSignedValue(byte[] bytes, int expected)
    {
        Assert.Equal(expected, new ProtoReader(bytes).ReadSInt32());
    }

    [Fact]
    public void ReadFixedWidths_LittleEndianBytes_GiveTheirValues()
    {
        byte[] bytes =
        [
            0x78, 0x56, 0x34, 0x12,
            0x00, 0x00, 0xC0, 0x3F,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x04, 0x40,
            0xEF, 0xCD, 0xAB, 0x89, 0x67, 0x45, 0x23, 0x01,
        ];
        var reader = new ProtoReader(bytes);

        Assert.Equal(0x12345678U, reader.ReadFixed32());
        Assert.Equal(1.5f, reader.ReadFloat());
        Assert.Equal(2.5, reader.ReadDouble());
        Assert.Equal(0x0123456789ABCDEFUL, reader.ReadFixed64());
        Assert.True(reader.AtEnd);
    }

    [Fact]
    public void TryReadTag_FieldsInTurn_GivesEachNumberAndWireType()
    {
        var bytes = new ProtoWriter().String(1, "testing").Varint(2, 150).ToArray();
        var reader = new ProtoReader(bytes);

        Assert.True(reader.TryReadTag(out var first, out var firstType));
        Assert.Equal((1, WireType.LengthDelimited), (first, firstType));
        Assert.Equal("testing", reader.ReadString());
        Assert.True(reader.TryReadTag(out var second, out var secondType));
        Assert.Equal((2, WireType.Varint), (second, secondType));
        Assert.Equal(150UL, reader.ReadVarint());
        Assert.False(reader.TryReadTag(out _, out _));
    }

    [Fact]
    public void Skip_EveryWireType_LeavesTheNextFieldReadable()
    {
        byte[] bytes =
        [
            0x08, 0x96, 0x01, // 1: varint
            0x11, 1, 2, 3, 4, 5, 6, 7, 8, // 2: fixed64
            0x1A, 0x02, 0xAA, 0xBB, // 3: length-delimited
            0x23, 0x2B, 0x08, 0x01, 0x2C, 0x24, // 4: a group with a group in it
            0x2D, 1, 2, 3, 4, // 5: fixed32
            0x30, 0x07, // 6: the field read
        ];
        var reader = new ProtoReader(bytes);

        int number;
        WireType wireType;
        while (reader.TryReadTag(out number, out wireType) && number != 6)
        {
            reader.Skip(wireType);
        }

        Assert.Equal(6, number);
        Assert.Equal(7UL, reader.ReadVarint());
    }

    [Theory]
    [InlineData(new byte[] { 0x96 })] // A varint that ends early.
    [InlineData(new byte[] { 0x0A, 0x05, 0x61 })] // A length past the end.
    [InlineData(new byte[] { 0x0E })] // Wire type 6.
    [InlineData(new byte[] { 0x00 })] // Field number 0.
    [InlineData(new byte[] { 0x09, 0x01, 0x02 })] // A fixed64 of three bytes.
    [InlineData(new byte[] { 0x0B, 0x10, 0x01 })] // A group with no end.
    [InlineData(new byte[] { 0x0C })] // A group's end with no start.
    public void Skip_MalformedData_Throws(byte[] bytes)
    {
        Assert.Throws<InvalidDataException>(() =>
        {
            var reader = new ProtoReader(bytes);
            while (reader.TryReadTag(out _, out var wireType))
            {
                reader.Skip(wireType);
            }
        });
    }

    [Theory]
    [InlineData((byte)0x02)]
    [InlineData((byte)0x7F)]
    public void ReadVarint_ATenthByteAboveOne_ThrowsSinceItOverflows(byte last)
    {
        // The tenth byte holds bit 63 alone; anything above 1 runs past 64 bits.
        byte[] bytes = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, last];

        Assert.Throws<InvalidDataException>(() => new ProtoReader(bytes).ReadVarint());
    }

    [Fact]
    public void ReadVarint_MoreThanTenBytes_Throws()
    {
        byte[] bytes = [0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x01];

        Assert.Throws<InvalidDataException>(() => new ProtoReader(bytes).ReadVarint());
    }
}
