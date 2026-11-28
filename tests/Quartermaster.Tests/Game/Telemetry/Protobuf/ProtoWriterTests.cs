using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Tests.Game.Telemetry.Protobuf;

public class ProtoWriterTests
{
    [Fact]
    public void String_AField_IsItsTagLengthAndUtf8()
    {
        var bytes = new ProtoWriter().String(1, "testing").ToArray();

        Assert.Equal([0x0A, 0x07, 0x74, 0x65, 0x73, 0x74, 0x69, 0x6E, 0x67], bytes);
    }

    [Fact]
    public void Varint_AField_IsItsTagAndVarint()
    {
        Assert.Equal([0x10, 0x96, 0x01], new ProtoWriter().Varint(2, 150).ToArray());
    }

    [Fact]
    public void Float_AField_IsItsTagAndFourLittleEndianBytes()
    {
        Assert.Equal([0x0D, 0x00, 0x00, 0xC0, 0x3F], new ProtoWriter().Float(1, 1.5f).ToArray());
        var reader = new ProtoReader(new ProtoWriter().Float(2, -0.25f).ToArray());
        reader.TryReadTag(out var number, out var wireType);
        Assert.Equal((2, WireType.Fixed32), (number, wireType));
        Assert.Equal(-0.25f, reader.ReadFloat());
    }

    [Fact]
    public void Int32_ANegativeValue_IsTenBytesAsProtobufWritesIt()
    {
        var bytes = new ProtoWriter().Int32(1, -1).ToArray();

        Assert.Equal(11, bytes.Length);
    }

    [Fact]
    public void Message_ANestedWriter_IsALengthDelimitedField()
    {
        var inner = new ProtoWriter().String(1, "v_toggle_landing_system").Varint(2, 500);

        var bytes = new ProtoWriter().Message(3, inner).Bool(4, true).ToArray();

        var reader = new ProtoReader(bytes);
        reader.TryReadTag(out var number, out var wireType);
        Assert.Equal((3, WireType.LengthDelimited), (number, wireType));
        var nested = new ProtoReader(reader.ReadBytes());
        nested.TryReadTag(out _, out _);
        Assert.Equal("v_toggle_landing_system", nested.ReadString());
        nested.TryReadTag(out _, out _);
        Assert.Equal(500UL, nested.ReadVarint());
        reader.TryReadTag(out var last, out _);
        Assert.Equal(4, last);
        Assert.True(reader.ReadBool());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ProtoReader.MaxFieldNumber + 1)]
    public void Varint_AFieldNumberOutOfRange_Throws(int fieldNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ProtoWriter().Varint(fieldNumber, 1));
    }
}
