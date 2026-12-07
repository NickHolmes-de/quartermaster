namespace Quartermaster.Ledger;

/// <summary>The figures of the runs whose work ended at one stop (docs/ledger-measures.md "Earnings by Place").</summary>
/// <param name="Stop">The stop's raw name, as the ledger keeps it, of the run whose work ended first; null for "no stop".</param>
/// <param name="Figures">Its runs, profit, hours, pooled rate and spread, as for any group of runs.</param>
public sealed record StopEarnings(string? Stop, GroupFigure Figures);
