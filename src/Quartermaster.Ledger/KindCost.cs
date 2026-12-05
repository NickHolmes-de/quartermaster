namespace Quartermaster.Ledger;

/// <summary>An amount spent on one kind of running cost.</summary>
/// <param name="Amount">In aUEC, as a positive number.</param>
public sealed record KindCost(RunningCostKind Kind, long Amount);
