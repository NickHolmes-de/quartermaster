namespace Quartermaster.Ledger;

/// <summary>A run: the entries of one activity, so that what it earned is set against what it cost.</summary>
/// <param name="Start">When its work began: a contract's taking or tracking, else implied (docs/ledger-runs.md "The Activities").</param>
/// <param name="StartIsImplied">Whether <paramref name="Start"/> is implied and not recorded.</param>
/// <param name="WorkEnd">When its work ended; null for a run that has not ended.</param>
/// <param name="IsClosed">Whether it counts in the measures: it has an earning, or, for a contract, it has ended.</param>
/// <param name="Session">The session of its first entry.</param>
/// <param name="Contract">For a contract run, the contract's key, where the records name it.</param>
/// <param name="Title">The contract's title, where the records name it.</param>
/// <param name="Issuer">The faction that issued the contract, where the records name it.</param>
public sealed record LedgerRun(
    RunActivity Activity,
    IReadOnlyList<InRun> Entries,
    DateTimeOffset Start,
    bool StartIsImplied,
    DateTimeOffset? WorkEnd,
    bool IsClosed,
    DateTimeOffset? Session,
    ContractKey? Contract,
    string? Title,
    string? Issuer)
{
    /// <summary>What the run earned, in aUEC.</summary>
    public long Earnings => Entries.Where(entry => entry.Part == RunPart.Earning).Sum(entry => entry.Entry.Amount);

    /// <summary>What the run's own costs came to, in aUEC, as a positive number.</summary>
    public long Costs => -Entries.Where(entry => entry.Part.IsCost).Sum(entry => entry.Entry.Amount);
}
