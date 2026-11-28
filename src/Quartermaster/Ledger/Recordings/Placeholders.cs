using System.Globalization;

namespace Quartermaster.Ledger.Recordings;

/// <summary>
/// Stands in for each value a summary must not show, as <c>&lt;kind-N&gt;</c>. The same value of a kind gets
/// the same number, so that a repeat can be told from another value without the value being named. The
/// values live in memory only while the summary is built.
/// </summary>
internal sealed class Placeholders
{
    private readonly Dictionary<(string Kind, string Value), int> _numbers = [];
    private readonly Dictionary<string, int> _counts = [];

    public string For(string kind, string value)
    {
        var key = (kind, value.Trim());
        if (!_numbers.TryGetValue(key, out var number))
        {
            number = _counts.GetValueOrDefault(kind) + 1;
            _counts[kind] = number;
            _numbers[key] = number;
        }

        return string.Create(CultureInfo.InvariantCulture, $"<{kind}-{number}>");
    }
}
