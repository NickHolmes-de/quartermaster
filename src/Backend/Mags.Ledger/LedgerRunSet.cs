namespace Mags.Ledger;

/// <summary>What the ledger's entries come to: the runs, and each entry no run holds.</summary>
/// <param name="Runs">The runs, by the time of their first entry.</param>
/// <param name="RunningCosts">The ships' running costs, not yet counted against a run.</param>
/// <param name="Apart">Spending and income kept apart, by the player's label.</param>
/// <param name="Unplaced">The entries no rule or label places.</param>
/// <param name="Unwatched">The changes made while the app was not watching.</param>
/// <param name="LabelsNotFound">How many labels for one entry match no entry, by its time and amount.</param>
/// <param name="EndedUnwatched">How many contracts ended within an unwatched entry, and so are in no run (docs/ledger-runs.md "A Contract").</param>
/// <param name="Claims">Each <c>claim</c> record, in time order, with its loss and its fee (docs/ledger-runs.md "The Claim's Debit").</param>
/// <param name="Entries">Every entry the records give, in time order, so that a caller needs no second derivation of them.</param>
public sealed record LedgerRunSet(
    IReadOnlyList<LedgerRun> Runs,
    IReadOnlyList<RunningCostOf> RunningCosts,
    IReadOnlyList<KeptApart> Apart,
    IReadOnlyList<NotPlaced> Unplaced,
    IReadOnlyList<LedgerEntry> Unwatched,
    int LabelsNotFound,
    int EndedUnwatched,
    IReadOnlyList<ClaimFee> Claims,
    IReadOnlyList<LedgerEntry> Entries);
