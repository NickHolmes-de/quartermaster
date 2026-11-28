namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// The messages, enums and services of a set of decoded <c>.proto</c> files, looked up by their full name
/// (<c>sc.game.telemetry.v1.TelemetryStreamResponse</c>) and by field name. A message, field, enum or
/// service the files lack is missing, given as null, never an error, so that a patch that removes one
/// costs only the signal that needed it (ADR 0003, ADR 0004).
/// </summary>
internal sealed class ProtoSchema
{
    private readonly Dictionary<string, ProtoMessage> _messages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProtoEnum> _enums = new(StringComparer.Ordinal);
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
    public ProtoEnum? Enum(string fullName) => _enums.GetValueOrDefault(fullName);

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
        var message = Message(messageFullName);
        var names = path.Split('.');
        var fields = new List<ProtoField>(names.Length);
        foreach (var name in names)
        {
            if (message?.Field(name) is not { } field)
            {
                return null;
            }

            fields.Add(field);
            message = field.Type == ProtoFieldType.Message && field.TypeName is { } typeName ? Message(typeName) : null;
        }

        return fields;
    }
}

/// <summary>One decoded <c>.proto</c> file, with its nested messages and enums listed flat by full name.</summary>
/// <param name="Name">Its path, such as <c>sc/game/telemetry/v1/api.proto</c>.</param>
/// <param name="Package">Its package, such as <c>sc.game.telemetry.v1</c>; empty when it has none.</param>
/// <param name="Dependencies">The paths of the files it imports.</param>
internal sealed record ProtoFile(
    string Name,
    string Package,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<ProtoMessage> Messages,
    IReadOnlyList<ProtoEnum> Enums,
    IReadOnlyList<ProtoService> Services);

/// <summary>A message type and its fields.</summary>
internal sealed class ProtoMessage
{
    private readonly Dictionary<string, ProtoField> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<int, ProtoField> _byNumber = [];

    public ProtoMessage(string fullName, IEnumerable<ProtoField> fields)
    {
        FullName = fullName;
        Fields = [.. fields];
        foreach (var field in Fields)
        {
            _byName.TryAdd(field.Name, field);
            _byNumber.TryAdd(field.Number, field);
        }
    }

    /// <summary>Its full name, such as <c>sc.game.telemetry.v1.TelemetryStreamResponse</c>.</summary>
    public string FullName { get; }

    /// <summary>Its fields, in the order the file declares them.</summary>
    public IReadOnlyList<ProtoField> Fields { get; }

    /// <summary>The field of that name; null when missing.</summary>
    public ProtoField? Field(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The field of that number, for decoding a frame; null when missing.</summary>
    public ProtoField? Field(int number) => _byNumber.GetValueOrDefault(number);
}

/// <summary>A field of a message.</summary>
/// <param name="Name">Its name in the <c>.proto</c> file, such as <c>landing_gear</c>.</param>
/// <param name="Number">Its field number on the wire.</param>
/// <param name="Repeated">Whether it is a list, maps included.</param>
/// <param name="TypeName">For a message or enum field, the full name of its type, without the leading dot.</param>
internal sealed record ProtoField(string Name, int Number, ProtoFieldType Type, bool Repeated, string? TypeName);

/// <summary>A field's type, numbered as <c>FieldDescriptorProto.Type</c> numbers them.</summary>
internal enum ProtoFieldType
{
    Unknown = 0,
    Double = 1,
    Float = 2,
    Int64 = 3,
    UInt64 = 4,
    Int32 = 5,
    Fixed64 = 6,
    Fixed32 = 7,
    Bool = 8,
    String = 9,
    Group = 10,
    Message = 11,
    Bytes = 12,
    UInt32 = 13,
    Enum = 14,
    SFixed32 = 15,
    SFixed64 = 16,
    SInt32 = 17,
    SInt64 = 18,
}

/// <summary>An enum type and its values.</summary>
internal sealed class ProtoEnum
{
    private readonly Dictionary<int, string> _names = [];
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

    public ProtoEnum(string fullName, IEnumerable<(string Name, int Number)> values)
    {
        FullName = fullName;
        Values = [.. values];
        foreach (var (name, number) in Values)
        {
            _names.TryAdd(number, name);
            _numbers.TryAdd(name, number);
        }
    }

    /// <summary>Its full name, such as <c>sc.game.telemetry.v1.GearState</c>.</summary>
    public string FullName { get; }

    /// <summary>Its values, in the order the file declares them.</summary>
    public IReadOnlyList<(string Name, int Number)> Values { get; }

    /// <summary>The name of a value; null when the enum has no value of that number.</summary>
    public string? Name(int number) => _names.GetValueOrDefault(number);

    /// <summary>The number of a value; null when the enum has no value of that name.</summary>
    public int? Number(string name) => _numbers.TryGetValue(name, out var number) ? number : null;
}

/// <summary>A gRPC service and its methods.</summary>
/// <param name="FullName">Its full name, such as <c>sc.game.telemetry.v1.GameTelemetryService</c>.</param>
internal sealed record ProtoService(string FullName, IReadOnlyList<ProtoMethod> Methods)
{
    /// <summary>The method of that name; null when missing.</summary>
    public ProtoMethod? Method(string name) => Methods.FirstOrDefault(method => method.Name == name);
}

/// <summary>A method of a service, with the full names of its request and response messages.</summary>
internal sealed record ProtoMethod(string Name, string InputType, string OutputType, bool ClientStreaming, bool ServerStreaming);
