namespace Quartermaster.Game.Telemetry.Protobuf;

/// <summary>
/// The messages, enums and services of a set of decoded <c>.proto</c> files, looked up by their full name
/// (<c>sc.game.telemetry.v1.TelemetryStreamResponse</c>) and by field name. A message, field, enum or
/// service the files lack is missing, given as null, never an error, so that a patch that removes one
/// costs only the signal that needed it (ADR 0003, ADR 0004).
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

/// <summary>One decoded <c>.proto</c> file, with its nested messages and enums listed flat by full name.</summary>
/// <param name="Name">Its path, such as <c>sc/game/telemetry/v1/api.proto</c>.</param>
/// <param name="Package">Its package, such as <c>sc.game.telemetry.v1</c>; empty when it has none.</param>
/// <param name="Dependencies">The paths of the files it imports.</param>
public sealed record ProtoFile(
    string Name,
    string Package,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<ProtoMessage> Messages,
    IReadOnlyList<ProtoEnumType> Enums,
    IReadOnlyList<ProtoService> Services);

/// <summary>A message type and its fields.</summary>
public sealed class ProtoMessage
{
    private readonly Dictionary<string, ProtoField> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProtoField>.AlternateLookup<ReadOnlySpan<char>> _byNameSpan;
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

        _byNameSpan = _byName.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    /// <summary>Its full name, such as <c>sc.game.telemetry.v1.TelemetryStreamResponse</c>.</summary>
    public string FullName { get; }

    /// <summary>Its fields, in the order the file declares them.</summary>
    public IReadOnlyList<ProtoField> Fields { get; }

    /// <summary>The field of that name; null when missing.</summary>
    public ProtoField? Field(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The field of that name, looked up from a span of a longer text; null when missing.</summary>
    public ProtoField? Field(ReadOnlySpan<char> name) => _byNameSpan.TryGetValue(name, out var field) ? field : null;

    /// <summary>The field of that number, for decoding a frame; null when missing.</summary>
    public ProtoField? Field(int number) => _byNumber.GetValueOrDefault(number);
}

/// <summary>A field of a message.</summary>
/// <param name="Name">Its name in the <c>.proto</c> file, such as <c>landing_gear</c>.</param>
/// <param name="Number">Its field number on the wire.</param>
/// <param name="Repeated">Whether it is a list, maps included.</param>
/// <param name="TypeName">For a message or enum field, the full name of its type, without the leading dot.</param>
public sealed record ProtoField(string Name, int Number, ProtoFieldType Type, bool Repeated, string? TypeName);

/// <summary>
/// A field's type, named and numbered as <c>FieldDescriptorProto.Type</c> names and numbers them (<c>TYPE_DOUBLE</c> is
/// <see cref="TypeDouble"/>), so that no member is named after a .NET type (CA1720). <see cref="ProtoFieldTypes.Keyword"/>
/// gives the type as a <c>.proto</c> file writes it.
/// </summary>
public enum ProtoFieldType
{
    /// <summary>A number the decoder does not know.</summary>
    Unknown = 0,
    TypeDouble = 1,
    TypeFloat = 2,
    TypeInt64 = 3,
    TypeUInt64 = 4,
    TypeInt32 = 5,
    TypeFixed64 = 6,
    TypeFixed32 = 7,
    TypeBool = 8,
    TypeString = 9,
    TypeGroup = 10,
    TypeMessage = 11,
    TypeBytes = 12,
    TypeUInt32 = 13,
    TypeEnum = 14,
    TypeSFixed32 = 15,
    TypeSFixed64 = 16,
    TypeSInt32 = 17,
    TypeSInt64 = 18,
}

/// <summary>What a <see cref="ProtoFieldType"/> is called.</summary>
public static class ProtoFieldTypes
{
    private const string Prefix = "Type";

    /// <summary>The type as a <c>.proto</c> file writes it, such as <c>double</c> or <c>sfixed32</c>; <c>unknown</c> for one the decoder does not know.</summary>
    public static string Keyword(ProtoFieldType type)
    {
        var name = type.ToString();
        return (name.StartsWith(Prefix, StringComparison.Ordinal) ? name[Prefix.Length..] : name).ToLowerInvariant();
    }
}

/// <summary>An enum type and its values.</summary>
public sealed class ProtoEnumType
{
    private readonly Dictionary<int, string> _names = [];
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

    public ProtoEnumType(string fullName, IEnumerable<(string Name, int Number)> values)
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
public sealed record ProtoService(string FullName, IReadOnlyList<ProtoMethod> Methods)
{
    /// <summary>The method of that name; null when missing.</summary>
    public ProtoMethod? Method(string name) => Methods.FirstOrDefault(method => method.Name == name);
}

/// <summary>A method of a service, with the full names of its request and response messages.</summary>
public sealed record ProtoMethod(string Name, string InputType, string OutputType, bool ClientStreaming, bool ServerStreaming);
