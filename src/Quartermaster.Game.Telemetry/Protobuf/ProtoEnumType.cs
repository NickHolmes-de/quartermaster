namespace Quartermaster.Game.Telemetry.Protobuf;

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
