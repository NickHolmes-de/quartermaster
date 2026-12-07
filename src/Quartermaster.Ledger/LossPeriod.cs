namespace Quartermaster.Ledger;

/// <summary>The ships' losses in one period: <see cref="LedgerMeasures.AllTime"/> or a calendar month, <c>2026-01</c>.</summary>
/// <param name="Ships">By ship, in order of its name.</param>
public sealed record LossPeriod(string Period, IReadOnlyList<ShipLosses> Ships);
