using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Tests.Game.Telemetry.Protobuf;

/// <summary>
/// Writes made-up <c>FileDescriptorProto</c>s as <c>protoc</c> writes them, fields in ascending order, so
/// that the tests never use the game's own definitions.
/// </summary>
internal static class Descriptors
{
    /// <summary>A file, its fields written in the order of their numbers, with <c>syntax = "proto3"</c> last.</summary>
    public static byte[] FileDescriptor(
        string name,
        string package,
        IEnumerable<string>? dependencies = null,
        IEnumerable<ProtoWriter>? messages = null,
        IEnumerable<ProtoWriter>? enums = null,
        IEnumerable<ProtoWriter>? services = null)
    {
        var file = new ProtoWriter().String(1, name).String(2, package);
        foreach (var dependency in dependencies ?? [])
        {
            file.String(3, dependency);
        }

        foreach (var message in messages ?? [])
        {
            file.Message(4, message);
        }

        foreach (var protoEnum in enums ?? [])
        {
            file.Message(5, protoEnum);
        }

        foreach (var service in services ?? [])
        {
            file.Message(6, service);
        }

        // Options, which the decoder skips: java_package = "x".
        file.Message(8, new ProtoWriter().String(1, "x"));
        return file.String(12, "proto3").ToArray();
    }

    /// <summary>A message with its fields, nested messages and nested enums.</summary>
    public static ProtoWriter Message(string name, IEnumerable<ProtoWriter> fields, IEnumerable<ProtoWriter>? nested = null, IEnumerable<ProtoWriter>? enums = null)
    {
        var message = new ProtoWriter().String(1, name);
        foreach (var field in fields)
        {
            message.Message(2, field);
        }

        foreach (var type in nested ?? [])
        {
            message.Message(3, type);
        }

        foreach (var protoEnum in enums ?? [])
        {
            message.Message(4, protoEnum);
        }

        return message;
    }

    /// <summary>A field; a type name starts with a dot, as protoc writes it.</summary>
    public static ProtoWriter Field(string name, int number, ProtoFieldType type, string? typeName = null, bool repeated = false)
    {
        var field = new ProtoWriter()
            .String(1, name)
            .Varint(3, (ulong)number)
            .Varint(4, repeated ? 3UL : 1UL)
            .Varint(5, (ulong)type);
        if (typeName is not null)
        {
            field.String(6, typeName);
        }

        // json_name, which the decoder skips.
        return field.String(10, name);
    }

    /// <summary>An enum and its values.</summary>
    public static ProtoWriter Enum(string name, params (string Name, int Number)[] values)
    {
        var protoEnum = new ProtoWriter().String(1, name);
        foreach (var (valueName, number) in values)
        {
            protoEnum.Message(2, new ProtoWriter().String(1, valueName).Int32(2, number));
        }

        return protoEnum;
    }

    /// <summary>A service and its methods: name, request, response, and whether the server streams.</summary>
    public static ProtoWriter Service(string name, params (string Name, string Input, string Output, bool ServerStreaming)[] methods)
    {
        var service = new ProtoWriter().String(1, name);
        foreach (var (methodName, input, output, serverStreaming) in methods)
        {
            var method = new ProtoWriter().String(1, methodName).String(2, input).String(3, output);
            if (serverStreaming)
            {
                method.Bool(6, true);
            }

            service.Message(2, method);
        }

        return service;
    }

    /// <summary>The schema of <see cref="TelemetryFiles"/>, decoded.</summary>
    public static ProtoSchema TelemetrySchema(int gearNumber = 2)
    {
        var (types, api) = TelemetryFiles(gearNumber);
        return new ProtoSchema([DescriptorDecoder.DecodeFile(types), DescriptorDecoder.DecodeFile(api)]);
    }

    /// <summary>
    /// A made-up pair of telemetry files: <c>types.proto</c> with a vehicle whose landing gear is the field
    /// <paramref name="gearNumber"/>, and <c>api.proto</c> with a service of a stream and one unary method.
    /// </summary>
    public static (byte[] Types, byte[] Api) TelemetryFiles(int gearNumber = 2)
    {
        var types = FileDescriptor(
            "sc/game/telemetry/v1/types.proto",
            "sc.game.telemetry.v1",
            messages:
            [
                Message(
                    "VehicleState",
                    [
                        Field("name", 1, ProtoFieldType.TypeString),
                        Field("gear", gearNumber, ProtoFieldType.TypeEnum, ".sc.game.telemetry.v1.VehicleState.Deployment"),
                        Field("speed", 7, ProtoFieldType.TypeFloat),
                    ],
                    enums: [Enum("Deployment", ("DEPLOYMENT_UNSPECIFIED", 0), ("DEPLOYMENT_RETRACTED", 1), ("DEPLOYMENT_DEPLOYED", 3))]),
                Message(
                    "WeaponsFrame",
                    [Field("weapons", 4, ProtoFieldType.TypeMessage, ".sc.game.telemetry.v1.WeaponsFrame.Weapon", repeated: true)],
                    nested: [Message("Weapon", [Field("is_powered", 2, ProtoFieldType.TypeBool)])]),
            ]);
        var api = FileDescriptor(
            "sc/game/telemetry/v1/api.proto",
            "sc.game.telemetry.v1",
            dependencies: ["sc/game/telemetry/v1/types.proto"],
            messages:
            [
                Message("TelemetryStreamRequest", []),
                Message(
                    "TelemetryStreamResponse",
                    [
                        Field("vehicle", 3, ProtoFieldType.TypeMessage, ".sc.game.telemetry.v1.VehicleState"),
                        Field("weapons", 4, ProtoFieldType.TypeMessage, ".sc.game.telemetry.v1.WeaponsFrame"),
                    ]),
                Message("TriggerGameActionRequest", [Field("action_name", 1, ProtoFieldType.TypeString), Field("hold_ms", 2, ProtoFieldType.TypeUInt32)]),
            ],
            services:
            [
                Service(
                    "GameTelemetryService",
                    ("TelemetryStream", ".sc.game.telemetry.v1.TelemetryStreamRequest", ".sc.game.telemetry.v1.TelemetryStreamResponse", true),
                    ("TriggerGameAction", ".sc.game.telemetry.v1.TriggerGameActionRequest", ".sc.game.telemetry.v1.TelemetryStreamRequest", false)),
            ]);
        return (types, api);
    }
}
