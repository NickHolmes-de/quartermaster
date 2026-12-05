namespace Quartermaster.Ledger;

/// <summary>The figures of one group of runs: an activity, a ship or a faction.</summary>
/// <param name="Name">The group; <see cref="LedgerMeasures.NoShip"/> and <see cref="LedgerMeasures.FactionUnknown"/> for the runs with none.</param>
/// <param name="Runs">How many closed runs are in it.</param>
/// <param name="Profit">Their profit together, in aUEC.</param>
/// <param name="Hours">Their hours together.</param>
/// <param name="Rate">The pooled rate, the profit over the hours, so that a long run weighs more than a short one; null with no hours.</param>
/// <param name="RunRates">The rate of each run that has one.</param>
/// <param name="Spread">Their median and quartiles, with at least four runs; with fewer, <paramref name="RunRates"/> is shown instead.</param>
public sealed record GroupFigure(string Name, int Runs, long Profit, double Hours, double? Rate, IReadOnlyList<double> RunRates, Spread? Spread);
