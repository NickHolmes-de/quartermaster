namespace Mags.Game.Telemetry.Protobuf;

/// <summary>
/// The messages, enums and services of a set of decoded <c>.proto</c> files, looked up by their full name
/// (<c>sc.game.telemetry.v1.TelemetryStreamResponse</c>) and by field name. A message, field, enum or
/// service the files lack is missing, given as null, never an error, so that a patch that removes one
/// costs only the signal that needed it (ADR 0004, docs/game.md "The Game-State Layer").
/// </summary>
public sealed class ProtoSchema
{
    private readonly Dictionary<string, ProtoMessage> _messages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProtoEnumType> _enums = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProtoService> _services = new(StringComparer.Ordinal);

    public ProtoSchema(IEnumerable<ProtoFile> files)
    {
        Files = [.. files];
        foreach (var file in Files)
        {
            foreach (var message in file.Messages)
            {
                _messages.TryAdd(message.FullName, message);
            }

            foreach (var protoEnum in file.Enums)
            {
                _enums.TryAdd(protoEnum.FullName, protoEnum);
            }

            foreach (var service in file.Services)
            {
                _services.TryAdd(service.FullName, service);
            }
        }
    }

    /// <summary>A schema of no files, in which everything is missing.</summary>
    public static ProtoSchema Empty { get; } = new([]);

    /// <summary>The files, in the order given.</summary>
    public IReadOnlyList<ProtoFile> Files { get; }

    /// <summary>Whether the schema holds no file.</summary>
    public bool IsEmpty => Files.Count == 0;

    /// <summary>The message of that full name; null when missing.</summary>
    public ProtoMessage? Message(string fullName) => _messages.GetValueOrDefault(fullName);

    /// <summary>The enum of that full name; null when missing.</summary>
    public ProtoEnumType? Enum(string fullName) => _enums.GetValueOrDefault(fullName);

    /// <summary>The service of that full name; null when missing.</summary>
    public ProtoService? Service(string fullName) => _services.GetValueOrDefault(fullName);

    /// <summary>
    /// The fields a dotted path names from a message, such as <c>vehicle.state.flight.state.gear</c> from
    /// <c>sc.game.telemetry.v1.TelemetryStreamResponse</c>, the first field first; null when the message, a
    /// field on the way, or a message a field refers to is missing, or when a field before the last is not
    /// a message.
    /// </summary>
    public IReadOnlyList<ProtoField>? FieldPath(string messageFullName, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var message = Message(messageFullName);
        var fields = new List<ProtoField>(path.AsSpan().Count('.') + 1);
        foreach (var range in path.AsSpan().Split('.'))
        {
            if (message?.Field(path.AsSpan(range)) is not { } field)
            {
                return null;
            }

            fields.Add(field);
            message = field.Type == ProtoFieldType.TypeMessage &&field.TypeName is { } typeName ? Message(typeName) : null;
        }

        return fields;
    }
}
