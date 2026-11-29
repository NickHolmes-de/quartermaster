using Quartermaster.Game.Input;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Tests.Game.Telemetry.Grpc;
using static Quartermaster.Tests.Game.Telemetry.Protobuf.Descriptors;

namespace Quartermaster.Tests.Game.Telemetry;

public class TelemetryClientTests
{
    internal const string Package = "sc.game.telemetry.v1";

    [Fact]
    public async Task ListActionsAsync_ABuildThatListsActions_GivesEachNamedAction()
    {
        var response = new ProtoWriter()
            .Message(1, new ProtoWriter().String(1, "v_lights").String(2, "Lights"))
            .Message(1, new ProtoWriter().String(1, "v_invoke_ping").String(2, "Other").Bool(3, true).Varint(9, 1))
            .Message(1, new ProtoWriter().String(2, "No name"))
            .Varint(7, 3)
            .ToArray();
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body(response))));
        using var grpc = new GrpcClient(handler, FakeGrpc.Address);

        var actions = await new TelemetryClient(grpc, ActionsSchema()).ListActionsAsync(CancellationToken.None);

        Assert.Equal([new TriggerableAction("v_lights", "Lights", false), new TriggerableAction("v_invoke_ping", "Other", true)], actions);
        Assert.Equal("/sc.game.telemetry.v1.GameTelemetryService/ListTriggerableActions", Assert.Single(handler.Requests).Uri.AbsolutePath);
    }

    [Fact]
    public async Task ListActionsAsync_ABuildWithoutTheMethod_IsNullWithoutACall()
    {
        var handler = new FakeGrpcHandler((_, _) => throw new InvalidOperationException("No call was expected."));
        using var grpc = new GrpcClient(handler, FakeGrpc.Address);

        Assert.Null(await new TelemetryClient(grpc, TelemetrySchema()).ListActionsAsync(CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void HasStream_TheSchemaOfABuild_SaysWhetherItHasTheStream()
    {
        Assert.True(TelemetryClient.HasStream(TelemetrySchema()));
        Assert.False(TelemetryClient.HasStream(ProtoSchema.Empty));
    }

    [Fact]
    public async Task TriggerAsync_SendsTheActionsNameAndHold_AndGivesTheGamesAnswer()
    {
        var reply = new ProtoWriter().Varint(1, 3).String(2, "not now").ToArray();
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body(reply))));
        using var grpc = new GrpcClient(handler, FakeGrpc.Address);

        var answer = await new TelemetryClient(grpc, ActionsSchema()).TriggerAsync("v_invoke_ping", TimeSpan.FromMilliseconds(1200.4), CancellationToken.None);

        Assert.Equal(new TriggerAnswer(TriggerStatus.MapInactive, "MAP_INACTIVE"), answer);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("/sc.game.telemetry.v1.GameTelemetryService/TriggerGameAction", request.Uri.AbsolutePath);
        Assert.Equal(FakeGrpc.Body(new ProtoWriter().String(1, "v_invoke_ping").Varint(2, 1200).ToArray()), request.Body);
    }

    [Fact]
    public async Task TriggerAsync_WithNoHold_SendsOnlyTheName()
    {
        var handler = new FakeGrpcHandler((_, _) => Task.FromResult(FakeGrpc.Response(FakeGrpc.Body(new ProtoWriter().Varint(1, 1).ToArray()))));
        using var grpc = new GrpcClient(handler, FakeGrpc.Address);

        var answer = await new TelemetryClient(grpc, ActionsSchema()).TriggerAsync("v_lights", null, CancellationToken.None);

        Assert.True(answer.Taken);
        Assert.Equal(FakeGrpc.Body(new ProtoWriter().String(1, "v_lights").ToArray()), Assert.Single(handler.Requests).Body);
    }

    [Theory]
    [InlineData(1, (int)TriggerStatus.Ok, "OK", true)]
    [InlineData(7, (int)TriggerStatus.Filtered, "FILTERED", true)]
    [InlineData(3, (int)TriggerStatus.MapInactive, "MAP_INACTIVE", false)]
    [InlineData(5, (int)TriggerStatus.Failed, "FAILED", false)]
    [InlineData(4, (int)TriggerStatus.Other, "RATE_LIMITED", false)]
    [InlineData(0, (int)TriggerStatus.Other, "UNSPECIFIED", false)]
    [InlineData(42, (int)TriggerStatus.Other, "42", false)]
    public void DecodeAnswer_NamesEachStatus(int number, int status, string name, bool taken)
    {
        byte[] reply = number == 0 ? [] : new ProtoWriter().Varint(1, (ulong)number).ToArray();

        var answer = TelemetryClient.DecodeAnswer(ActionsSchema(), $"{Package}.TriggerGameActionResponse", reply);

        Assert.Equal(new TriggerAnswer((TriggerStatus)status, name), answer);
        Assert.Equal(taken, answer.Taken);
    }

    [Fact]
    public void HasActions_NeedsBothMethods()
    {
        Assert.True(TelemetryClient.HasActions(ActionsSchema()));
        Assert.False(TelemetryClient.HasActions(TelemetrySchema()));
    }

    /// <summary>
    /// A made-up <c>api.proto</c> with <c>ListTriggerableActions</c> and <c>TriggerGameAction</c>, as the 5.0
    /// definitions have them.
    /// </summary>
    internal static ProtoSchema ActionsSchema()
    {
        var api = FileDescriptor(
            "sc/game/telemetry/v1/api.proto",
            Package,
            messages:
            [
                Message("ListTriggerableActionsRequest", []),
                Message(
                    "TriggerableAction",
                    [
                        Field("action_name", 1, ProtoFieldType.TypeString),
                        Field("category", 2, ProtoFieldType.TypeString),
                        Field("holdable", 3, ProtoFieldType.TypeBool),
                    ]),
                Message("ListTriggerableActionsResponse", [Field("actions", 1, ProtoFieldType.TypeMessage, $".{Package}.TriggerableAction", repeated: true)]),
                Message("TriggerGameActionRequest", [Field("action_name", 1, ProtoFieldType.TypeString), Field("hold_ms", 2, ProtoFieldType.TypeUInt32)]),
                Message(
                    "TriggerGameActionResponse",
                    [Field("status", 1, ProtoFieldType.TypeEnum, $".{Package}.TriggerGameActionStatus"), Field("message", 2, ProtoFieldType.TypeString)]),
            ],
            enums:
            [
                Enum(
                    "TriggerGameActionStatus",
                    ("TRIGGER_GAME_ACTION_STATUS_UNSPECIFIED", 0),
                    ("TRIGGER_GAME_ACTION_STATUS_OK", 1),
                    ("TRIGGER_GAME_ACTION_STATUS_UNKNOWN_ACTION", 2),
                    ("TRIGGER_GAME_ACTION_STATUS_MAP_INACTIVE", 3),
                    ("TRIGGER_GAME_ACTION_STATUS_RATE_LIMITED", 4),
                    ("TRIGGER_GAME_ACTION_STATUS_FAILED", 5),
                    ("TRIGGER_GAME_ACTION_STATUS_HOLD_NOT_ALLOWED", 6),
                    ("TRIGGER_GAME_ACTION_STATUS_FILTERED", 7)),
            ],
            services:
            [
                Service(
                    "GameTelemetryService",
                    ("ListTriggerableActions", $".{Package}.ListTriggerableActionsRequest", $".{Package}.ListTriggerableActionsResponse", false),
                    ("TriggerGameAction", $".{Package}.TriggerGameActionRequest", $".{Package}.TriggerGameActionResponse", false)),
            ]);
        return new ProtoSchema([DescriptorDecoder.DecodeFile(api)]);
    }
}
