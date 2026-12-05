namespace Quartermaster.Ledger;

/// <summary>
/// What pairs the records of one contract (docs/ledger-runs.md "A Contract"): its ID where the source gives one, else its
/// title and issuer. Two keys are one contract when they are equal, so that the rule is in one place.
/// </summary>
/// <param name="Id">The contract's ID; null when the source gives none.</param>
/// <param name="Title">With no ID, its title; null otherwise.</param>
/// <param name="Issuer">With no ID, its issuer, where named; null otherwise.</param>
public readonly record struct ContractKey(string? Id, string? Title, string? Issuer)
{
    /// <summary>The key of a contract with <paramref name="id"/>, or with none, <paramref name="title"/> and <paramref name="issuer"/>.</summary>
    public static ContractKey Of(string? id, string title, string? issuer) =>
        id is not null ? new(id, null, null) : new(null, title, issuer);
}
