namespace Quartermaster.Ledger;

/// <summary>A run's figures (docs/ledger-measures.md "The Measures").</summary>
/// <param name="Ship">The ship the player piloted longest during its work; null when it was not piloted.</param>
/// <param name="Hours">Its session time over its work, with time that runs share given equally.</param>
/// <param name="Profit">Its earnings, less its costs and the running costs counted against it, in aUEC.</param>
/// <param name="RunningCosts">The running costs counted against it, in aUEC.</param>
/// <param name="Rate">aUEC per hour; null for a run of less than a minute's work.</param>
/// <param name="Kills">
/// The ships the player destroyed during its work, from its start to its end, by the <c>kill</c> records; a kill while
/// several runs were at work counts in the one that started first only.
/// </param>
public sealed record RunFigure(LedgerRun Run, string? Ship, double Hours, long Profit, long RunningCosts, double? Rate, int Kills = 0);
