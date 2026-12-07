namespace Quartermaster.Ledger;

/// <summary>A <c>claim</c> record with the loss it is for and the debit it took (docs/ledger-runs.md "The Claim's Debit").</summary>
/// <param name="Claim">The <c>claim</c> record.</param>
/// <param name="Loss">The <c>ship.lost</c> record it is for; null for "no ship".</param>
/// <param name="Debit">The debit it took, its fee; null when no debit is beside it.</param>
public sealed record ClaimFee(LedgerRecord Claim, LedgerRecord? Loss, LedgerEntry? Debit);
