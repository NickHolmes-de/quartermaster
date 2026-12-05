using System.Text.Json.Serialization;

namespace Quartermaster.Ledger;

/// <summary>
/// The kind of entry a label is for, as docs/ledger-runs.md "The Question" fixes it for the label's format: credit or debit and
/// these fields of the context, each left out where it is unknown.
/// </summary>
public sealed class LedgerMatch
{
    public bool Credit { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Seat { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Role { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Landed { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Armistice { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Monitored { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Mode { get; init; }
}
