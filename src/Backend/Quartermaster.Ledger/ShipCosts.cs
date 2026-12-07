namespace Quartermaster.Ledger;

/// <summary>One ship's running costs in one period.</summary>
/// <param name="ByKind">Each kind with a cost, in the order fuel, ammunition, repair, claim, unknown.</param>
/// <param name="Total">All its running costs, in aUEC.</param>
/// <param name="AgainstRuns">The part of the total that counts against a run.</param>
/// <param name="OutsideRuns">The part of the total that counts against none.</param>
/// <param name="HoursFlown">The time it was piloted and not landed (docs/ledger-measures.md "Hours Flown").</param>
/// <param name="PerHourFlown">The total over the hours flown; null when it was not flown.</param>
public sealed record ShipCosts(
    string Ship,
    IReadOnlyList<KindCost> ByKind,
    long Total,
    long AgainstRuns,
    long OutsideRuns,
    double HoursFlown,
    double? PerHourFlown);
