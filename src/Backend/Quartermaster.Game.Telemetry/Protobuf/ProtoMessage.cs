namespace Quartermaster.Game.Telemetry.Protobuf;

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
