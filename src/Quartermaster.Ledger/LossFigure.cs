namespace Quartermaster.Ledger;

/// <summary>What one loss of a ship cost (docs/ledger-measures.md "What a Loss Cost").</summary>
/// <param name="Time">The <c>ship.lost</c> record's time.</param>
/// <param name="Session">The session it was in.</param>
/// <param name="Ship">The ship's class; <see cref="LedgerMeasures.NoShip"/> when the log named none.</param>
/// <param name="Reason">Why, as the game names it; null when the line gave none.</param>
/// <param name="Stop">The stop in effect at its time (<see cref="LedgerLegs.StopAt"/>), a raw name; null for none.</param>
/// <param name="RunsAtWork">The runs at work at its time, open ones included.</param>
/// <param name="ClaimFee">The fee of the claim for it, as a positive figure; null while no claim with a fee is seen.</param>
/// <param name="Failed">The contracts that failed with it, in time order.</param>
/// <param name="Cost">The parts known added up: the claim's fee and what the failed contracts would have paid.</param>
/// <param name="IsWhole">Whether every part is known, so that a cost with a part missing is never said as the whole.</param>
public sealed record LossFigure(
    DateTimeOffset Time,
    DateTimeOffset? Session,
    string Ship,
    string? Reason,
    string? Stop,
    IReadOnlyList<LedgerRun> RunsAtWork,
    long? ClaimFee,
    IReadOnlyList<FailedContract> Failed,
    long Cost,
    bool IsWhole)
{
    /// <summary>What the failed contracts would usually have paid, the known ones added up; null where none is known.</summary>
    public long? UsualRewardLost =>
        Failed.Any(contract => contract.UsualEarning is not null) ? Failed.Sum(contract => contract.UsualEarning ?? 0) : null;
}
