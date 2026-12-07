namespace Quartermaster.Ledger;

/// <summary>What the money report holds.</summary>
/// <param name="Runs">Each closed run's figures, by the time of its first entry.</param>
/// <param name="Periods">All time first, then each month with a run, oldest first.</param>
/// <param name="ApartSpent">The total of spending kept apart from the runs, as a positive number.</param>
/// <param name="ApartReceived">The total of income kept apart.</param>
/// <param name="RunningCostsOutsideRuns">The running costs that fall between runs and count against none, as a positive number.</param>
/// <param name="OpenRuns">The runs with costs and no earning yet, in no figure.</param>
/// <param name="RunningCostFigures">Each running cost with the runs it counts against.</param>
/// <param name="CostPeriods">Each ship's running costs by kind, all time and each month, with its hours flown.</param>
/// <param name="Unplaced">How many entries wait for the player's label.</param>
/// <param name="Unwatched">The changes made while the app was not watching.</param>
/// <param name="LabelsNotFound">How many labels for one entry match no entry.</param>
/// <param name="Set">The runs and each entry's place the report was worked out from, the same instances as <paramref name="Runs"/>' and <paramref name="OpenRuns"/>', so that a caller needs no second derivation.</param>
/// <param name="Sessions">The sessions it was worked out from.</param>
/// <param name="Losses">Each loss of a ship, in time order, with what it cost (docs/ledger-measures.md "What a Loss Cost").</param>
/// <param name="LossPeriods">The losses by ship, all time first, then each month with a loss, oldest first.</param>
public sealed record MoneyReport(
    IReadOnlyList<RunFigure> Runs,
    IReadOnlyList<PeriodFigures> Periods,
    long ApartSpent,
    long ApartReceived,
    long RunningCostsOutsideRuns,
    IReadOnlyList<LedgerRun> OpenRuns,
    IReadOnlyList<RunningCostFigure> RunningCostFigures,
    IReadOnlyList<CostPeriod> CostPeriods,
    int Unplaced,
    IReadOnlyList<LedgerEntry> Unwatched,
    int LabelsNotFound,
    LedgerRunSet Set,
    IReadOnlyList<LedgerSession> Sessions,
    IReadOnlyList<LossFigure> Losses,
    IReadOnlyList<LossPeriod> LossPeriods);
