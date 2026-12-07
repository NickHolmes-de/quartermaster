namespace Quartermaster.Ledger;

/// <summary>One ship's losses in one period (docs/ledger-measures.md "What a Loss Cost").</summary>
/// <param name="Ship">The ship's class; <see cref="LedgerMeasures.NoShip"/> for losses with none.</param>
/// <param name="Losses">How many times it was lost.</param>
/// <param name="Claims">How many of its losses have a claim's fee known.</param>
/// <param name="ClaimFees">The claims' fees known, in aUEC.</param>
/// <param name="ContractsFailed">The contracts that failed with its losses.</param>
/// <param name="Cost">The losses' costs added up, the parts known only.</param>
/// <param name="IsWhole">Whether every loss's cost is whole.</param>
public sealed record ShipLosses(string Ship, int Losses, int Claims, long ClaimFees, int ContractsFailed, long Cost, bool IsWhole);
