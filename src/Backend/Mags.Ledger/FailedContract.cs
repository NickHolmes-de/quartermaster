namespace Mags.Ledger;

/// <summary>A contract that failed with a loss (docs/ledger-measures.md "What a Loss Cost").</summary>
/// <param name="Time">Its <c>failed</c> record's time.</param>
/// <param name="Definition">Its definition, where the log named it.</param>
/// <param name="Faction">Its faction, as a contract run's is worked out (docs/ledger-runs.md "A Contract's Faction"); null for none.</param>
/// <param name="Difficulty">Its difficulty, from its definition; null when no part names one.</param>
/// <param name="UsualEarning">
/// What it would have paid: the median earning of the closed contract runs of its definition that were paid, in whole
/// aUEC, from <see cref="LedgerLosses.LeastForUsual"/> runs; null with fewer, or with no definition.
/// </param>
public sealed record FailedContract(DateTimeOffset Time, string? Definition, string? Faction, string? Difficulty, long? UsualEarning);
