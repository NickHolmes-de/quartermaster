namespace Quartermaster.Ledger;

/// <summary>The median and the quartiles of the runs' rates.</summary>
public sealed record Spread(double Median, double LowerQuartile, double UpperQuartile);
