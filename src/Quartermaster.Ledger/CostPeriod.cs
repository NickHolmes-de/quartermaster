namespace Quartermaster.Ledger;

/// <summary>The ships' running costs over one period.</summary>
/// <param name="Period"><see cref="LedgerMeasures.AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time.</param>
/// <param name="Ships">Each ship with a cost or flown time in it, by name.</param>
public sealed record CostPeriod(string Period, IReadOnlyList<ShipCosts> Ships);
