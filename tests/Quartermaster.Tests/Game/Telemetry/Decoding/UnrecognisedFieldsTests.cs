using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry.Decoding;

public class UnrecognisedFieldsTests
{
    [Fact]
    public void Count_AFieldTheSchemaLacksAndAWrongWireType_AreCountedAtAnyDepth()
    {
        var frame = new ProtoWriter()
            .Message(3, new ProtoWriter().String(1, "Ship_123").Int32(2, 3).Bytes(7, BitConverter.GetBytes(1.5f)).Varint(99, 1))
            .Message(4, new ProtoWriter().Message(4, new ProtoWriter().Bool(2, true)))
            .Varint(9, 5)
            .ToArray();

        // vehicle.speed on the wire as bytes, vehicle's field 99, and the frame's field 9.
        Assert.Equal(3, UnrecognisedFields.Count(TelemetrySchema(), TelemetryClient.FrameMessage, frame));
    }

    [Fact]
    public void Count_AFrameOfKnownFields_IsNone() =>
        Assert.Equal(0, UnrecognisedFields.Count(Frames.Schema, TelemetryClient.FrameMessage, Frames.Play(balance: 1, hydrogen: 0.5f, contract: ("A", "B", 1, 2))));
}
