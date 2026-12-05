namespace Quartermaster.Ledger;

/// <summary>A run's figures (docs/ledger-measures.md "The Measures").</summary>
/// <param name="Ship">The ship the player piloted longest during its work; null when it was not piloted.</param>
/// <param name="Hours">Its session time over its work, with time that runs share given equally.</param>
/// <param name="Profit">Its earnings, less its costs and the running costs counted against it, in aUEC.</param>
/// <param name="RunningCosts">The running costs counted against it, in aUEC.</param>
/// <param name="Rate">aUEC per hour; null for a run of less than a minute's work.</param>
public sealed record RunFigure(LedgerRun Run, string? Ship, double Hours, long Profit, long RunningCosts, double? Rate);
