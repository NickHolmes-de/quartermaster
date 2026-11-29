using Quartermaster.Game.Telemetry.Protobuf;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry.Protobuf;

public class DescriptorDecoderTests
{
    [Fact]
    public void DecodeFile_AFile_GivesItsNamePackageAndImports()
    {
        var (_, api) = TelemetryFiles();

        var file = DescriptorDecoder.DecodeFile(api);

        Assert.Equal("sc/game/telemetry/v1/api.proto", file.Name);
        Assert.Equal("sc.game.telemetry.v1", file.Package);
        Assert.Equal(["sc/game/telemetry/v1/types.proto"], file.Dependencies);
    }

    [Fact]
    public void DecodeFile_NestedMessagesAndEnums_AreListedByFullName()
    {
        var (types, _) = TelemetryFiles();

        var file = DescriptorDecoder.DecodeFile(types);

        Assert.Equal(
            ["sc.game.telemetry.v1.VehicleState", "sc.game.telemetry.v1.WeaponsFrame", "sc.game.telemetry.v1.WeaponsFrame.Weapon"],
            file.Messages.Select(message => message.FullName));
        var deployment = Assert.Single(file.Enums);
        Assert.Equal("sc.game.telemetry.v1.VehicleState.Deployment", deployment.FullName);
        Assert.Equal("DEPLOYMENT_DEPLOYED", deployment.Name(3));
        Assert.Equal(1, deployment.Number("DEPLOYMENT_RETRACTED"));
        Assert.Null(deployment.Name(2));
    }

    [Fact]
    public void DecodeFile_AField_GivesItsNumberTypeAndTypeNameWithoutTheDot()
    {
        var (types, _) = TelemetryFiles();

        var file = DescriptorDecoder.DecodeFile(types);

        var gear = file.Messages[0].Field("gear");
        Assert.Equal(new ProtoField("gear", 2, ProtoFieldType.TypeEnum, false, "sc.game.telemetry.v1.VehicleState.Deployment"), gear);
        var weapons = file.Messages[1].Field("weapons");
        Assert.True(weapons?.Repeated);
        Assert.Equal(file.Messages[0].Field(7), file.Messages[0].Field("speed"));
    }

    [Fact]
    public void DecodeFile_AService_GivesItsMethodsAndWhetherTheyStream()
    {
        var (_, api) = TelemetryFiles();

        var service = Assert.Single(DescriptorDecoder.DecodeFile(api).Services);

        Assert.Equal("sc.game.telemetry.v1.GameTelemetryService", service.FullName);
        Assert.Equal(
            new ProtoMethod("TelemetryStream", "sc.game.telemetry.v1.TelemetryStreamRequest", "sc.game.telemetry.v1.TelemetryStreamResponse", false, true),
            service.Method("TelemetryStream"));
        Assert.False(service.Method("TriggerGameAction")?.ServerStreaming);
        Assert.Null(service.Method("ListTriggerableActions"));
    }

    [Fact]
    public void DecodeFile_NoName_Throws()
    {
        var bytes = new ProtoWriter().String(2, "sc.game.telemetry.v1").ToArray();

        Assert.Throws<InvalidDataException>(() => DescriptorDecoder.DecodeFile(bytes));
    }

    [Fact]
    public void DecodeFile_AFieldWithNoNumber_Throws()
    {
        var field = new ProtoWriter().String(1, "gear").Varint(5, (ulong)ProtoFieldType.TypeEnum);
        var bytes = FileDescriptor("x.proto", "p", messages: [new ProtoWriter().String(1, "M").Message(2, field)]);

        Assert.Throws<InvalidDataException>(() => DescriptorDecoder.DecodeFile(bytes));
    }

    [Fact]
    public void DecodeFile_AnUnknownSyntax_Throws()
    {
        var bytes = new ProtoWriter().String(1, "x.proto").String(12, "\u0001garbage").ToArray();

        Assert.Throws<InvalidDataException>(() => DescriptorDecoder.DecodeFile(bytes));
    }

    [Fact]
    public void EncodeSet_TheFiles_DecodeAgainAsASet()
    {
        var (types, api) = TelemetryFiles();

        var set = DescriptorDecoder.EncodeSet([types, api]);

        Assert.Equal([types, api], DescriptorDecoder.SplitSet(set));
        Assert.Equal(["sc/game/telemetry/v1/types.proto", "sc/game/telemetry/v1/api.proto"], DescriptorDecoder.DecodeSet(set).Select(file => file.Name));
    }

    [Fact]
    public void FileFieldEnds_ADescriptorFollowedByZeros_EndsAtItsLastField()
    {
        var (types, _) = TelemetryFiles();

        var ends = DescriptorDecoder.FileFieldEnds([.. types, 0, 0, 0, 0x10, 0x99]);

        Assert.Equal(types.Length, ends[^1]);
    }

    [Fact]
    public void FileFieldEnds_AFieldOfLowerNumberAfter_IsNotPartOfTheFile()
    {
        var (types, _) = TelemetryFiles();
        var after = new ProtoWriter().String(1, "next.proto").ToArray();

        var ends = DescriptorDecoder.FileFieldEnds([.. types, .. after]);

        Assert.Equal(types.Length, ends[^1]);
    }

    [Fact]
    public void FileFieldEnds_DataThatDoesNotStartWithAName_IsEmpty()
    {
        var bytes = new ProtoWriter().String(2, "sc.game.telemetry.v1").String(1, "x.proto").ToArray();

        Assert.Empty(DescriptorDecoder.FileFieldEnds(bytes));
    }
}
