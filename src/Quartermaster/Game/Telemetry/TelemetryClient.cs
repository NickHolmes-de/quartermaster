using System.Globalization;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Protobuf;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// The telemetry service's methods, called through a <see cref="GrpcClient"/> with the schema of the
/// running build. The requests are empty messages; a response is decoded
/// by the field names of the schema, so that a renumbered field still reads (ADR 0004).
/// </summary>
internal sealed class TelemetryClient
{
    public const string StreamMethod = "TelemetryStream";
    public const string ListActionsMethod = "ListTriggerableActions";
    public const string TriggerMethod = "TriggerGameAction";

    /// <summary>The prefix of each value of <c>TriggerGameActionStatus</c>, left out of a status's name.</summary>
    private const string StatusPrefix = "TRIGGER_GAME_ACTION_STATUS_";

    /// <summary>The frame's message.</summary>
    public const string FrameMessage = TelemetryDefinitions.Package + ".TelemetryStreamResponse";

    private readonly GrpcClient _grpc;
    private readonly ProtoSchema _schema;

    public TelemetryClient(GrpcClient grpc, ProtoSchema schema)
    {
        _grpc = grpc;
        _schema = schema;
    }

    /// <summary>Whether the schema has the stream; without it the service is not called.</summary>
    public static bool HasStream(ProtoSchema schema) => Method(schema, StreamMethod) is not null;

    /// <summary>Whether the schema has both methods for actions: the list, and the one that runs an action.</summary>
    public static bool HasActions(ProtoSchema schema) =>
        Method(schema, ListActionsMethod) is not null && Method(schema, TriggerMethod) is not null;

    /// <summary>
    /// The frames, each a <c>TelemetryStreamResponse</c>, as the game sends them, each valid only until the
    /// enumeration moves on (<see cref="GrpcClient.ServerStreamAsync"/>).
    /// </summary>
    /// <param name="answered">Called when the service answers, before its first frame.</param>
    public IAsyncEnumerable<ReadOnlyMemory<byte>> StreamAsync(Action? answered, CancellationToken cancellationToken) =>
        _grpc.ServerStreamAsync(GrpcClient.MethodPath(TelemetryDefinitions.ServiceName, StreamMethod), ReadOnlyMemory<byte>.Empty, answered, cancellationToken);

    /// <summary>
    /// The actions the build takes; null without a call when the schema has no
    /// <c>ListTriggerableActions</c>, as on 4.10 LIVE. An action missing its name is left out.
    /// </summary>
    public async Task<IReadOnlyList<TriggerableAction>?> ListActionsAsync(CancellationToken cancellationToken)
    {
        if (Method(_schema, ListActionsMethod) is not { } method)
        {
            return null;
        }

        var response = await _grpc.UnaryAsync(GrpcClient.MethodPath(TelemetryDefinitions.ServiceName, ListActionsMethod), ReadOnlyMemory<byte>.Empty, cancellationToken);
        return DecodeActions(_schema, method.OutputType, response);
    }

    /// <summary>
    /// Runs one action with <c>TriggerGameAction</c>, and gives the game's answer, the reply's <c>status</c>.
    /// The request's fields are found by name: <c>action_name</c>, and
    /// <c>hold_ms</c> when <paramref name="hold"/> is given, in whole milliseconds.
    /// </summary>
    /// <exception cref="InvalidOperationException">The schema has no <c>TriggerGameAction</c>.</exception>
    public async Task<TriggerAnswer> TriggerAsync(string action, TimeSpan? hold, CancellationToken cancellationToken)
    {
        if (Method(_schema, TriggerMethod) is not { } method)
        {
            throw new InvalidOperationException($"The build's definitions have no {TriggerMethod}.");
        }

        var request = _schema.Message(method.InputType);
        var writer = new ProtoWriter();
        if (request?.Field("action_name") is { } name)
        {
            writer.String(name.Number, action);
        }

        if (hold is { } time && request?.Field("hold_ms") is { } holdMs)
        {
            writer.Varint(holdMs.Number, (ulong)Math.Clamp(Math.Round(time.TotalMilliseconds), 0, uint.MaxValue));
        }

        var response = await _grpc.UnaryAsync(GrpcClient.MethodPath(TelemetryDefinitions.ServiceName, TriggerMethod), writer.ToArray(), cancellationToken);
        return DecodeAnswer(_schema, method.OutputType, response);
    }

    /// <summary>
    /// The status of a <c>TriggerGameActionResponse</c>, named by its enum value without
    /// <c>TRIGGER_GAME_ACTION_STATUS_</c>. A missing status is its first value, <c>UNSPECIFIED</c>; a value
    /// the enum lacks is named by its number. Its <c>message</c> is not read, so that no text of the game's
    /// reaches the log.
    /// </summary>
    internal static TriggerAnswer DecodeAnswer(ProtoSchema schema, string responseType, ReadOnlySpan<byte> response)
    {
        var field = schema.Message(responseType)?.Field("status");
        var number = 0;
        var reader = new ProtoReader(response);
        while (reader.TryReadTag(out var tag, out var wireType))
        {
            if (field is not null && tag == field.Number && wireType == WireType.Varint)
            {
                number = reader.ReadInt32();
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        var name = (field?.TypeName is { } type ? schema.Enum(type)?.Name(number) : null)
            ?? number.ToString(CultureInfo.InvariantCulture);
        name = name.StartsWith(StatusPrefix, StringComparison.Ordinal) ? name[StatusPrefix.Length..] : name;
        var status = name switch
        {
            "OK" => TriggerStatus.Ok,
            "FILTERED" => TriggerStatus.Filtered,
            "MAP_INACTIVE" => TriggerStatus.MapInactive,
            "FAILED" => TriggerStatus.Failed,
            _ => TriggerStatus.Other,
        };
        return new TriggerAnswer(status, name);
    }

    /// <summary>
    /// The actions in a <c>ListTriggerableActionsResponse</c>: its <c>actions</c>, each with
    /// <c>action_name</c>, <c>category</c> and <c>holdable</c>. A field the schema lacks reads as empty.
    /// </summary>
    internal static List<TriggerableAction> DecodeActions(ProtoSchema schema, string responseType, ReadOnlySpan<byte> response)
    {
        var actions = new List<TriggerableAction>();
        if (schema.Message(responseType)?.Field("actions") is not { TypeName: { } actionType } list
            || schema.Message(actionType) is not { } action)
        {
            return actions;
        }

        var nameNumber = action.Field("action_name")?.Number;
        var categoryNumber = action.Field("category")?.Number;
        var holdableNumber = action.Field("holdable")?.Number;
        var reader = new ProtoReader(response);
        while (reader.TryReadTag(out var number, out var wireType))
        {
            if (number != list.Number || wireType != WireType.LengthDelimited)
            {
                reader.Skip(wireType);
                continue;
            }

            var item = new ProtoReader(reader.ReadBytes());
            string? name = null;
            var category = "";
            var holdable = false;
            while (item.TryReadTag(out var field, out var type))
            {
                if (field == nameNumber && type == WireType.LengthDelimited)
                {
                    name = item.ReadString();
                }
                else if (field == categoryNumber && type == WireType.LengthDelimited)
                {
                    category = item.ReadString();
                }
                else if (field == holdableNumber && type == WireType.Varint)
                {
                    holdable = item.ReadBool();
                }
                else
                {
                    item.Skip(type);
                }
            }

            if (!string.IsNullOrEmpty(name))
            {
                actions.Add(new TriggerableAction(name, category, holdable));
            }
        }

        return actions;
    }

    private static ProtoMethod? Method(ProtoSchema schema, string name) =>
        schema.Service(TelemetryDefinitions.ServiceName)?.Method(name);
}

/// <summary>An action the service takes, as <c>ListTriggerableActions</c> lists it.</summary>
/// <param name="Name">The action's name, as in <c>actionmaps.xml</c>.</param>
/// <param name="Holdable">Whether it takes <c>hold_ms</c>.</param>
internal sealed record TriggerableAction(string Name, string Category, bool Holdable);

/// <summary>The game's answer to <c>TriggerGameAction</c>.</summary>
/// <param name="Name">The status's name, such as <c>MAP_INACTIVE</c>, for the log.</param>
internal sealed record TriggerAnswer(TriggerStatus Status, string Name)
{
    /// <summary>Whether the game took the action: <c>OK</c>, or <c>FILTERED</c>, taken but blocked now.</summary>
    public bool Taken => Status is TriggerStatus.Ok or TriggerStatus.Filtered;
}

/// <summary>The statuses of <c>TriggerGameActionStatus</c> the app tells apart.</summary>
internal enum TriggerStatus
{
    /// <summary>Any other: unspecified, or one not yet seen, such as <c>RATE_LIMITED</c>.</summary>
    Other,

    Ok,

    Filtered,

    MapInactive,

    Failed,
}
