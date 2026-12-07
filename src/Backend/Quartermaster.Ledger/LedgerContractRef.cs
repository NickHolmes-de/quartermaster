using System.Text.Json.Serialization;

namespace Quartermaster.Ledger;

/// <summary>The contract a context names: its title and the faction that issued it.</summary>
public sealed record LedgerContractRef
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Title { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Issuer { get; init; }
}
