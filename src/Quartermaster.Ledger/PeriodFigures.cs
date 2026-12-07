namespace Quartermaster.Ledger;

/// <summary>The figures of one period, in four cuts.</summary>
/// <param name="Period"><see cref="LedgerMeasures.AllTime"/>, a calendar month, <c>2026-01</c>, or a day, <c>2026-01-31</c>, in the PC's local time.</param>
public sealed record PeriodFigures(
    string Period,
    IReadOnlyList<GroupFigure> ByActivity,
    IReadOnlyList<GroupFigure> ByShip,
    IReadOnlyList<GroupFigure> ByFaction,
    IReadOnlyList<GroupFigure> ByDifficulty);
