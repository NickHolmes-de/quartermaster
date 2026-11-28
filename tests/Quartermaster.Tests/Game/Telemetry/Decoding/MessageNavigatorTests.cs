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
    public void Descend_APathThatIsThere_GivesTheMessageAtItsEnd()
    {
        Assert.True(MessageNavigator.Descend(Frame, [3, 4], out var inner));

        Assert.Equal(7ul, MessageNavigator.Varint(inner, 5));
    }

    [Fact]
    public void Descend_ThePartMissing_IsFalse()
    {
        Assert.False(MessageNavigator.Descend(Frame, [9, 4], out var inner));
        Assert.True(inner.IsEmpty);
    }

    [Fact]
    public void Descend_AFieldMissingAfterThePart_GivesAnEmptyMessage()
    {
        Assert.True(MessageNavigator.Descend(Frame, [3, 9], out var inner));

        Assert.True(inner.IsEmpty);
        Assert.Equal(0ul, MessageNavigator.Varint(inner, 5));
    }

    [Fact]
    public void Descend_AnEmptyPath_GivesTheMessageItself()
    {
        Assert.True(MessageNavigator.Descend(Frame, [], out var inner));

        Assert.Equal(Frame.Length, inner.Length);
    }

    [Fact]
    public void Last_AFieldTwice_GivesTheLastOccurrence()
    {
        var data = new ProtoWriter()
            .Message(1, new ProtoWriter().Varint(1, 10))
            .Varint(2, 3)
            .Message(1, new ProtoWriter().Varint(1, 20))
            .ToArray();

        Assert.True(MessageNavigator.Last(data, 1, out var inner));

        Assert.Equal(20ul, MessageNavigator.Varint(inner, 1));
    }

    [Fact]
    public void Last_AFieldOnAnotherWireType_IsNotTaken()
    {
        var data = new ProtoWriter().Varint(1, 5).ToArray();

        Assert.False(MessageNavigator.Last(data, 1, out _));
        Assert.True(MessageNavigator.Last(data, 1).IsEmpty);
    }

    [Fact]
    public void Varint_MissingOrTwice_IsZeroOrTheLast()
    {
        var data = new ProtoWriter().Varint(1, 4).Varint(1, 9).ToArray();

        Assert.Equal(9ul, MessageNavigator.Varint(data, 1));
        Assert.Equal(0ul, MessageNavigator.Varint(data, 2));
    }

    [Fact]
    public void Scalar_EachNumberType_ReadsItsWireType()
    {
        var data = new ProtoWriter()
            .Float(1, 1.5f)
            .Int32(2, -3)
            .Varint(3, 42)
            .ToArray();

        Assert.Equal(1.5, MessageNavigator.Scalar(data, 1, ProtoFieldType.Float));
        Assert.Equal(-3, MessageNavigator.Scalar(data, 2, ProtoFieldType.Int32));
        Assert.Equal(42, MessageNavigator.Scalar(data, 3, ProtoFieldType.UInt64));
        Assert.Equal(0, MessageNavigator.Scalar(data, 9, ProtoFieldType.Float));
    }

    [Fact]
    public void Scalar_AFloatOnTheWrongWireType_IsSkippedAndReadsAsMissing()
    {
        // Field 1 is length-delimited bytes, not a fixed32: a float of the schema sent otherwise.
        var data = new ProtoWriter().Bytes(1, BitConverter.GetBytes(1.5f)).ToArray();

        Assert.Equal(0, MessageNavigator.Scalar(data, 1, ProtoFieldType.Float));
    }

    [Fact]
    public void Text_AStringTwice_GivesTheLastAndAnEmptyOneIsNone()
    {
        var data = new ProtoWriter().String(1, "first").String(1, "last").String(2, "").ToArray();

        Assert.Equal("last", MessageNavigator.Text(data, 1));
        Assert.Null(MessageNavigator.Text(data, 2));
        Assert.Null(MessageNavigator.Text(data, 3));
    }
}
