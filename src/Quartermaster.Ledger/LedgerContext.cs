using System.Text.Json.Serialization;

namespace Quartermaster.Ledger;

/// <summary>
/// The context of a record made within a session (docs/ledger.md "The Context"). Each field is left out while it
/// is not known.
/// </summary>
public sealed record LedgerContext
{
    /// <summary>A context with nothing known, which a record leaves out.</summary>
    public static LedgerContext Empty { get; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Seat { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Role { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Ship { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Landed { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Power { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Hydrogen { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Quantum { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Armistice { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Monitored { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Jurisdiction { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Destination { get; init; }

    /// <summary>
    /// The route line's start, a display name, written only on a <c>quantum</c> record with <c>targeted</c>
    /// (docs/ledger.md "The Context").
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Start { get; init; }

    /// <summary>On 5.0, the operator mode as the game names it. The recorder does not write it yet (#51).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(LedgerNameConverter))]
    public string? Mode { get; init; }

    /// <summary>On 5.0, the tracked contract: its title and giver.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LedgerContractRef? Contract { get; init; }

    /// <summary>Whether the player sits in the ship as its pilot. Worked out from the fields, never written.</summary>
    [JsonIgnore]
    public bool IsPilotSeated => Seats.IsPilotSeated(Seat, Role);
}
