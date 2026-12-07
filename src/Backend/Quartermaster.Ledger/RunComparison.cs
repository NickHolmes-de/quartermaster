namespace Quartermaster.Ledger;

/// <summary>A run's place by rate among the last closed runs of its activity, itself included, and their median rate.</summary>
/// <param name="Place">1 for the best rate.</param>
/// <param name="Of">How many runs it is compared with, at most ten.</param>
public sealed record RunComparison(int Place, int Of, double MedianRate);
