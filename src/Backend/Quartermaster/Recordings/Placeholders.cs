using System.Globalization;

namespace Quartermaster.Recordings;

/// <summary>
/// Stands in for each value a summary must not show, as <c>&lt;kind-N&gt;</c>. The same value of a kind gets
/// the same number, so that a repeat can be told from another value without the value being named. The
/// values live in memory only while the summary is built.
/// </summary>
internal sealed class Placeholders
{
    /// <summary>Each kind's values, trimmed, with their numbers, which count from 1 in the order seen.</summary>
    private readonly Dictionary<string, Dictionary<string, int>> _numbers = [];

    /// <summary>
    /// The placeholder for <paramref name="value"/>, trimmed, of <paramref name="kind"/>. A value seen before is
    /// looked up by its span, so that only a new value becomes a string.
    /// </summary>
    public string For(string kind, ReadOnlySpan<char> value)
    {
        if (!_numbers.TryGetValue(kind, out var values))
        {
            _numbers[kind] = values = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        var trimmed = value.Trim();
        var lookup = values.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!lookup.TryGetValue(trimmed, out var number))
        {
            number = values.Count + 1;
            values[trimmed.ToString()] = number;
        }

        return string.Create(CultureInfo.InvariantCulture, $"<{kind}-{number}>");
    }
}
