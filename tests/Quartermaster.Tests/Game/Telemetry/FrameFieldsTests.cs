using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

public class FrameFieldsTests
{
    [Fact]
    public void Read_AMadeUpFrame_GivesEachPathWithItsTypeAndValue()
    {
        var frame = new ProtoWriter()
            .Message(3, new ProtoWriter().String(1, "Ship_123").Int32(2, 3).Bytes(7, BitConverter.GetBytes(1.5f)))
            .Message(4, new ProtoWriter().Message(4, new ProtoWriter().Bool(2, true)).Message(4, new ProtoWriter()))
            .Varint(9, 5)
            .ToArray();

        var values = FrameFields.Read(TelemetrySchema(), TelemetryClient.FrameMessage, frame);

        Assert.Equal(
            [
                "vehicle | message VehicleState | present",
                "vehicle.name | string | Ship_123",
                "vehicle.gear | enum Deployment | DEPLOYMENT_DEPLOYED",
                "vehicle.speed | float, on the wire as LengthDelimited | 4 bytes",
                "weapons | message WeaponsFrame | present",
                "weapons.weapons[0] | message Weapon | present",
                "weapons.weapons[0].is_powered | bool | true",
                "weapons.weapons[1] | message Weapon | present",
                "#9 | unknown Varint | 5",
            ],
            values.Select(value => $"{value.Path} | {value.Type} | {value.Value}"));
    }

    [Fact]
    public void Unrecognised_AFieldTheSchemaLacksAndAWrongWireType_AreCountedAtAnyDepth()
    {
        var frame = new ProtoWriter()
            .Message(3, new ProtoWriter().String(1, "Ship_123").Int32(2, 3).Bytes(7, BitConverter.GetBytes(1.5f)).Varint(99, 1))
            .Message(4, new ProtoWriter().Message(4, new ProtoWriter().Bool(2, true)))
            .Varint(9, 5)
            .ToArray();

        // vehicle.speed on the wire as bytes, vehicle's field 99, and the frame's field 9.
        Assert.Equal(3, FrameFields.Unrecognised(TelemetrySchema(), TelemetryClient.FrameMessage, frame));
    }

    [Fact]
    public void Unrecognised_AFrameOfKnownFields_IsNone() =>
        Assert.Equal(0, FrameFields.Unrecognised(Frames.Schema, TelemetryClient.FrameMessage, Frames.Play(balance: 1, hydrogen: 0.5f, contract: ("A", "B", 1, 2))));

    [Fact]
    public void Read_AFloatAndAnEnumValueTheSchemaLacks_GiveTheirNumbers()
    {
        // speed = 7 is a float: its tag (7 << 3 | 5), then four bytes, written by hand. In space altitude
        // reads FLT_MAX, so it is the value here.
        var speed = new byte[5];
        speed[0] = (7 << 3) | 5;
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(speed.AsSpan(1), float.MaxValue);
        byte[] vehicle = [.. new ProtoWriter().Int32(2, 7).ToArray(), .. speed];

        var values = FrameFields.Read(TelemetrySchema(), TelemetryClient.FrameMessage, new ProtoWriter().Bytes(3, vehicle).ToArray());

        Assert.Equal(["present", "7", "3.4028235E+38"], values.Select(value => value.Value));
        Assert.Equal([FieldKind.Message, FieldKind.Enum, FieldKind.Number], values.Select(value => value.Kind));
    }

    [Fact]
    public void Read_AnEmptySchema_GivesEveryFieldByNumber()
    {
        var frame = new ProtoWriter().Message(3, new ProtoWriter().Int32(2, 1)).Message(3, new ProtoWriter()).ToArray();

        var values = FrameFields.Read(ProtoSchema.Empty, TelemetryClient.FrameMessage, frame);

        Assert.Equal(["#3", "#3[1]"], values.Select(value => value.Path));
        Assert.All(values, value => Assert.Equal(FieldKind.Unknown, value.Kind));
    }
}
