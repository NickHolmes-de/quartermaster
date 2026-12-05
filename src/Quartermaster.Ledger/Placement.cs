namespace Quartermaster.Ledger;

/// <summary>An entry in a run, as its earning or as one of its activity's costs.</summary>
/// <param name="Activity">Its activity.</param>
/// <param name="Part">Its part.</param>
/// <param name="Contract">For an entry of a contract, which one, where the records say.</param>
public sealed record InRun(LedgerEntry Entry, RunActivity Activity, RunPart Part, ContractKey? Contract = null);

/// <summary>A ship's running cost, kept against the ship.</summary>
/// <param name="Kind">Its kind.</param>
/// <param name="Ship">The ship it is kept against; null for no ship.</param>
public sealed record RunningCostOf(LedgerEntry Entry, RunningCostKind Kind, string? Ship);

/// <summary>An entry of no activity: spending or income kept apart.</summary>
public sealed record KeptApart(LedgerEntry Entry);

/// <summary>An entry no rule or label places, so it waits for the player's answer.</summary>
public sealed record NotPlaced(LedgerEntry Entry);

/// <summary>An entry and where it stands (docs/ledger-runs.md "How an Entry Is Placed"): each place with only its own fields.</summary>
internal union Placement(InRun, RunningCostOf, KeptApart, NotPlaced)
{
    public LedgerEntry Entry => this switch
    {
        InRun run => run.Entry,
        RunningCostOf cost => cost.Entry,
        KeptApart apart => apart.Entry,
        NotPlaced unplaced => unplaced.Entry,
    };
}
