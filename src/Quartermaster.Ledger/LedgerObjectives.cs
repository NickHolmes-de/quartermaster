using System.Text.Json.Serialization;

namespace Quartermaster.Ledger;

/// <summary>A contract's objectives (docs/ledger-runs.md "A Contract"); a count not known is left out.</summary>
public sealed class LedgerObjectives
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Done { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Total { get; init; }
}
