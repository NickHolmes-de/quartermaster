using Quartermaster.GameState;

namespace Quartermaster.Ledger;

/// <summary>The fuel of one kind the next leg usually takes (docs/ledger-measures.md "The Fuel a Leg Usually Takes").</summary>
/// <param name="Used">The fuel used by each leg it is drawn from, smallest first.</param>
/// <param name="Median">The median of <paramref name="Used"/>, from three legs; else null, so that one odd trip is never said to be usual.</param>
/// <param name="Most">The most any of the legs used.</param>
/// <param name="LeftAfterMedian">What the tank would hold after the median; null with no reading now or no median. Below 0 when it would run dry.</param>
/// <param name="LeftAfterMost">What the tank would hold after the most; null with no reading now.</param>
public sealed record UsualFuel(FuelKind Kind, IReadOnlyList<double> Used, double? Median, double Most, double? LeftAfterMedian, double? LeftAfterMost);
