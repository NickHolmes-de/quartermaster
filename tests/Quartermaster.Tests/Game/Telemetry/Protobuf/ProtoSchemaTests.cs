using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry.Protobuf;

public class ProtoSchemaTests
{
    private const string Response = "sc.game.telemetry.v1.TelemetryStreamResponse";

    [Theory]
    [InlineData(ProtoFieldType.TypeDouble, "double")]
    [InlineData(ProtoFieldType.TypeUInt64, "uint64")]
    [InlineData(ProtoFieldType.TypeSFixed32, "sfixed32")]
    [InlineData(ProtoFieldType.TypeMessage, "message")]
    [InlineData(ProtoFieldType.Unknown, "unknown")]
    public void Keyword_AType_IsAsAProtoFileWritesIt(ProtoFieldType type, string keyword) =>
        Assert.Equal(keyword, ProtoFieldTypes.Keyword(type));

    [Fact]
    public void FieldPath_APathThroughMessages_GivesEachField()
    {
        var path = Schema().FieldPath(Response, "vehicle.gear");

        Assert.NotNull(path);
        Assert.Equal(["vehicle", "gear"], path.Select(field => field.Name));
        Assert.Equal([3, 2], path.Select(field => field.Number));
    }

    [Fact]
    public void FieldPath_APathIntoARepeatedMessage_GivesEachField()
    {
        var path = Schema().FieldPath(Response, "weapons.weapons.is_powered");

        Assert.Equal([4, 4, 2], path?.Select(field => field.Number));
    }

    [Theory]
    [InlineData(Response, "vehicle.landing_gear")] // A missing field.
    [InlineData(Response, "vehicle.gear.state")] // A field that is no message.
    [InlineData("sc.game.telemetry.v1.Missing", "vehicle")] // A missing message.
    public void FieldPath_SomethingMissing_IsNull(string message, string path)
    {
        Assert.Null(Schema().FieldPath(message, path));
    }

    [Fact]
    public void FieldPath_AFieldWhoseTypeIsMissing_EndsThere()
    {
        var file = FileDescriptor("a.proto", "p", messages: [Message("M", [Field("other", 1, ProtoFieldType.TypeMessage, ".q.Gone")])]);
        var schema = new ProtoSchema([DescriptorDecoder.DecodeFile(file)]);

        Assert.NotNull(schema.FieldPath("p.M", "other"));
        Assert.Null(schema.FieldPath("p.M", "other.value"));
    }

    [Fact]
    public void Field_ARenumberedField_HasTheNumberOfItsOwnBuild()
    {
        var before = Schema(gearNumber: 2).Message("sc.game.telemetry.v1.VehicleState");
        var after = Schema(gearNumber: 5).Message("sc.game.telemetry.v1.VehicleState");

        Assert.Equal(2, before?.Field("gear")?.Number);
        Assert.Equal(5, after?.Field("gear")?.Number);
        Assert.Equal("gear", after?.Field(5)?.Name);
        Assert.Null(after?.Field(2));
    }

    [Fact]
    public void Lookups_AcrossFiles_FindMessagesEnumsAndServices()
    {
        var schema = Schema();

        Assert.NotNull(schema.Message(Response));
        Assert.NotNull(schema.Message("sc.game.telemetry.v1.WeaponsFrame.Weapon"));
        Assert.NotNull(schema.Enum("sc.game.telemetry.v1.VehicleState.Deployment"));
        Assert.NotNull(schema.Service("sc.game.telemetry.v1.GameTelemetryService"));
        Assert.Null(schema.Service("sc.game.telemetry.v1.Other"));
        Assert.Null(schema.Enum("sc.game.telemetry.v1.Missing"));
    }

    [Fact]
    public void Empty_EverythingIsMissing()
    {
        Assert.True(ProtoSchema.Empty.IsEmpty);
        Assert.Null(ProtoSchema.Empty.Message(Response));
        Assert.Null(ProtoSchema.Empty.FieldPath(Response, "vehicle.gear"));
    }

    private static ProtoSchema Schema(int gearNumber = 2)
    {
        var (types, api) = TelemetryFiles(gearNumber);
        return new ProtoSchema([DescriptorDecoder.DecodeFile(types), DescriptorDecoder.DecodeFile(api)]);
    }
}
