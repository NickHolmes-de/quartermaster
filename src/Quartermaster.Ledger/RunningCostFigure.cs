namespace Quartermaster.Ledger;

/// <summary>One running cost with the run or runs it counts against (docs/ledger-runs.md "Running Costs").</summary>
/// <param name="Ship">The ship it is kept against; <see cref="LedgerMeasures.NoShip"/> for none.</param>
/// <param name="Amount">In aUEC, as a positive number.</param>
/// <param name="Runs">The runs it counts against, the amount shared equally between them in whole aUEC (<see cref="LedgerMeasures.Share"/>); empty for a cost outside the runs.</param>
public sealed record RunningCostFigure(DateTimeOffset Time, string Ship, RunningCostKind Kind, long Amount, IReadOnlyList<LedgerRun> Runs);
