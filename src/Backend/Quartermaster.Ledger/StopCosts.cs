namespace Quartermaster.Ledger;

/// <summary>
/// The running costs of one kind paid at one stop over a period (docs/ledger-measures.md "Running Costs by Stop"): the player's
/// own past payments, never a price per unit or the market's.
/// </summary>
/// <param name="Stop">The stop's raw name, as the ledger keeps it, of its first payment; null for "no stop".</param>
/// <param name="Kind">The kind, or null for every kind together.</param>
/// <param name="Payments">How many payments.</param>
/// <param name="Total">Their total, in aUEC.</param>
/// <param name="Median">The median payment, in aUEC.</param>
/// <param name="Last">The time of the last payment.</param>
public sealed record StopCosts(string? Stop, RunningCostKind? Kind, int Payments, long Total, double Median, DateTimeOffset Last);
