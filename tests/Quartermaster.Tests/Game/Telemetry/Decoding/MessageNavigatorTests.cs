using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

public class MessageNavigatorTests
{
    // A frame with part 3 holding message 4, which holds the varint 5 = 7.
    private static readonly byte[] Frame = new ProtoWriter()
        .Message(3, new ProtoWriter().Message(4, new ProtoWriter().Varint(5, 7)))
        .ToArray();

    [Fact]
    public void TryDescend_APathThatIsThere_GivesTheMessageAtItsEnd()
    {
        Assert.True(Frame.TryDescend([3, 4], out var inner));

        Assert.Equal(7ul, inner.LastVarint(5));
    }

    [Fact]
    public void TryDescend_ThePartMissing_IsFalse()
    {
        Assert.False(Frame.TryDescend([9, 4], out var inner));
        Assert.True(inner.IsEmpty);
    }

    [Fact]
    public void TryDescend_AFieldMissingAfterThePart_GivesAnEmptyMessage()
    {
        Assert.True(Frame.TryDescend([3, 9], out var inner));

        Assert.True(inner.IsEmpty);
        Assert.Equal(0ul, inner.LastVarint(5));
    }

    [Fact]
    public void TryDescend_AnEmptyPath_GivesTheMessageItself()
    {
        Assert.True(Frame.TryDescend([], out var inner));

        Assert.Equal(Frame.Length, inner.Length);
    }

    [Fact]
    public void TryLastMessage_AFieldTwice_GivesTheLastOccurrence()
    {
        var data = new ProtoWriter()
            .Message(1, new ProtoWriter().Varint(1, 10))
            .Varint(2, 3)
            .Message(1, new ProtoWriter().Varint(1, 20))
            .ToArray();

        Assert.True(data.TryLastMessage(1, out var inner));

        Assert.Equal(20ul, inner.LastVarint(1));
    }

    [Fact]
    public void TryLastMessage_AFieldOnAnotherWireType_IsNotTaken()
    {
        var data = new ProtoWriter().Varint(1, 5).ToArray();

        Assert.False(data.TryLastMessage(1, out _));
        Assert.True(data.LastMessage(1).IsEmpty);
    }

    [Fact]
    public void LastVarint_MissingOrTwice_IsZeroOrTheLast()
    {
        var data = new ProtoWriter().Varint(1, 4).Varint(1, 9).ToArray();

        Assert.Equal(9ul, data.LastVarint(1));
        Assert.Equal(0ul, data.LastVarint(2));
    }

    [Fact]
    public void LastScalar_EachNumberType_ReadsItsWireType()
    {
        var data = new ProtoWriter()
            .Float(1, 1.5f)
            .Int32(2, -3)
            .Varint(3, 42)
            .ToArray();

        Assert.Equal(1.5, data.LastScalar(1, ProtoFieldType.Float));
        Assert.Equal(-3, data.LastScalar(2, ProtoFieldType.Int32));
        Assert.Equal(42, data.LastScalar(3, ProtoFieldType.UInt64));
        Assert.Equal(0, data.LastScalar(9, ProtoFieldType.Float));
    }

    [Fact]
    public void LastScalar_AFloatOnTheWrongWireType_IsSkippedAndReadsAsMissing()
    {
        // Field 1 is length-delimited bytes, not a fixed32: a float of the schema sent otherwise.
        var data = new ProtoWriter().Bytes(1, BitConverter.GetBytes(1.5f)).ToArray();

        Assert.Equal(0, data.LastScalar(1, ProtoFieldType.Float));
    }

    [Fact]
    public void LastText_AStringTwice_GivesTheLastAndAnEmptyOneIsNone()
    {
        var data = new ProtoWriter().String(1, "first").String(1, "last").String(2, "").ToArray();

        Assert.Equal("last", data.LastText(1));
        Assert.Null(data.LastText(2));
        Assert.Null(data.LastText(3));
    }
}
